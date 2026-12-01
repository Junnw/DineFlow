using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Models;

public class PortalDb(DbContextOptions<PortalDb> options) : DbContext(options)
{
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<CatalogProduct> Products => Set<CatalogProduct>();
    public DbSet<BranchHiddenProduct> BranchHiddenProducts => Set<BranchHiddenProduct>();
    public DbSet<CheckoutAttempt> CheckoutAttempts => Set<CheckoutAttempt>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    protected override void OnModelCreating(ModelBuilder builder)
    {
        var payments = builder.Entity<Payment>();
        payments.HasOne(p => p.Order).WithMany().HasForeignKey(p => p.OrderId).OnDelete(DeleteBehavior.Restrict);
        payments.HasOne<StaffAccount>().WithMany().HasForeignKey(p => p.ResolvedByStaffAccountId).OnDelete(DeleteBehavior.Restrict);
        payments.HasIndex(p => p.OrderId, "UX_Payments_PendingOrder").IsUnique().HasFilter("[Status] = 1");
        payments.HasIndex(p => p.OrderId, "UX_Payments_ConfirmedOrder").IsUnique().HasFilter("[Status] = 2");
        payments.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Payments_Method", "[Method] IN (1, 2, 3)");
            t.HasCheckConstraint("CK_Payments_Status", "[Status] IN (1, 2, 3, 4)");
            t.HasCheckConstraint("CK_Payments_Amount", "[AmountMyr] > 0 AND [Currency] = N'MYR'");
            t.HasCheckConstraint("CK_Payments_Confirmation",
                "([Status] = 2 AND [ConfirmedAtUtc] IS NOT NULL AND (([Method] = 1 AND [ResolvedByStaffAccountId] IS NOT NULL) OR ([Method] <> 1 AND [ResolvedByStaffAccountId] IS NULL))) OR ([Status] <> 2 AND [ConfirmedAtUtc] IS NULL AND [ResolvedByStaffAccountId] IS NULL)");
        });
        builder.Entity<Shift>().HasOne(s=>s.Attendance).WithOne().HasForeignKey<Attendance>(a=>a.ShiftId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Attendance>().ToTable(t=>t.HasCheckConstraint("CK_Attendance_Order","[CheckedOut] IS NULL OR [CheckedOut] >= [CheckedIn]"));
        builder.Entity<Shift>().ToTable(t=>t.HasCheckConstraint("CK_Shift_End","[End] > [Start]"));
        builder.Entity<Shift>().HasOne(s=>s.Employee).WithMany().HasForeignKey(s=>s.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Shift>().HasOne(s=>s.Branch).WithMany().HasForeignKey(s=>s.BranchId).OnDelete(DeleteBehavior.Restrict);
        const string activeManager = "[IsActive] = 1 AND [Role] = N'Manager'";
        builder.Entity<StaffBranch>().HasIndex(x => x.BranchId).IsUnique().HasFilter(activeManager);
        builder.Entity<StaffBranch>().HasIndex(x => x.StaffAccountId).IsUnique().HasFilter(activeManager);
        builder.Entity<CatalogProduct>().ToTable(t => { t.HasCheckConstraint("CK_Product_Price", "[PriceMyr] > 0"); t.HasCheckConstraint("CK_Product_Units", "[UnitsPerPack] >= 1"); });
        builder.Entity<OrderLine>().HasOne<CatalogProduct>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<BranchHiddenProduct>().HasOne(h => h.Branch).WithMany().HasForeignKey(h => h.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<OrderLine>().ToTable(t => t.HasCheckConstraint("CK_OrderLines_Quantity", "[Quantity] BETWEEN 1 AND 2"));
        builder.Entity<Order>().ToTable(t => t.HasCheckConstraint("CK_Orders_Status", "[Status] IN (N'Received', N'Accepted')"));
        builder.Entity<Order>().HasOne(o => o.Attempt).WithOne().HasForeignKey<Order>(o => o.AttemptId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<CheckoutAttempt>().HasOne(a => a.Branch).WithMany().HasForeignKey(a => a.BranchId).OnDelete(DeleteBehavior.Restrict);
    }

    public DbSet<StaffAccount> StaffAccounts => Set<StaffAccount>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<StaffBranch> StaffBranches => Set<StaffBranch>();
    public DbSet<OrganizationOwnership> Ownerships => Set<OrganizationOwnership>();
    public DbSet<StaffInvitation> Invitations => Set<StaffInvitation>();
    public DbSet<StaffAccessAudit> AccessAudits => Set<StaffAccessAudit>();
    public DbSet<OwnershipTransfer> OwnershipTransfers => Set<OwnershipTransfer>();
}

[Index(nameof(Email), IsUnique = true)]
public class StaffAccount
{
    public int Id { get; set; }
    [MaxLength(254)] public string Email { get; set; } = "";
    [MaxLength(500)] public string PasswordHash { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public Guid SecurityVersion { get; set; } = Guid.NewGuid();
}
[Index(nameof(BID), IsUnique = true)]
public class Branch
{
    [Column("bID"), MaxLength(8)] public string BID { get; set; } = "";
    public int Id { get; set; }
    [MaxLength(100)] public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
[PrimaryKey(nameof(StaffAccountId), nameof(BranchId))]
public class StaffBranch
{
    public int StaffAccountId { get; set; }
    public StaffAccount StaffAccount { get; set; } = null!;
    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    [MaxLength(20)] public string Role { get; set; } = "Staff";
    public bool IsActive { get; set; } = true;
}
public class OrganizationOwnership
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = 1;
    public int OwnerStaffAccountId { get; set; }
    public StaffAccount OwnerStaffAccount { get; set; } = null!;
}
[Index(nameof(TokenHash), IsUnique = true)]
public class StaffInvitation
{
    public int Id { get; set; }
    [MaxLength(254)] public string Email { get; set; } = "";
    [MaxLength(64)] public string TokenHash { get; set; } = "";
    [MaxLength(20)] public string Role { get; set; } = "Staff";
    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public int IssuerId { get; set; }
    public StaffAccount Issuer { get; set; } = null!;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
public class StaffAccessAudit
{
    public long Id { get; set; }
    public int? ActorId { get; set; }
    [MaxLength(500)] public string Description { get; set; } = "";
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}

[Index(nameof(TokenHash), IsUnique = true)]
public class OwnershipTransfer
{
    public int Id { get; set; }
    public int PreviousOwnerId { get; set; }
    public int TargetId { get; set; }
    public StaffAccount Target { get; set; } = null!;
    [MaxLength(64)] public string TokenHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
}
