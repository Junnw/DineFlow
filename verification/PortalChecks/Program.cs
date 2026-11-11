using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using DineFlow.Models;
using DineFlow.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

if (args.Length != 2)
    throw new ArgumentException("Pass the customer and staff publish directories.");

var customerPublish = Path.GetFullPath(args[0]);
var staffPublish = Path.GetFullPath(args[1]);
var customerPort = FreePort();
var staffPort = FreePort();
while (staffPort == customerPort)
    staffPort = FreePort();
var database = "DineFlowPortalCheck_" + Guid.NewGuid().ToString("N");
var connection = $@"Server=(localdb)\MSSQLLocalDB;Database={database};Integrated Security=true;TrustServerCertificate=true";
var options = new DbContextOptionsBuilder<PortalDb>().UseSqlServer(connection).Options;
await using var db = new PortalDb(options);
Process? staffServer = null;
Process? customerServer = null;
var password = "Test-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
try
{
    Check(await BootstrapOwner() == 0, "Staff CLI bootstraps first Owner");
    Check(await BootstrapOwner() != 0, "Staff CLI rejects a second bootstrap");
    Check(await db.Ownerships.CountAsync() == 1, "Exactly one Owner exists");
    Check((await db.Database.GetPendingMigrationsAsync()).Count() == 0, "Shared migration history is current");
    var owner = await db.StaffAccounts.SingleAsync();
    var manager = Account("manager@example.invalid");
    var staff = Account("staff@example.invalid");
    var branch = new Branch { Name = "Isolated verification branch" };
    var otherBranch = new Branch { Name = "Other verification branch" };
    db.AddRange(manager, staff, branch, otherBranch);
    db.StaffBranches.AddRange(
        new StaffBranch { StaffAccount = manager, Branch = branch, Role = "Manager" },
        new StaffBranch { StaffAccount = staff, Branch = branch, Role = "Staff" });
    await db.SaveChangesAsync();
    var security = new PortalSecurity(db);
    Check(await security.CanInvite(owner.Id, branch.Id, "Manager"), "Owner can invite manager");
    Check(await security.CanInvite(manager.Id, branch.Id, "Staff"), "Manager can invite own-branch staff");
    Check(!await security.CanInvite(manager.Id, otherBranch.Id, "Staff"), "Manager cannot invite across branches");
    Check(!await security.CanInvite(manager.Id, branch.Id, "Manager"), "Manager cannot invite managers");
    Check(!await security.CanInvite(owner.Id, branch.Id, "Owner"), "Invitations cannot grant ownership");
    staffServer = StartServer(staffPublish, "DineFlow.Staff", staffPort);
    customerServer = StartServer(customerPublish, "DineFlow.Customer", customerPort);
    using var anonymous = Client();
    using var customer = Client(customerPort);
    await WaitForServer(anonymous, staffServer);
    await WaitForServer(customer, customerServer);

    Check((await anonymous.GetAsync("/Staff")).StatusCode == HttpStatusCode.Redirect, "Staff home challenges anonymous user");
    Check((await anonymous.GetAsync("/Staff/Access")).IsSuccessStatusCode, "Staff sign-in is available");
    Check((await anonymous.GetAsync("/css/staff.css")).IsSuccessStatusCode, "Staff stylesheet is available");
    Check((await anonymous.GetAsync("/Customer/Browse")).StatusCode == HttpStatusCode.NotFound, "Staff host rejects customer routes");
    Check((await customer.GetAsync("/Customer/Browse")).IsSuccessStatusCode, "Customer browse is available");
    Check((await customer.GetAsync("/Display/Board")).IsSuccessStatusCode, "Public display is available");
    Check((await customer.GetAsync("/css/customer.css")).IsSuccessStatusCode, "Customer stylesheet is available");
    Check(!(await customer.GetStringAsync("/")).Contains("/Staff", StringComparison.OrdinalIgnoreCase), "Customer home omits staff links");
    foreach (var path in new[] { "/Staff", "/Staff/Access", "/Staff/Access/Accept", "/Staff/Team", "/Access", "/css/staff.css" })
        Check((await customer.GetAsync(path)).StatusCode == HttpStatusCode.NotFound, $"Customer host rejects {path}");
    using var emptyForm = new FormUrlEncodedContent(Array.Empty<KeyValuePair<string, string>>());
    Check((await customer.PostAsync("/Staff/Access", emptyForm)).StatusCode == HttpStatusCode.NotFound, "Customer host rejects staff sign-in POST");

    Check((await anonymous.PostAsync("/Staff/Access", new FormUrlEncodedContent(new Dictionary<string,string>()))).StatusCode == HttpStatusCode.BadRequest, "Missing antiforgery token rejected");
    using var ownerClient = Client();
    using var managerClient = Client();
    using var staffClient = Client();
    await Login(ownerClient, owner.Email, 0);
    await Login(managerClient, manager.Email, branch.Id);
    await Login(staffClient, staff.Email, branch.Id);
    Check((await ownerClient.GetStringAsync("/Staff")).Contains("Owner workspace"), "Owner layout renders");
    Check((await managerClient.GetStringAsync("/Staff")).Contains("Manager workspace"), "Manager layout renders");
    Check((await staffClient.GetStringAsync("/Staff")).Contains("Staff workspace"), "Staff layout renders");
    Check((await staffClient.GetAsync("/Staff/Team")).StatusCode == HttpStatusCode.Redirect, "Staff denied team management");
    var response = await Post(managerClient, "/Staff/Team", new() { ["Email"]="new@example.invalid", ["Role"]="Owner", ["BranchId"]=branch.Id.ToString() });
    Check((await response.Content.ReadAsStringAsync()).Contains("validation-summary-errors"), "Forged Owner role rejected");
    response = await Post(managerClient, "/Staff/Team", new() { ["Email"]="new@example.invalid", ["Role"]="Staff", ["BranchId"]=otherBranch.Id.ToString() });
    Check(response.StatusCode == HttpStatusCode.Redirect, "Cross-branch invitation denied at endpoint");
    response = await Post(managerClient, "/Staff/Team", new() { ["Email"]="new@example.invalid", ["Role"]="Staff", ["BranchId"]=branch.Id.ToString() });
    var html = await response.Content.ReadAsStringAsync();
    var code = Regex.Match(html, "id=\"invitation-code\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
    Check(code.Length == 64, "Invitation issued");
    using var recipient = Client();
    var fields = new Dictionary<string,string> { ["Token"]=code, ["Email"]="new@example.invalid", ["Password"]=password };
    response = await Post(recipient, "/Staff/Access/Accept", fields);
    Check(response.StatusCode == HttpStatusCode.Redirect, "Invitation accepted");
    response = await Post(recipient, "/Staff/Access/Accept", fields);
    Check((await response.Content.ReadAsStringAsync()).Contains("invalid, expired or revoked"), "Invitation replay rejected");
    response = await Post(ownerClient, "/Staff/Ownership", new() { ["targetId"]=manager.Id.ToString(), ["password"]=password }, "/Staff/Ownership/Transfer");
    var transferHtml = await response.Content.ReadAsStringAsync();
    var transferCode = Regex.Match(transferHtml, "id=\"transfer-code\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
    Check(transferCode.Length == 64, "Owner issued transfer code");
    response = await Post(managerClient, "/Staff/Access/Transfer", new() { ["token"]=transferCode, ["password"]=password });
    Check(response.StatusCode == HttpStatusCode.Redirect, "Successor accepted ownership");
    Check((await ownerClient.GetAsync("/Staff/Ownership")).StatusCode == HttpStatusCode.Redirect, "Previous Owner session invalidated");
    staff.IsActive = false;
    await db.SaveChangesAsync();
    Check((await staffClient.GetAsync("/Staff")).StatusCode == HttpStatusCode.Redirect, "Suspension invalidates existing cookie");
    Console.WriteLine("All portal checks passed.");
}
finally
{
    foreach (var server in new[] { staffServer, customerServer })
    {
        using var process = server;
        if (process is { HasExited: false })
        {
            process.Kill(true);
            await process.WaitForExitAsync();
        }
    }
    // Delete only this run's randomly named isolated test database.
    await db.Database.EnsureDeletedAsync();
}

async Task<int> BootstrapOwner()
{
    var start = HostProcess(staffPublish, "DineFlow.Staff");
    start.ArgumentList.Add("--setup-owner");
    start.RedirectStandardInput = true;
    using var process = Process.Start(start)!;
    await process.StandardInput.WriteLineAsync("owner@example.invalid");
    await process.StandardInput.WriteLineAsync(password);
    process.StandardInput.Close();
    await process.WaitForExitAsync();
    return process.ExitCode;
}

Process StartServer(string directory, string assembly, int port)
{
    var start = HostProcess(directory, assembly);
    start.Environment["ASPNETCORE_URLS"] = $"https://localhost:{port}";
    return Process.Start(start)!;
}

ProcessStartInfo HostProcess(string directory, string assembly)
{
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true };
    start.ArgumentList.Add(Path.Combine(directory, assembly + ".dll"));
    start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
    start.Environment["DOTNET_ENVIRONMENT"] = "Production";
    if (assembly == "DineFlow.Staff")
        start.Environment["ConnectionStrings__Portal"] = connection;
    return start;
}

static int FreePort()
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    return ((IPEndPoint)listener.LocalEndpoint).Port;
}

static async Task WaitForServer(HttpClient client, Process process)
{
    for (var attempt = 0; attempt < 30 && !process.HasExited; attempt++)
    {
        try
        {
            using var response = await client.GetAsync("/");
            return;
        }
        catch (HttpRequestException)
        {
            await Task.Delay(300);
        }
    }
    throw new InvalidOperationException("Published host did not start.");
}

StaffAccount Account(string email)
{
    var account = new StaffAccount { Email = email.ToUpperInvariant() };
    account.PasswordHash = new PasswordHasher<StaffAccount>().HashPassword(account, password);
    return account;
}
HttpClient Client(int? port = null) => new(new HttpClientHandler
{
    AllowAutoRedirect = false,
    CookieContainer = new CookieContainer(),
    // This test connects only to localhost with the existing development certificate.
    ServerCertificateCustomValidationCallback = (request, certificate, chain, errors) =>
        request.RequestUri?.Host == "localhost"
}) { BaseAddress = new Uri($"https://localhost:{port ?? staffPort}") };
async Task Login(HttpClient client, string email, int branch)
{
    var response = await Post(client, "/Staff/Access", new() { ["Email"]=email, ["Password"]=password, ["BranchId"]=branch.ToString() });
    Check(response.StatusCode == HttpStatusCode.Redirect, "Credentials accepted");
}
async Task<HttpResponseMessage> Post(HttpClient client, string path, Dictionary<string,string> fields, string? destination = null)
{
    var html = await client.GetStringAsync(path);
    var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
    fields["__RequestVerificationToken"] = WebUtility.HtmlDecode(token);
    return await client.PostAsync(destination ?? path, new FormUrlEncodedContent(fields));
}
void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    Console.WriteLine("PASS " + description);
}
