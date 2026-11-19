using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DineFlow.Checkout;
using DineFlow.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Areas.Customer.Controllers;

[Area("Customer"), AutoValidateAntiforgeryToken, ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public class TakeawayController(PortalDb db, MenuCatalog catalog, IDataProtectionProvider protection) : Controller
{
    const string GuestCookie = "__Host-DineFlowGuest";
    record Guest(string Secret, DateTimeOffset Expires);
    IDataProtector Protector => protection.CreateProtector("DineFlow.Customer.Guest.v1");
    static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    Guest? Visitor()
    {
        if (!Request.Cookies.TryGetValue(GuestCookie, out var value)) return null;
        try {
            var guest = JsonSerializer.Deserialize<Guest>(Protector.Unprotect(value));
            return guest?.Expires > DateTimeOffset.UtcNow ? guest : null;
        } catch (CryptographicException) { return null; } catch (JsonException) { return null; }
    }
    Basket? Current => JsonSerializer.Deserialize<Basket>(HttpContext.Session.GetString("basket") ?? "null");
    void Save(Basket b) => HttpContext.Session.SetString("basket",JsonSerializer.Serialize(b));
    static string Recovery(Guest g, Guid revision) => Convert.ToHexString(HMACSHA256.HashData(Convert.FromHexString(g.Secret), revision.ToByteArray()))[..32];
    static string Fingerprint(Basket b) => Hash(JsonSerializer.Serialize(new { b.Branch, Version = MenuCatalog.Version, Items=b.Items.OrderBy(k=>k.Key,StringComparer.Ordinal) }));
    public async Task<IActionResult> Index() => View(await db.Branches.Where(b=>b.IsActive).OrderBy(b=>b.BID).ToListAsync());
    [HttpPost]
    public async Task<IActionResult> SelectBranch(string bID)
    {
        if (!await db.Branches.AnyAsync(b=>b.BID==bID && b.IsActive)) return BadRequest("Choose an active branch.");
        if (Visitor() is null) {
            var guest=new Guest(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),DateTimeOffset.UtcNow.AddHours(5));
            Response.Cookies.Append(GuestCookie,Protector.Protect(JsonSerializer.Serialize(guest)),new CookieOptions { Secure=true,HttpOnly=true,SameSite=SameSiteMode.Strict,Path="/",Expires=guest.Expires });
        }
        Save(new Basket(bID,Guid.NewGuid(),new()));
        return RedirectToAction(nameof(Menu));
    }
    public IActionResult Menu() {
        if (Visitor() is null || Current is null) return RedirectToAction(nameof(Index));
        ViewBag.Basket=Current;
        return View(catalog.Products.Values);
    }
    [HttpPost]
    public IActionResult Quantity(string productId,int quantity)
    {
        var b=Current;
        if (Visitor() is null || b is null) return Unauthorized();
        if (!ModelState.IsValid || !catalog.Products.ContainsKey(productId) || quantity is <0 or >2) return BadRequest("Choose 1 or 2, or 0 to remove.");
        if (b.Items.GetValueOrDefault(productId)!=quantity) {
            if(quantity==0) b.Items.Remove(productId); else b.Items[productId]=quantity;
            Save(b with {Revision=Guid.NewGuid()});
        }
        return RedirectToAction(nameof(Menu));
    }
    List<OrderLine> Lines(Basket b) => b.Items.Select(k=> {
        var p=catalog.Products[k.Key];
        return new OrderLine { ProductId=p.Id,Name=p.Name,Portion=p.Portion,UnitPrice=p.Price,Quantity=k.Value };
    }).ToList();
    bool Valid(Basket b) => b.Items.Count>0 && b.Items.All(k=>catalog.Products.ContainsKey(k.Key) && k.Value is 1 or 2);
    [HttpPost]
    public async Task<IActionResult> ReviewOrder()
    {
        var g=Visitor(); var b=Current;
        if(g is null || b is null) return Unauthorized();
        var branch=await db.Branches.SingleOrDefaultAsync(x=>x.BID==b.Branch && x.IsActive);
        if(branch is null || !Valid(b)) return BadRequest("Choose a branch and at least one item.");
        var code=Recovery(g,b.Revision);
        var owner=Hash(g.Secret);
        var attempt=await db.CheckoutAttempts.SingleOrDefaultAsync(a=>a.Id==b.Revision);
        if(attempt is null) {
            attempt=new CheckoutAttempt {Id=b.Revision, Revision=b.Revision, GuestHash=owner,BranchId=branch.Id,RequestHash=Fingerprint(b),RecoveryHash=Hash(code),CatalogVersion=MenuCatalog.Version,CreatedAtUtc=DateTimeOffset.UtcNow,GuestExpiresAtUtc=g.Expires};
            db.Add(attempt);
            try {await db.SaveChangesAsync();} catch(DbUpdateException) {
                db.ChangeTracker.Clear();
                attempt=await db.CheckoutAttempts.SingleOrDefaultAsync(a=>a.Id==b.Revision);
                if(attempt is null) throw;
            }
        }
        if(attempt.GuestHash!=owner || attempt.RequestHash!=Fingerprint(b)) return Conflict();
        return View(new Review(attempt.Id,code,Lines(b)));
    }
    [HttpPost]
    public async Task<IActionResult> Place(Guid id)
    {
        var g=Visitor();
        if(g is null) return Unauthorized("Guest access expired. Take your recovery code to branch staff.");
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var a=await db.CheckoutAttempts.FromSqlInterpolated($"SELECT * FROM checkoutattempt_dup WITH (UPDLOCK,HOLDLOCK) WHERE Id={id}").SingleOrDefaultAsync();
        if(a is null || a.GuestHash!=Hash(g.Secret) || DateTimeOffset.UtcNow>=a.GuestExpiresAtUtc) return Unauthorized();
        if(a.State==AttemptState.Committed) return RedirectToAction(nameof(Confirmation),new {id});
        var b=Current;
        if(a.State!=AttemptState.Open || b is null || b.Revision!=a.Revision || !Valid(b) || a.RequestHash!=Fingerprint(b) || !await db.Branches.AnyAsync(x=>x.Id==a.BranchId && x.BID==b.Branch && x.IsActive)) return Conflict("Review your current basket.");
        var lines=Lines(b);
        var order=new Order {AttemptId=id,CreatedAtUtc=DateTimeOffset.UtcNow,Lines=lines,Total=lines.Sum(l=>l.UnitPrice*l.Quantity)};
        db.Orders.Add(order); a.State=AttemptState.Committed;
        try {
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        } catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException or TimeoutException) {
            Response.StatusCode=503;
            return View("Retry", id);
        }
        return RedirectToAction(nameof(Confirmation),new {id});
    }
    public async Task<IActionResult> Confirmation(Guid id)
    {
        var g=Visitor(); if(g is null) return Unauthorized();
        var owner=Hash(g.Secret);
        var o=await db.Orders.AsNoTracking().SingleOrDefaultAsync(o=>o.AttemptId==id && o.Attempt.GuestHash==owner && o.Attempt.GuestExpiresAtUtc>DateTimeOffset.UtcNow);
        return o is null ? NotFound() : View(o);
    }
}
