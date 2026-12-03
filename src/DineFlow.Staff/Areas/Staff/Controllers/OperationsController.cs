using System.Data;
using System.Security.Claims;
using DineFlow.Models;
using DineFlow.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff"), Authorize(Roles = "Owner,Manager,Staff"), RequireHttps, AutoValidateAntiforgeryToken]
public class OperationsController(PortalDb db, PortalSecurity security) : Controller
{
    private int Actor => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private async Task<bool> CanWorkAt(int branchId)
    {
        if (!await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive)) return false;
        if (User.IsInRole("Owner")) return await security.Role(Actor, branchId) == "Owner";
        if (!int.TryParse(User.FindFirstValue("branch"), out var workingBranch) || workingBranch != branchId) return false;
        var role = await security.Role(Actor, branchId);
        return role is "Manager" or "Staff";
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? branchId)
    {
        var branches = await db.Branches.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        ViewBag.Branches = branches;
        if (User.IsInRole("Owner") && branchId is null)
            return View(new List<Order>());
        if (!User.IsInRole("Owner") && branchId is null && int.TryParse(User.FindFirstValue("branch"), out var assigned))
            branchId = assigned;
        if (branchId is null || !await CanWorkAt(branchId.Value)) return Forbid();
        ViewBag.BranchId = branchId.Value;
        var orders = await db.Orders.AsNoTracking().Include(o => o.Lines)
            .Where(o => o.Mode == "Takeaway" && o.Attempt.BranchId == branchId &&
                o.Status != OrderStatus.AwaitingPayment &&
                db.Payments.Any(p => p.OrderId == o.Id && p.Status == PaymentStatus.Confirmed))
            .OrderByDescending(o => o.CreatedAtUtc).ToListAsync();
        return View(orders);
    }

    [HttpPost]
    public Task<IActionResult> Accept(long id, int branchId) =>
        Transition(id, branchId, OrderStatus.Received, OrderStatus.Accepted);

    [HttpPost]
    public Task<IActionResult> MarkReady(long id, int branchId) =>
        Transition(id, branchId, OrderStatus.Accepted, OrderStatus.Ready);

    [HttpPost]
    public Task<IActionResult> HandOff(long id, int branchId) =>
        Transition(id, branchId, OrderStatus.Ready, OrderStatus.HandedOff);

    private async Task<IActionResult> Transition(long id, int branchId, string expected, string target)
    {
        if (!ModelState.IsValid || id <= 0 || branchId <= 0) return BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (!await CanWorkAt(branchId)) return NotFound();

        var order = await db.Orders.FromSqlInterpolated(
            $"SELECT * FROM dbo.Orders WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id}")
            .Include(o => o.Attempt).SingleOrDefaultAsync();
        if (order is null || order.Mode != "Takeaway" || order.Attempt.BranchId != branchId)
            return NotFound();

        if (!await db.Payments.AnyAsync(p => p.OrderId == id && p.Status == PaymentStatus.Confirmed))
            return Conflict("Confirm payment before changing fulfillment status.");
        if (order.Status != target && order.Status != expected)
            return Conflict($"Order OD-{id} is {order.Status}. Refresh the queue and try again.");

        if (order.Status == target)
            TempData["Info"] = $"Order OD-{id} was already marked {target}.";
        else
        {
            order.Status = target;
            await db.SaveChangesAsync();
            TempData["Info"] = $"Order OD-{id} is now {target}.";
        }

        await tx.CommitAsync();
        return RedirectToAction(nameof(Index), new { branchId });
    }
}
