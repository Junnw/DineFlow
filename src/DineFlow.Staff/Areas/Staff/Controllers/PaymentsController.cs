using System.Security.Claims;
using DineFlow.Models;
using DineFlow.Payments;
using DineFlow.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff"), Authorize(Roles = "Owner,Manager,Staff"), RequireHttps, AutoValidateAntiforgeryToken,
 ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PaymentsController(PortalDb db, PortalSecurity security, PaymentService payments) : Controller
{
    private int Actor => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private async Task<bool> CanWorkAt(int branchId)
    {
        if (!await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive)) return false;
        var role = await security.Role(Actor, branchId);
        if (User.IsInRole("Owner")) return role == "Owner";
        return int.TryParse(User.FindFirstValue("branch"), out var branch) && branch == branchId &&
            role is "Staff" or "Manager";
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? branchId)
    {
        if (User.IsInRole("Owner"))
        {
            ViewBag.Branches = await db.Branches.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
            if (branchId is null) return View(Array.Empty<Order>());
        }
        else if (branchId is null && int.TryParse(User.FindFirstValue("branch"), out var assigned))
            branchId = assigned;
        if (branchId is null || !await CanWorkAt(branchId.Value)) return NotFound();
        ViewBag.BranchId = branchId;
        var orders = await db.Orders.AsNoTracking().Where(o => o.Attempt.BranchId == branchId &&
            o.Mode == "Takeaway" && (o.Status == OrderStatus.AwaitingPayment ||
                db.Payments.Any(p => p.OrderId == o.Id && p.Status == PaymentStatus.Confirmed))).OrderByDescending(o => o.Id).ToListAsync();
        var ids = orders.Select(o => o.Id).ToArray();
        var attempts = await db.Payments.AsNoTracking().Where(p => ids.Contains(p.OrderId)).ToListAsync();
        ViewBag.Payments = attempts.GroupBy(p => p.OrderId).ToDictionary(g => g.Key,
            g => g.OrderByDescending(p => p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Confirmed)
                .ThenByDescending(p => p.Id).First());
        return View(orders);
    }

    [HttpPost]
    public async Task<IActionResult> ConfirmCash(long orderId, long paymentId)
    {
        if (!ModelState.IsValid || !Request.HasFormContentType ||
            (await Request.ReadFormAsync()).Any(field => field.Value.Count != 1 ||
                !new[] { "orderId", "paymentId", "__RequestVerificationToken" }.Contains(field.Key, StringComparer.OrdinalIgnoreCase)) ||
            Request.Query.Count != 0) return BadRequest();
        var branch = await OrderBranch(orderId);
        if (branch is null || !await CanWorkAt(branch.Value)) return NotFound();
        if (!int.TryParse(User.FindFirstValue("branch"), out var workingBranch) || workingBranch != branch.Value)
            return NotFound();
        var result = await payments.Resolve(orderId, paymentId, DemoResult.Success, null, Actor, branch.Value);
        return result.Status == 200 ? RedirectToAction(nameof(Receipt), new { orderId }) : StatusCode(result.Status);
    }

    [HttpGet]
    public async Task<IActionResult> Receipt(long orderId)
    {
        var branch = await OrderBranch(orderId);
        if (branch is null || !await CanWorkAt(branch.Value)) return NotFound();
        var payment = await payments.Receipts.SingleOrDefaultAsync(p => p.OrderId == orderId);
        return payment is null ? NotFound() : View(payment);
    }

    private Task<int?> OrderBranch(long orderId) => db.Orders.AsNoTracking().Where(o => o.Id == orderId && o.Mode == "Takeaway")
        .Select(o => (int?)o.Attempt.BranchId).SingleOrDefaultAsync();
}
