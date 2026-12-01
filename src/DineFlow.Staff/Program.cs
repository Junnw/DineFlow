using Microsoft.AspNetCore.DataProtection;
using DineFlow.Models;
using DineFlow.Security;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews(options => options.Conventions.Add(new StaffAreaConvention()));
var connection = builder.Configuration.GetConnectionString("Portal");
if (string.IsNullOrWhiteSpace(connection))
{
    throw new InvalidOperationException("Configure ConnectionStrings:Portal for the staff host.");
}

builder.Services.AddDbContext<PortalDb>(options => options.UseSqlServer(connection));
builder.Services.AddDataProtection().SetApplicationName("DineFlow.Staff");

builder.Services.AddScoped<PortalSecurity>();
builder.Services.AddScoped<DineFlow.Payments.PaymentService>();
builder.Services.AddScoped<StaffCookieEvents>();
builder.Services.AddAuthentication("StaffCookie").AddCookie("StaffCookie", options =>
{
    options.LoginPath = "/Staff/Access";
    options.AccessDeniedPath = "/Staff/Access/Denied";
    options.Cookie.Name = "__Host-DineFlowStaff";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.ExpireTimeSpan = TimeSpan.FromHours(2);
    options.SlidingExpiration = false;
    options.EventsType = typeof(StaffCookieEvents);
});
builder.Services.AddAuthorization();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("staff-entry", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();
if (args.Contains("--setup-owner"))
{
    await OwnerSetup.Run(app.Services);
    return;
}
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.UseStaticFiles();
app.MapAreaControllerRoute(
    name: "staff",
    areaName: "Staff",
    pattern: "Staff/{controller=Home}/{action=Index}");
app.MapGet("/", () => Results.Redirect("/Staff"));
app.Run();
