using System.Text.Json;
namespace DineFlow.Checkout;
public record Product(string Id, string Name, string Portion, decimal Price);
public record Basket(string Branch, Guid Revision, Dictionary<string,int> Items);
public record Review(Guid AttemptId, string RecoveryCode, List<DineFlow.Models.OrderLine> Lines);
public class MenuCatalog(IWebHostEnvironment env)
{
    public const string Version = "mock-2026-11-19-v3";
    public Dictionary<string,Product> Products { get; } = JsonSerializer.Deserialize<Product[]>(File.ReadAllText(Path.Combine(env.ContentRootPath,"Catalog","takeaway.json")))!.ToDictionary(x=>x.Id);
}
