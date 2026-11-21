using System.ComponentModel.DataAnnotations;
using DineFlow.Models;

namespace DineFlow.Areas.Staff.Models;

public class ProductFormVm
{
    public static readonly string[] Categories = ["beverages", "curry", "desserts", "kampung-mee-hoon", "mango", "mee-siam", "nasi-lemak", "noodles", "signature", "snacks", "toast", "vegetarian"];
    [Required, StringLength(40)] public string CategoryCode { get; set; } = "";
    [Required, StringLength(200)] public string NameEn { get; set; } = "";
    [Required, StringLength(200)] public string NameMs { get; set; } = "";
    [Required, StringLength(200)] public string NameZhHans { get; set; } = "";
    [Required, StringLength(1000)] public string DescriptionEn { get; set; } = "";
    [Required, StringLength(1000)] public string DescriptionMs { get; set; } = "";
    [Required, StringLength(1000)] public string DescriptionZhHans { get; set; } = "";
    [Required, StringLength(120)] public string Portion { get; set; } = "";
    [Range(1,int.MaxValue)] public int UnitsPerPack { get; set; } = 1;
    [Range(typeof(decimal),"0.01","9999999999999999.99")] public decimal PriceMyr { get; set; }

    public static ProductFormVm From(CatalogProduct p) => new() {
        CategoryCode = p.CategoryCode,
        NameEn = p.NameEn,
        NameMs = p.NameMs,
        NameZhHans = p.NameZhHans,
        DescriptionEn = p.DescriptionEn,
        DescriptionMs = p.DescriptionMs,
        DescriptionZhHans = p.DescriptionZhHans,
        Portion = p.Portion,
        UnitsPerPack = p.UnitsPerPack,
        PriceMyr = p.PriceMyr,
    };
    public void Apply(CatalogProduct p)
    {
        p.CategoryCode = CategoryCode.Trim();
        p.NameEn = NameEn.Trim();
        p.NameMs = NameMs.Trim();
        p.NameZhHans = NameZhHans.Trim();
        p.DescriptionEn = DescriptionEn.Trim();
        p.DescriptionMs = DescriptionMs.Trim();
        p.DescriptionZhHans = DescriptionZhHans.Trim();
        p.Portion = Portion.Trim();
        p.UnitsPerPack = UnitsPerPack;
        p.PriceMyr = PriceMyr;
    }
}
public record CatalogList(List<CatalogProduct> Products, List<Branch> Branches, int? Selected, HashSet<string> Hidden);
