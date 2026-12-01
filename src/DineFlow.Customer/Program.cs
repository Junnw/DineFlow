using DineFlow.Models;
using Microsoft.EntityFrameworkCore;
using DineFlow.Checkout;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();

builder.Services.AddDbContext<PortalDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Portal") ?? throw new InvalidOperationException("Configure ConnectionStrings:Portal for the Customer host.")));
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = "__Host-DineFlowBasket";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.Path = "/";
    options.IdleTimeout = TimeSpan.FromHours(5);
});
builder.Services.AddDataProtection();
builder.Services.AddScoped<MenuCatalog>();
builder.Services.AddScoped<DineFlow.Payments.PaymentService>();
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
