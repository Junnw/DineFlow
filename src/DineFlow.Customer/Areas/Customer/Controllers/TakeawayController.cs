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
    const string GuestCookie = GuestAccess.Cookie;
    private string LanguageCode => CustomerLanguage.Read(Request) ?? "en";
    IDataProtector Protector => GuestAccess.Protector(protection);
    static string Hash(string text) => GuestAccess.Hash(text);
    GuestAccess.Credential? Visitor() => GuestAccess.Read(Request, protection);
    Basket? Current => JsonSerializer.Deserialize<Basket>(HttpContext.Session.GetString("basket") ?? "null");
    void Save(Basket b) => HttpContext.Session.SetString("basket",JsonSerializer.Serialize(b));
    static string Recovery(GuestAccess.Credential g, Guid revision) => Convert.ToHexString(HMACSHA256.HashData(Convert.FromHexString(g.Secret), revision.ToByteArray()))[..32];
    static string Fingerprint(Basket b, string version) => Hash(JsonSerializer.Serialize(new { b.Branch, Version = version, Items=b.Items.OrderBy(k=>k.Key,StringComparer.Ordinal) }));
    public async Task<IActionResult> Index(bool basketLost = false)
    {
        ViewBag.BasketLost = basketLost;
        ViewData["Language"] = LanguageCode;
        return View(await db.Branches.Where(b => b.IsActive).OrderBy(b => b.BID).ToListAsync());
    }

    private IActionResult RecoverBasket() => RedirectToAction(nameof(Index), new { basketLost = true });
    [HttpGet]
    public IActionResult Language() => View();

    [HttpPost]
    public IActionResult SetLanguage(string language,string? returnUrl)
    {
        if (!CustomerLanguage.IsSupported(language)) return BadRequest("Choose a supported language.");
        Response.Cookies.Append(CustomerLanguage.CookieName,language,new CookieOptions {
            Secure=true,HttpOnly=true,SameSite=SameSiteMode.Lax,Path="/"
        });
        return Url.IsLocalUrl(returnUrl) && returnUrl.StartsWith("/Customer/Takeaway",StringComparison.OrdinalIgnoreCase)
            ? LocalRedirect(returnUrl)
            : RedirectToAction(nameof(Menu));
    }
    [HttpPost]
    public async Task<IActionResult> SelectBranch(string bID)
    {
        if (!await db.Branches.AnyAsync(b=>b.BID==bID && b.IsActive)) return BadRequest("Choose an active branch.");
        if (Visitor() is null) {
            var guest=new GuestAccess.Credential(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),DateTimeOffset.UtcNow.AddHours(5));
            Response.Cookies.Append(GuestCookie,Protector.Protect(JsonSerializer.Serialize(guest)),new CookieOptions { Secure=true,HttpOnly=true,SameSite=SameSiteMode.Strict,Path="/",Expires=guest.Expires });
        }
        Save(new Basket(bID,Guid.NewGuid(),new()));
        return RedirectToAction(nameof(Menu));
    }
    public async Task<IActionResult> Menu() {
        var basket = Current;
        if (basket is null) return Visitor() is null ? RedirectToAction(nameof(Index)) : RecoverBasket();
        if (Visitor() is null) return RecoverBasket();
        if (CustomerLanguage.Read(Request) is null) return View("Language");
        ViewData["Language"] = LanguageCode;
        ViewBag.Basket=basket;
        var products = await catalog.Read(basket.Branch, LanguageCode);
        return View(products.Values);
    }
    [HttpPost]
    public async Task<IActionResult> Quantity(string productId,int quantity)
    {
        var b=Current;
        if (Visitor() is null || b is null) return RecoverBasket();
        if (!ModelState.IsValid || (quantity != 0 && !(await catalog.Read(b.Branch, LanguageCode)).ContainsKey(productId)) || quantity is <0 or >2)
            return BadRequest(LanguageCode switch { "ms" => "Pilih 1 atau 2, atau 0 untuk buang.", "zh-Hans" => "请选择1或2，输入0可移除。", _ => "Choose 1 or 2, or 0 to remove." });
        if (b.Items.GetValueOrDefault(productId)!=quantity) {
            if(quantity==0) b.Items.Remove(productId); else b.Items[productId]=quantity;
            Save(b with {Revision=Guid.NewGuid()});
        }
        return RedirectToAction(nameof(Menu));
    }
    static List<OrderLine> Lines(Basket b, Dictionary<string,Product> products) => b.Items.Select(k=> {
        var p=products[k.Key];
        return new OrderLine { ProductId=p.Id,Name=p.Name,Portion=p.Portion,UnitPrice=p.Price,Quantity=k.Value };
    }).ToList();
    static bool Valid(Basket b, Dictionary<string,Product> products) => b.Items.Count>0 && b.Items.All(k=>products.ContainsKey(k.Key) && k.Value is 1 or 2);
    [HttpPost]
    public async Task<IActionResult> ReviewOrder()
    {
        var g=Visitor(); var b=Current;
        if(g is null || b is null) return RecoverBasket();
        var branch=await db.Branches.SingleOrDefaultAsync(x=>x.BID==b.Branch && x.IsActive);
        var products = await catalog.Read(b.Branch, LanguageCode);
        if(branch is null || !Valid(b,products)) return BadRequest(LanguageCode switch { "ms" => "Pilih cawangan dan sekurang-kurangnya satu item.", "zh-Hans" => "请选择分店和至少一件商品。", _ => "Choose a branch and at least one item." });
        var version = MenuCatalog.Version(b,products);
        var owner=Hash(g.Secret);
        var attempt=await db.CheckoutAttempts.SingleOrDefaultAsync(a=>a.Id==b.Revision);
        if (attempt is not null && attempt.GuestHash==owner && attempt.State==AttemptState.Committed)
            return RedirectToAction(nameof(Confirmation),new {id=attempt.Id});
        if (attempt is not null && attempt.GuestHash==owner && attempt.CatalogVersion!=version)
        {
            // Concurrent reviews of the same price change converge on one checkout attempt.
            var next = SHA256.HashData(Encoding.UTF8.GetBytes($"{b.Revision:N}:{version}"));
            b = b with { Revision=new Guid(next.AsSpan(0,16)) };
            Save(b);
            attempt=null;
        }
        var code=Recovery(g,b.Revision);
        if(attempt is null) {
            attempt=new CheckoutAttempt {Id=b.Revision, Revision=b.Revision, GuestHash=owner,BranchId=branch.Id,RequestHash=Fingerprint(b,version),RecoveryHash=Hash(code),CatalogVersion=version,CreatedAtUtc=DateTimeOffset.UtcNow,GuestExpiresAtUtc=g.Expires};
            db.Add(attempt);
            try {await db.SaveChangesAsync();} catch(DbUpdateException) {
                db.ChangeTracker.Clear();
                attempt=await db.CheckoutAttempts.SingleOrDefaultAsync(a=>a.Id==b.Revision);
                if(attempt is null) throw;
            }
        }
        if(attempt.GuestHash!=owner || attempt.RequestHash!=Fingerprint(b,version)) return Conflict();
        ViewData["Language"] = LanguageCode;
        return View(new Review(attempt.Id,code,Lines(b,products)));
    }
    [HttpPost]
    public async Task<IActionResult> Place(Guid id)
    {
        var g=Visitor();
        if(g is null) return Unauthorized("Guest access expired. Take your recovery code to branch staff.");
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var a=await db.CheckoutAttempts.FromSqlInterpolated($"SELECT * FROM checkoutattempt_dup WITH (UPDLOCK,HOLDLOCK) WHERE Id={id}").SingleOrDefaultAsync();
        if(a is null || a.GuestHash!=Hash(g.Secret) || DateTimeOffset.UtcNow>=a.GuestExpiresAtUtc) return Unauthorized();
        if(a.State==AttemptState.Committed) return RedirectToAction(nameof(Confirmation),new {id});
        var b=Current;
        if (b is null) return RecoverBasket();
        var products = await catalog.Read(b.Branch, LanguageCode);
        if (!Valid(b,products)) return Conflict("An item is unavailable. Update your basket before ordering.");
        var version = MenuCatalog.Version(b,products);
        if(a.State!=AttemptState.Open || b.Revision!=a.Revision || a.RequestHash!=Fingerprint(b,version) || !await db.Branches.AnyAsync(x=>x.Id==a.BranchId && x.BID==b.Branch && x.IsActive)) return Conflict("Review your current basket.");
        var lines=Lines(b,products);
        var order=new Order {AttemptId=id,CreatedAtUtc=DateTimeOffset.UtcNow,Lines=lines,Total=lines.Sum(l=>l.UnitPrice*l.Quantity)};
        db.Orders.Add(order); a.State=AttemptState.Committed;
        try {
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        } catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException or TimeoutException) {
            Response.StatusCode=503;
            ViewData["Language"] = LanguageCode;
            return View("Retry", id);
        }
        return RedirectToAction(nameof(Confirmation),new {id});
    }
    public async Task<IActionResult> Confirmation(Guid id)
    {
        var g=Visitor(); if(g is null) return Unauthorized();
        var owner=Hash(g.Secret);
        var order = await db.Orders.AsNoTracking().Include(o => o.Lines).Include(o => o.Attempt.Branch)
            .SingleOrDefaultAsync(o => o.AttemptId == id && o.Attempt.GuestHash == owner);
        if (order is null) return NotFound();
        if (order.Attempt.GuestExpiresAtUtc <= DateTimeOffset.UtcNow) return Unauthorized();

        ViewData["Language"] = LanguageCode;
        ViewData["Payment"] = await db.Payments.AsNoTracking().Where(p => p.OrderId == order.Id)
            .OrderByDescending(p => p.Status == PaymentStatus.Confirmed || p.Status == PaymentStatus.Pending)
            .ThenByDescending(p => p.Id).FirstOrDefaultAsync();
        Response.Headers.CacheControl = "no-store";
        return View(order);
    }
}
