using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using DineFlow.Areas.Staff.Models;
using DineFlow.Models;
using DineFlow.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff"), Authorize(Roles = "Owner,Manager"), RequireHttps]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class TeamController(PortalDb db, PortalSecurity security) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        await PopulateTeam();
        return View(new InviteVm());
    }

    private async Task PopulateTeam()
    {
        var actor = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var branches = db.Branches.Where(b => b.IsActive);
        if (!User.IsInRole("Owner"))
            branches = branches.Where(b => db.StaffBranches.Any(m =>
                m.BranchId == b.Id && m.StaffAccountId == actor && m.IsActive && m.Role == "Manager"));
        var branchIds = await branches.Select(b => b.Id).ToListAsync();
        ViewBag.Branches = await branches.ToListAsync();
        ViewBag.Memberships = await db.StaffBranches.Include(m => m.StaffAccount)
            .Where(m => branchIds.Contains(m.BranchId)).ToListAsync();
    }

    [HttpPost]
    public async Task<IActionResult> Index(InviteVm model)
    {
        await PopulateTeam();
        if (!ModelState.IsValid) return View(model);
        var actor = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (!await security.CanInvite(actor, model.BranchId, model.Role)) return Forbid("StaffCookie");
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var invitation = new StaffInvitation
        {
            Email = model.Email.Trim().ToUpperInvariant(),
            Role = model.Role,
            BranchId = model.BranchId,
            IssuerId = actor,
            TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))),
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(24)
        };
        db.Invitations.Add(invitation);
        db.AccessAudits.Add(new StaffAccessAudit { ActorId = actor, Description = $"Invited {model.Role} for branch {model.BranchId}" });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        ViewBag.InvitationToken = token;
        ViewBag.InvitationId = invitation.Id;
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Revoke(int id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var invitation = await db.Invitations.SingleOrDefaultAsync(i => i.Id == id);
        if (invitation is null) return NotFound();
        var actor = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (!await security.CanInvite(actor, invitation.BranchId, invitation.Role)) return Forbid("StaffCookie");
        invitation.RevokedAt = DateTimeOffset.UtcNow;
        db.AccessAudits.Add(new StaffAccessAudit { ActorId = actor, Description = $"Revoked invitation {id}" });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Info"] = "Invitation revoked.";
        return RedirectToAction(nameof(Index));
    }
    [HttpPost, Authorize(Roles="Owner")]
    public async Task<IActionResult> AssignManager(int branchId,int? expectedId,int? incomingId)
    {
        if (!ModelState.IsValid || expectedId is null || incomingId is null || incomingId<0 || expectedId<0) return BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync();
        await ManagerAssignments.Lock(db);
        var actorId=int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (await security.Role(actorId,branchId)!="Owner") return Forbid("StaffCookie");
        var error=await ManagerAssignments.Change(db,branchId,expectedId.Value,incomingId.Value);
        if (error!=null) return Conflict(error);
        db.AccessAudits.Add(new StaffAccessAudit { ActorId=int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),
            Description=$"Manager change at branch {branchId}: {expectedId} to {incomingId}" });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        TempData["Info"]="Manager assignment updated.";
        return RedirectToAction(nameof(Index));
    }}
