using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Models;

public class CatalogProduct
{
    [MaxLength(32)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(40)] public string CategoryCode { get; set; } = "";
    [Required, MaxLength(200)] public string NameEn { get; set; } = "";
    [Required, MaxLength(200)] public string NameMs { get; set; } = "";
    [Required, MaxLength(200)] public string NameZhHans { get; set; } = "";
    [Required, MaxLength(1000)] public string DescriptionEn { get; set; } = "";
    [Required, MaxLength(1000)] public string DescriptionMs { get; set; } = "";
    [Required, MaxLength(1000)] public string DescriptionZhHans { get; set; } = "";
    [Required, MaxLength(120)] public string Portion { get; set; } = "";
    public int UnitsPerPack { get; set; }
    [Precision(18,2)] public decimal PriceMyr { get; set; }
    [Timestamp] public byte[] Revision { get; set; } = [];
}
[PrimaryKey(nameof(BranchId), nameof(ProductId))]
public class BranchHiddenProduct
{
    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    [MaxLength(32)] public string ProductId { get; set; } = "";
    public CatalogProduct Product { get; set; } = null!;
}
