using DineFlow.Models;
using Microsoft.EntityFrameworkCore;
using DineFlow.Checkout;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();

builder.Services.AddDbContext<PortalDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Portal") ?? throw new InvalidOperationException("Configure ConnectionStrings:Portal for the Customer host.")));
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o => { o.Cookie.Name = "__Host-DineFlowBasket"; o.Cookie.SecurePolicy = CookieSecurePolicy.Always; o.IdleTimeout = TimeSpan.FromHours(5); });
builder.Services.AddDataProtection();
builder.Services.AddSingleton<MenuCatalog>();
var app = builder.Build();
app.UseHttpsRedirection();
app.UseSession();
app.UseStaticFiles();
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}");
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}");
app.Run();
