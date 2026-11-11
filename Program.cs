using DineFlow.Models;
using DineFlow.Security;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews(options => options.Conventions.Add(new StaffAreaConvention()));
builder.Services.AddDbContext<PortalDb>(options => options.UseSqlServer(
    builder.Configuration.GetConnectionString("Portal") ??
    "Server=(localdb)\\MSSQLLocalDB;Database=DineFlowPortal;Integrated Security=true;TrustServerCertificate=true"));
builder.Services.AddScoped<PortalSecurity>();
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

// The staff screens are local design previews until cookie authorization exists.
if (app.Environment.IsDevelopment())
{
    app.UseStaticFiles();
    app.MapControllerRoute(
        name: "areas",
        pattern: "{area:exists}/{controller=Home}/{action=Index}");
    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}");
}

app.Run();
