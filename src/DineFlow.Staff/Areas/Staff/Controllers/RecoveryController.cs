using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using DineFlow.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff"), Authorize(Roles="Staff,Manager,Owner"), RequireHttps, AutoValidateAntiforgeryToken]
[EnableRateLimiting("staff-entry"), ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public class RecoveryController(PortalDb db) : Controller
{
    public IActionResult Index() => View();
    [HttpPost]
    public async Task<IActionResult> Lookup(string code)
    {
        if(code is null || code.Length!=32) return BadRequest("Enter the private recovery code.");
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code.ToUpperInvariant())));
        var actor=int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var branch=int.Parse(User.FindFirstValue("branch")!);
        await using var tx=await db.Database.BeginTransactionAsync();
        var a=await db.CheckoutAttempts.FromSqlInterpolated($"SELECT * FROM checkoutattempt_dup WITH (UPDLOCK,HOLDLOCK) WHERE RecoveryHash={hash}").SingleOrDefaultAsync();
        var message="No recoverable attempt for this branch.";
        if(a is not null && (User.IsInRole("Owner") || branch==a.BranchId) && a.GuestExpiresAtUtc<=DateTimeOffset.UtcNow)
        {
            var order=await db.Orders.SingleOrDefaultAsync(o=>o.AttemptId==a.Id);
            if(order is not null) message=$"Existing order OD-{order.Id}.";
            else {
                a.State=AttemptState.ClosedWithoutOrder;
                message="No order was placed. Ask the customer to review and submit a fresh checkout.";
            }
            db.AccessAudits.Add(new StaffAccessAudit {ActorId=actor,Description=$"Recovered expired checkout at branch {a.BranchId}: {a.State}."});
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        ViewBag.Result=message;
        return View("Index");
    }
}
