using DineFlow.Models;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
namespace DineFlow.Checkout;
public record Product(string Id,string Name,string Description,string Portion,decimal Price,string Revision);
public record Basket(string Branch,Guid Revision,Dictionary<string,int> Items);
public record Review(Guid AttemptId,string RecoveryCode,List<OrderLine> Lines);
public class MenuCatalog(PortalDb db)
{
    public async Task<Dictionary<string,Product>> Read(string branchCode,HttpRequest request)
    {
        var rows = await db.Products.AsNoTracking().Where(p=>db.Branches.Any(b=>b.BID==branchCode && b.IsActive &&
            !db.BranchHiddenProducts.Any(h=>h.BranchId==b.Id && h.ProductId==p.Id))).OrderBy(p=>p.NameEn).ToListAsync();
        var language = request.GetTypedHeaders().AcceptLanguage?.Where(l=>l.Quality.GetValueOrDefault(1)>0)
            .OrderByDescending(l=>l.Quality.GetValueOrDefault(1)).Select(l=>l.Value.ToString().Split('-')[0].ToLowerInvariant())
            .FirstOrDefault(l=>l is "ms" or "zh" or "en");
        return rows.ToDictionary(p=>p.Id,p=> new Product(p.Id,
            language=="ms"?p.NameMs:language=="zh"?p.NameZhHans:p.NameEn,
            language=="ms"?p.DescriptionMs:language=="zh"?p.DescriptionZhHans:p.DescriptionEn,
            p.Portion,p.PriceMyr,Convert.ToHexString(p.Revision)));
    }
    public static string Version(Basket basket,Dictionary<string,Product> products)
    {
        var revisions = basket.Items.Keys.Order(StringComparer.Ordinal).Select(id=>products[id].Revision);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|",revisions))))[..32];
    }
}
