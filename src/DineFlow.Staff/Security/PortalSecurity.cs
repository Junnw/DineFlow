using System.Security.Claims;
using DineFlow.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Security;

public class PortalSecurity(PortalDb db)
{
    public Task<bool> HasPendingOwnershipTransfer(ClaimsPrincipal user)
    {
        if (!int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
            return Task.FromResult(false);

        var now = DateTimeOffset.UtcNow;
        return db.OwnershipTransfers.AnyAsync(t => t.TargetId == accountId &&
            t.ConsumedAt == null && t.ExpiresAt > now &&
            db.Ownerships.Any(o => o.OwnerStaffAccountId == t.PreviousOwnerId));
    }

    public async Task<string?> Role(int accountId, int branchId)
    {
        if (!await db.StaffAccounts.AnyAsync(a => a.Id == accountId && a.IsActive))
            return null;
        if (await db.Ownerships.AnyAsync(o => o.OwnerStaffAccountId == accountId))
            return "Owner";
        return await db.StaffBranches
            .Where(m => m.StaffAccountId == accountId && m.BranchId == branchId &&
                        m.IsActive && m.Branch.IsActive)
            .Select(m => m.Role).SingleOrDefaultAsync();
    }

    public async Task<bool> CanInvite(int accountId, int branchId, string role)
    {
        if (role != "Manager" && role != "Staff") return false;
        if (!await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive)) return false;
        var actorRole = await Role(accountId, branchId);
        return actorRole == "Owner" || (actorRole == "Manager" && role == "Staff");
    }

    public static ClaimsPrincipal Principal(StaffAccount account, string role, int branchId) =>
        new(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new Claim(ClaimTypes.Name, account.Email),
            new Claim(ClaimTypes.Role, role),
            new Claim("branch", branchId.ToString()),
            new Claim("version", account.SecurityVersion.ToString())
        }, "StaffCookie"));
}

public class StaffCookieEvents(PortalDb db, PortalSecurity security) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal!;
        if (!int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ||
            !int.TryParse(principal.FindFirstValue("branch"), out var branch))
        {
            context.RejectPrincipal();
            return;
        }
        var account = await db.StaffAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id);
        var role = await security.Role(id, branch);
        if (account is null || role is null ||
            account.SecurityVersion.ToString() != principal.FindFirstValue("version"))
        {
            context.RejectPrincipal();
            return;
        }
        context.ReplacePrincipal(PortalSecurity.Principal(account, role, branch));
    }
}
