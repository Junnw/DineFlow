using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text;
using DineFlow.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Security;

public static class OwnerSetup
{
    public static async Task Run(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PortalDb>();
        var environment = scope.ServiceProvider.GetRequiredService<IHostEnvironment>();
        if (environment.IsProduction() && (await db.Database.GetPendingMigrationsAsync()).Any())
            throw new InvalidOperationException("Apply the reviewed production database script before first-Owner setup.");
        await db.Database.MigrateAsync();
        if (await db.Ownerships.AnyAsync())
            throw new InvalidOperationException("Ownership has already been initialized.");
        Console.Write("Owner email: ");
        var email = (Console.ReadLine() ?? "").Trim().ToUpperInvariant();
        if (!new EmailAddressAttribute().IsValid(email) || email.Length > 254)
            throw new InvalidOperationException("Enter a valid email address.");
        Console.Write("Owner password (15–128 characters): ");
        var password = ReadPassword();
        Console.WriteLine();
        if (password.Length < 15 || password.Length > 128)
            throw new InvalidOperationException("Password must contain 15–128 characters.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (await db.Ownerships.AnyAsync())
            throw new InvalidOperationException("Ownership has already been initialized.");
        var owner = new StaffAccount { Email = email };
        owner.PasswordHash = new PasswordHasher<StaffAccount>().HashPassword(owner, password);
        db.StaffAccounts.Add(owner);
        db.Ownerships.Add(new OrganizationOwnership { OwnerStaffAccount = owner });
        db.AccessAudits.Add(new StaffAccessAudit { Description = "Local operator initialized ownership." });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        Console.WriteLine("Owner created. Sign in through the HTTPS staff portal with branch 0.");
    }

    private static string ReadPassword()
    {
        if (Console.IsInputRedirected)
            return Console.ReadLine() ?? string.Empty;

        var password = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (password.Length > 0) password.Length--;
            }
            else if (!char.IsControl(key.KeyChar)) password.Append(key.KeyChar);
        }
        return password.ToString();
    }
}
