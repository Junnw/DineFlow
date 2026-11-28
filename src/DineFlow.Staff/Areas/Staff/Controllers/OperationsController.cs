using System.Security.Claims;
using DineFlow.Models;
using DineFlow.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff"), Authorize(Roles = "Owner,Manager,Staff"), AutoValidateAntiforgeryToken]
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
                (o.Status == "Received" || o.Status == "Accepted"))
            .OrderByDescending(o => o.CreatedAtUtc).ToListAsync();
        return View(orders);
    }

    [HttpPost]
    public async Task<IActionResult> Accept(long id, int branchId)
    {
        if (!await CanWorkAt(branchId)) return Forbid();
        var order = await db.Orders.AsNoTracking()
            .Where(o => o.Id == id && o.Mode == "Takeaway")
            .Select(o => new { o.Attempt.BranchId }).SingleOrDefaultAsync();
        if (order is null) return NotFound();
        if (order.BranchId != branchId) return NotFound();
        var changed = await db.Orders.Where(o => o.Id == id && o.Attempt.BranchId == branchId && o.Status == "Received")
            .ExecuteUpdateAsync(setters => setters.SetProperty(o => o.Status, "Accepted"));
        if (changed == 0) return Conflict("This order has already been accepted.");
        TempData["Info"] = $"Order OD-{id} accepted.";
        return RedirectToAction(nameof(Index), new { branchId });
    }
}
