using System.Security.Cryptography;
using System.Text.Json;
using DineFlow.Checkout;
using DineFlow.Models;
using DineFlow.Payments;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Areas.Customer.Controllers;

[Area("Customer"), RequireHttps, AutoValidateAntiforgeryToken, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PaymentsController(PortalDb db, PaymentService payments, IDataProtectionProvider protection,
    IConfiguration configuration) : Controller
{
    private sealed record PaymentRequest(Guid AttemptId, string GuestHash, Guid Key);
    private IDataProtector Requests => protection.CreateProtector("DineFlow.PaymentRequest.v1");
    private bool SimulationEnabled => configuration.GetValue<bool>("Payments:EnableDemoSimulation");

    private async Task<(int Status, Order? Order, string Hash)> FindOrder(Guid attemptId)
    {
        var guest = GuestAccess.Read(Request, protection);
        if (guest is null) return (401, null, "");
        var hash = GuestAccess.Hash(guest.Secret);
        var order = await db.Orders.AsNoTracking().Include(o => o.Attempt)
            .SingleOrDefaultAsync(o => o.AttemptId == attemptId && o.Mode == "Takeaway" && o.Attempt.GuestHash == hash);
        if (order is null) return (404, null, hash);
        if (order.Attempt.GuestExpiresAtUtc <= DateTimeOffset.UtcNow) return (401, null, hash);
        return (200, order, hash);
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid attemptId)
    {
        var (status, order, hash) = await FindOrder(attemptId);
        if (order is null) return StatusCode(status);
        var current = await db.Payments.AsNoTracking().Where(p => p.OrderId == order.Id)
            .OrderByDescending(p => p.Status == PaymentStatus.Confirmed || p.Status == PaymentStatus.Pending)
            .ThenByDescending(p => p.Id).FirstOrDefaultAsync();
        if (current?.Status == PaymentStatus.Confirmed)
            return RedirectToAction(nameof(Receipt), new { attemptId });
        if (order.Status != OrderStatus.AwaitingPayment) return Conflict();
        ViewBag.Order = order;
        ViewBag.SimulationEnabled = SimulationEnabled;
        ViewBag.RequestToken = Requests.Protect(JsonSerializer.Serialize(new PaymentRequest(attemptId, hash, Guid.NewGuid())));
        return View(current);
    }

    [HttpPost]
    public async Task<IActionResult> Start(Guid attemptId, PaymentMethod method, string requestToken)
    {
        if (!ModelState.IsValid || !Enum.IsDefined(method) || string.IsNullOrEmpty(requestToken) ||
            !await HasOnlyFields("attemptId", "method", "requestToken")) return BadRequest();
        var (status, order, hash) = await FindOrder(attemptId);
        if (order is null) return StatusCode(status);
        if (method != PaymentMethod.Cash && !SimulationEnabled) return Conflict();
        PaymentRequest? request;
        try { request = JsonSerializer.Deserialize<PaymentRequest>(Requests.Unprotect(requestToken)); }
        catch (CryptographicException) { return BadRequest(); }
        catch (JsonException) { return BadRequest(); }
        if (request is null || request.AttemptId != attemptId || request.GuestHash != hash || request.Key == Guid.Empty)
            return BadRequest();
        return Next(attemptId, await payments.Start(order.Id, request.Key, method, hash));
    }

    [HttpPost]
    public async Task<IActionResult> RunSimulation(Guid attemptId, long paymentId, DemoResult scenario)
    {
        if (!ModelState.IsValid || !Enum.IsDefined(scenario) || !await HasOnlyFields("attemptId", "paymentId", "scenario"))
            return BadRequest();
        var (status, order, hash) = await FindOrder(attemptId);
        if (order is null) return StatusCode(status);
        if (!SimulationEnabled) return Conflict();
        return Next(attemptId, await payments.Resolve(order.Id, paymentId, scenario, hash));
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(Guid attemptId, long paymentId)
    {
        if (!ModelState.IsValid || !await HasOnlyFields("attemptId", "paymentId")) return BadRequest();
        var (status, order, hash) = await FindOrder(attemptId);
        if (order is null) return StatusCode(status);
        return Next(attemptId, await payments.Resolve(order.Id, paymentId, DemoResult.Cancelled, hash, cancelOnly: true));
    }

    [HttpGet]
    public async Task<IActionResult> Receipt(Guid attemptId)
    {
        var (status, order, _) = await FindOrder(attemptId);
        if (order is null) return StatusCode(status);
        var receipt = await payments.Receipts.SingleOrDefaultAsync(p => p.OrderId == order.Id);
        ViewData["Language"] = CustomerLanguage.Read(Request) ?? "en";
        return receipt is null ? RedirectToAction(nameof(Index), new { attemptId }) : View(receipt);
    }

    private async Task<bool> HasOnlyFields(params string[] names)
    {
        if (!Request.HasFormContentType) return false;
        var allowed = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase) { "__RequestVerificationToken" };
        return (await Request.ReadFormAsync()).All(field => allowed.Contains(field.Key) && field.Value.Count == 1)
            && Request.Query.Count == 0;
    }

    private IActionResult Next(Guid attemptId, PaymentResult result) => result.Status == 200
        ? RedirectToAction(result.Payment?.Status == PaymentStatus.Confirmed ? nameof(Receipt) : nameof(Index), new { attemptId })
        : StatusCode(result.Status);
}
