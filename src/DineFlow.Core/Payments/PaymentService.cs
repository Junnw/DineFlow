using System.Data;
using DineFlow.Models;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Payments;

public sealed record PaymentResult(int Status, Payment? Payment = null);

public sealed class PaymentService(PortalDb db)
{
    public IQueryable<Payment> Receipts => db.Payments.AsNoTracking()
        .Where(p => p.Status == PaymentStatus.Confirmed)
        .Include(p => p.Order.Lines).Include(p => p.Order.Attempt.Branch);

    public Task<PaymentResult> Start(long orderId, Guid key, PaymentMethod method, string guestHash) =>
        Change(orderId, guestHash, null, async order =>
        {
            if (!Enum.IsDefined(method)) return new(400);

            var previous = await db.Payments.SingleOrDefaultAsync(p => p.OrderId == orderId && p.RequestKey == key);
            if (previous is not null)
                return previous.Method == method ? new(200, previous) : new(409);

            var current = await db.Payments.SingleOrDefaultAsync(p =>
                p.OrderId == orderId && (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Confirmed));
            if (current is not null)
                return current.Status == PaymentStatus.Confirmed || current.Method == method ? new(200, current) : new(409);

            if (order.Status != OrderStatus.AwaitingPayment) return new(409);

            var payment = new Payment
            {
                OrderId = orderId, RequestKey = key, Method = method, AmountMyr = order.Total,
                Currency = order.Currency, Reference = $"PAY-{Guid.NewGuid():N}", CreatedAtUtc = DateTimeOffset.UtcNow
            };
            db.Payments.Add(payment);
            return new(200, payment);
        });

    public Task<PaymentResult> Resolve(long orderId, long paymentId, DemoResult result, string? guestHash,
        int? staffId = null, int? branchId = null, bool cancelOnly = false) =>
        Change(orderId, guestHash, branchId, async order =>
        {
            var payment = await db.Payments.SingleOrDefaultAsync(p => p.OrderId == orderId && p.Id == paymentId);
            if (payment is null) return new(404);
            if (!Enum.IsDefined(payment.Method) || !Enum.IsDefined(result) ||
                payment.AmountMyr != order.Total || payment.Currency != order.Currency) return new(409);
            if (payment.Method == PaymentMethod.Cash
                ? staffId is null || branchId is null || guestHash is not null || result != DemoResult.Success || cancelOnly
                : staffId is not null || guestHash is null) return new(409);
            if (staffId is int actor && branchId is int branch &&
                !await db.StaffAccounts.AnyAsync(a => a.Id == actor && a.IsActive &&
                    db.Branches.Any(b => b.Id == branch && b.IsActive) &&
                    (db.Ownerships.Any(o => o.OwnerStaffAccountId == actor) ||
                     db.StaffBranches.Any(m => m.StaffAccountId == actor && m.BranchId == branch &&
                         m.IsActive && (m.Role == "Staff" || m.Role == "Manager")))))
                return new(404);

            if (payment.Method == PaymentMethod.CardSimulation &&
                !cancelOnly && result is not (DemoResult.Success or DemoResult.Failure)) return new(409);
            if (payment.Status == PaymentStatus.Confirmed) return cancelOnly ? new(409) : new(200, payment);
            if (payment.Status != PaymentStatus.Pending || order.Status != OrderStatus.AwaitingPayment)
                return new(409);

            payment.Status = result switch
            {
                DemoResult.Success => PaymentStatus.Confirmed,
                DemoResult.Failure => PaymentStatus.Failed,
                DemoResult.Cancelled => PaymentStatus.Cancelled,
                _ => PaymentStatus.Pending
            };
            if (payment.Status == PaymentStatus.Confirmed)
            {
                order.Status = OrderStatus.Received;
                payment.ConfirmedAtUtc = DateTimeOffset.UtcNow;
                payment.ResolvedByStaffAccountId = staffId;
            }
            return new(200, payment);
        });

    private async Task<PaymentResult> Change(long orderId, string? guestHash, int? branchId,
        Func<Order, Task<PaymentResult>> mutation)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var order = await db.Orders.FromSqlInterpolated(
                $"SELECT * FROM dbo.Orders WITH (UPDLOCK, HOLDLOCK) WHERE Id = {orderId}")
                .Include(o => o.Attempt).SingleOrDefaultAsync();
            if (order is null || order.Mode != "Takeaway") return new(404);
            if (guestHash is not null && order.Attempt.GuestHash != guestHash) return new(404);
            if (guestHash is not null && order.Attempt.GuestExpiresAtUtc <= DateTimeOffset.UtcNow) return new(401);
            if (branchId is int branch && order.Attempt.BranchId != branch) return new(404);
            if (order.Total <= 0 || order.Currency != "MYR") return new(409);

            var result = await mutation(order);
            if (result.Status == 200)
            {
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            return result;
        }
        catch (Exception error) when (error is DbUpdateException or System.Data.Common.DbException or TimeoutException)
        {
            // Retrying the same request identity rereads the saved result under the order lock.
            db.ChangeTracker.Clear();
            return new(503);
        }
    }
}
