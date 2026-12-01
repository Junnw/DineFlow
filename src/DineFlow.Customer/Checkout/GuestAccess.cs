using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace DineFlow.Checkout;

internal static class GuestAccess
{
    public const string Cookie = "__Host-DineFlowGuest";
    public sealed record Credential(string Secret, DateTimeOffset Expires);

    public static IDataProtector Protector(IDataProtectionProvider provider) =>
        provider.CreateProtector("DineFlow.Customer.Guest.v1");

    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static Credential? Read(HttpRequest request, IDataProtectionProvider provider)
    {
        if (!request.Cookies.TryGetValue(Cookie, out var value)) return null;
        try
        {
            var guest = JsonSerializer.Deserialize<Credential>(Protector(provider).Unprotect(value));
            return guest?.Expires > DateTimeOffset.UtcNow ? guest : null;
        }
        catch (CryptographicException) { return null; }
        catch (JsonException) { return null; }
    }
}
