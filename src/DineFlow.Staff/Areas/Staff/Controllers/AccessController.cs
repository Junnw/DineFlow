using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Security.Claims;
using DineFlow.Areas.Staff.Models;
using DineFlow.Models;
using DineFlow.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff")]
[RequireHttps]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("staff-entry")]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AccessController(PortalDb db, PortalSecurity security) : Controller
{
    [AllowAnonymous, HttpGet]
    public IActionResult Index() => View(new LoginVm());

    [AllowAnonymous, HttpPost]
    public async Task<IActionResult> Index(LoginVm model)
    {
        if (!ModelState.IsValid) return View(model);
        var email = model.Email.Trim().ToUpperInvariant();
        var account = await db.StaffAccounts.SingleOrDefaultAsync(a => a.Email == email && a.IsActive);
        var hasher = new PasswordHasher<StaffAccount>();
        var passwordResult = account is null ? PasswordVerificationResult.Failed :
            hasher.VerifyHashedPassword(account, account.PasswordHash, model.Password);
        if (account is null || passwordResult == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError("", "Sign-in failed.");
            return View(model);
        }
        var role = await security.Role(account.Id, model.BranchId);
        if (role is null)
        {
            ModelState.AddModelError("", "Sign-in failed.");
            return View(model);
        }
        if (passwordResult == PasswordVerificationResult.SuccessRehashNeeded)
        {
            account.PasswordHash = hasher.HashPassword(account, model.Password);
            await db.SaveChangesAsync();
        }
        await HttpContext.SignInAsync("StaffCookie", PortalSecurity.Principal(account, role, model.BranchId));
        return RedirectToAction("Index", "Home");
    }

    [AllowAnonymous, HttpGet]
    public IActionResult Accept() => View(new AcceptVm());

    [AllowAnonymous, HttpPost]
    public async Task<IActionResult> Accept(AcceptVm model)
    {
        if (!ModelState.IsValid) return View(model);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(model.Token)));
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await ManagerAssignments.Lock(db);
        var invitation = await db.Invitations.SingleOrDefaultAsync(i => i.TokenHash == hash);
        var email = model.Email.Trim().ToUpperInvariant();
        if (invitation is null || invitation.Email != email || invitation.ConsumedAt != null ||
            invitation.RevokedAt != null || invitation.ExpiresAt <= DateTimeOffset.UtcNow ||
            !await security.CanInvite(invitation.IssuerId, invitation.BranchId, invitation.Role))
        {
            ModelState.AddModelError("", "The invitation is invalid, expired or revoked.");
            return View(model);
        }
        var account = await db.StaffAccounts.SingleOrDefaultAsync(a => a.Email == email);
        var hasher = new PasswordHasher<StaffAccount>();
        if (account is not null && (!account.IsActive ||
            hasher.VerifyHashedPassword(account, account.PasswordHash, model.Password) == PasswordVerificationResult.Failed))
        {
            ModelState.AddModelError("", "Use the existing account password to accept this invitation.");
            return View(model);
        }
        if (account is null)
        {
            account = new StaffAccount { Email = email };
            account.PasswordHash = hasher.HashPassword(account, model.Password);
            db.StaffAccounts.Add(account);
            await db.SaveChangesAsync();
        }
        if (invitation.Role == "Manager")
        {
            var error = await ManagerAssignments.Change(db, invitation.BranchId, 0, account.Id);
            if (error != null) { ModelState.AddModelError("", error); return View(model); }
        }
        else if (await db.StaffBranches.AnyAsync(m => m.StaffAccountId == account.Id && m.BranchId == invitation.BranchId))
        {
            ModelState.AddModelError("", "A membership already exists. Ask the Owner to review access.");
            return View(model);
        }
        else db.StaffBranches.Add(new StaffBranch { StaffAccountId = account.Id, BranchId = invitation.BranchId, Role = invitation.Role });
        invitation.ConsumedAt = DateTimeOffset.UtcNow;
        db.AccessAudits.Add(new StaffAccessAudit { ActorId = account.Id, Description = $"Accepted invitation {invitation.Id}" });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Info"] = "Account ready. Sign in with the branch number provided in your invitation.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync("StaffCookie");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Transfer() =>
        await security.HasPendingOwnershipTransfer(User) ? View() : NotFound();

    [HttpPost]
    public async Task<IActionResult> Transfer(string token, string password)
    {
        if (string.IsNullOrEmpty(token) || token.Length != 64 ||
            string.IsNullOrEmpty(password) || password.Length > 128) return BadRequest();
        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await ManagerAssignments.Lock(db);
        var transfer = await db.OwnershipTransfers.SingleOrDefaultAsync(t => t.TokenHash == hash);
        var ownership = await db.Ownerships.SingleAsync();
        if (transfer is null || transfer.TargetId != actorId || transfer.ConsumedAt != null ||
            transfer.ExpiresAt <= DateTimeOffset.UtcNow || transfer.PreviousOwnerId != ownership.OwnerStaffAccountId)
            return BadRequest("The transfer is invalid or expired.");
        var target = await db.StaffAccounts.SingleAsync(a => a.Id == actorId && a.IsActive);
        if (new PasswordHasher<StaffAccount>().VerifyHashedPassword(target, target.PasswordHash, password)
            == PasswordVerificationResult.Failed) return Forbid("StaffCookie");
        var previous = await db.StaffAccounts.SingleAsync(a => a.Id == ownership.OwnerStaffAccountId);
        if (!previous.IsActive) return BadRequest("The transfer issuer is inactive.");
        await db.StaffBranches.Where(m=>m.StaffAccountId==target.Id && m.Role=="Manager" && m.IsActive).ExecuteUpdateAsync(s=>s.SetProperty(m=>m.Role,"Staff"));
        ownership.OwnerStaffAccountId = target.Id;
        previous.SecurityVersion = Guid.NewGuid();
        target.SecurityVersion = Guid.NewGuid();
        transfer.ConsumedAt = DateTimeOffset.UtcNow;
        db.AccessAudits.Add(new StaffAccessAudit { ActorId = actorId, Description = $"Accepted ownership from {previous.Id}" });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await HttpContext.SignOutAsync("StaffCookie");
        TempData["Info"] = "Ownership transferred. Sign in again.";
        return RedirectToAction(nameof(Index));
    }

    [AllowAnonymous]
    public IActionResult Denied() => StatusCode(403, "Access denied.");
}
