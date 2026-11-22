using DineFlow.Security;
using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using DineFlow.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff"), Authorize(Roles = "Owner"), AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class OwnershipController(PortalDb db) : Controller
{
    [HttpGet]
    public IActionResult Index() => View();

    [HttpPost]
    public async Task<IActionResult> Transfer(int targetId, string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length > 128) return BadRequest();
        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await ManagerAssignments.Lock(db);
        var ownership = await db.Ownerships.SingleAsync();
        if (ownership.OwnerStaffAccountId != actorId) return Forbid("StaffCookie");
        var actor = await db.StaffAccounts.SingleAsync(a => a.Id == actorId && a.IsActive);
        if (new PasswordHasher<StaffAccount>().VerifyHashedPassword(actor, actor.PasswordHash, password)
            == PasswordVerificationResult.Failed) return Forbid("StaffCookie");
        if (targetId == actorId || !await db.StaffAccounts.AnyAsync(a => a.Id == targetId && a.IsActive))
            return BadRequest("Choose another active team account.");
        var pending = await db.OwnershipTransfers.Where(t => t.ConsumedAt == null).ToListAsync();
        foreach (var transfer in pending) transfer.ExpiresAt = DateTimeOffset.UtcNow;
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        db.OwnershipTransfers.Add(new OwnershipTransfer
        {
            PreviousOwnerId = actorId, TargetId = targetId,
            TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))),
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        });
        db.AccessAudits.Add(new StaffAccessAudit { ActorId = actorId, Description = $"Initiated ownership transfer to {targetId}" });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        ViewBag.TransferToken = token;
        return View("Index");
    }

    [HttpPost]
    public async Task<IActionResult> Suspend(int accountId, string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length > 128) return BadRequest();
        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await ManagerAssignments.Lock(db);
        var ownership = await db.Ownerships.SingleAsync();
        if (ownership.OwnerStaffAccountId != actorId) return Forbid("StaffCookie");
        var actor = await db.StaffAccounts.SingleAsync(a => a.Id == actorId && a.IsActive);
        if (new PasswordHasher<StaffAccount>().VerifyHashedPassword(actor, actor.PasswordHash, password)
            == PasswordVerificationResult.Failed) return Forbid("StaffCookie");
        if (accountId == ownership.OwnerStaffAccountId) return BadRequest("The current Owner must remain active.");
        var target = await db.StaffAccounts.SingleOrDefaultAsync(a => a.Id == accountId);
        if (target is null) return NotFound();
        await db.StaffBranches.Where(m=>m.StaffAccountId==target.Id && m.Role=="Manager" && m.IsActive).ExecuteUpdateAsync(s=>s.SetProperty(m=>m.IsActive,false));
        target.IsActive = false;
        target.SecurityVersion = Guid.NewGuid();
        db.AccessAudits.Add(new StaffAccessAudit { ActorId = actorId, Description = $"Suspended account {accountId}" });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Info"] = "Account suspended. Its sessions and outstanding invitation authority are revoked.";
        return RedirectToAction(nameof(Index));
    }
}
