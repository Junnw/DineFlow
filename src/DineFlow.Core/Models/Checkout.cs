using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Models;

[Table("checkoutattempt_dup")]
[Index(nameof(GuestHash), nameof(Revision), IsUnique = true)]
[Index(nameof(RecoveryHash), IsUnique = true)]
public class CheckoutAttempt
{
    [Key] public Guid Id { get; set; }
    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    [MaxLength(64)] public string GuestHash { get; set; } = "";
    public Guid Revision { get; set; }
    [MaxLength(64)] public string RequestHash { get; set; } = "";
    [MaxLength(64)] public string RecoveryHash { get; set; } = "";
    [MaxLength(32)] public string CatalogVersion { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset GuestExpiresAtUtc { get; set; }
    public AttemptState State { get; set; }
}
public enum AttemptState { Open, Committed, ClosedWithoutOrder }

[Index(nameof(AttemptId), IsUnique = true)]
public class Order
{
    public long Id { get; set; }
    public Guid AttemptId { get; set; }
    [ForeignKey(nameof(AttemptId))] public CheckoutAttempt Attempt { get; set; } = null!;
    public DateTimeOffset CreatedAtUtc { get; set; }
    [MaxLength(16)] public string Status { get; set; } = OrderStatus.AwaitingPayment;
    [MaxLength(12)] public string Mode { get; set; } = "Takeaway";
    [MaxLength(3)] public string Currency { get; set; } = "MYR";
    [Precision(18,2)] public decimal Total { get; set; }
    public List<OrderLine> Lines { get; set; } = [];
}

[PrimaryKey(nameof(OrderId), nameof(ProductId))]
public class OrderLine
{
    public long OrderId { get; set; }
    [MaxLength(32)] public string ProductId { get; set; } = "";
    [MaxLength(200)] public string Name { get; set; } = "";
    [MaxLength(120)] public string Portion { get; set; } = "";
    [Precision(18,2)] public decimal UnitPrice { get; set; }
    [Range(1,2)] public int Quantity { get; set; }
}
