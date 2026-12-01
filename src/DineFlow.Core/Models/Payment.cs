using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Models;

public enum PaymentMethod { Cash = 1, CardSimulation, GatewaySimulation }
public enum PaymentStatus { Pending = 1, Confirmed, Failed, Cancelled }
public enum DemoResult { Success = 1, Failure, Pending, Cancelled }

[Index(nameof(RequestKey), IsUnique = true)]
[Index(nameof(Reference), IsUnique = true)]
public sealed class Payment
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public Guid RequestKey { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    [Precision(18, 2)] public decimal AmountMyr { get; set; }
    [MaxLength(3)] public string Currency { get; set; } = "MYR";
    [MaxLength(36)] public string Reference { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? ConfirmedAtUtc { get; set; }
    public int? ResolvedByStaffAccountId { get; set; }
}
