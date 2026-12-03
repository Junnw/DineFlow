using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using DineFlow.Models;
using DineFlow.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

const string productionBaseline = "20261123000100_OrderAcknowledgement";
const string paymentsMigration = "20261201182237_AddOrderPayments";
if (args.Length == 2 && args[0] == "--write-fresh-sql")
{
    using var scriptDb = new PortalDb(new DbContextOptionsBuilder<PortalDb>()
        .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=UnusedScriptGeneration;Integrated Security=true").Options);
    var sql = scriptDb.GetService<IMigrator>().GenerateScript("0", productionBaseline,
        MigrationsSqlGenerationOptions.NoTransactions);
    var seedStart = sql.IndexOf("INSERT Products (", StringComparison.Ordinal);
    var seedEnd = sql.IndexOf("DECLARE @missing", seedStart, StringComparison.Ordinal);
    if (seedStart < 0 || seedEnd < seedStart)
        throw new InvalidOperationException("Historical demo seed boundaries changed. Review the generated script.");
    sql = sql.Remove(seedStart, seedEnd - seedStart);
    sql = "SET XACT_ABORT ON;\nBEGIN TRANSACTION;\nIF EXISTS (SELECT 1 FROM sys.tables WHERE is_ms_shipped = 0)\n"
        + "    THROW 51010, 'Fresh installation requires an empty database.', 1;\nGO\n" + sql + "\nCOMMIT;\nGO\n";
    await File.WriteAllTextAsync(args[1], sql);
    return;
}
var freshOnly = args.Length == 3 && args[2] == "--fresh-install";
var freshCumulative = args.Length == 3 && args[2] == "--fresh-cumulative";
const string fulfillmentMigration = "20261203000100_GateTakeawayFulfillmentOnPayment";
var basketOnly = args.Length == 3 && args[2] == "--session-basket";
var paymentOnly = args.Length == 3 && args[2] == "--m09";
var managerOnly = args.Length == 3 && args[2] == "--manager-race";
if (args.Length != 2 && !managerOnly && !freshOnly && !freshCumulative && !basketOnly && !paymentOnly)
    throw new ArgumentException("Pass Customer and Staff publish directories, optionally followed by --manager-race, --session-basket, --fresh-install or --m09.");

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
    if (paymentOnly)
    {
        Console.WriteLine($"Disposable database: {database}");
        Check(await BootstrapOwner() == 0, "M09 demo fixture bootstrapped");
        await CheckPayments();
        return;
    }
    if (basketOnly)
    {
        Console.WriteLine($"Disposable database: {database}");
        Check(await BootstrapOwner() == 0, "Demo fixture bootstrapped");
        staffServer = StartServer(staffPublish, "DineFlow.Staff", staffPort);
        customerServer = StartServer(customerPublish, "DineFlow.Customer", customerPort);
        using var staffProbe = Client();
        using var customerProbe = Client(customerPort);
        await WaitForServer(staffProbe, staffServer);
        await WaitForServer(customerProbe, customerServer);
        await CheckBasketRestart();
        Console.WriteLine("Approach 1 session-basket verification passed.");
        return;
    }
    if (freshOnly || freshCumulative)
    {
        Console.WriteLine($"Disposable database: {database}");
        Check(await BootstrapOwner() != 0, "Production bootstrap rejects unapplied schema");
        // Create only the database. The reviewed script must create all application objects.
        await db.GetService<Microsoft.EntityFrameworkCore.Storage.IRelationalDatabaseCreator>().CreateAsync();
        var script = await File.ReadAllTextAsync("deployment/sql/fresh-production.sql");
        await db.Database.OpenConnectionAsync();
        foreach (var batch in Regex.Split(script, @"^GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
            if (!string.IsNullOrWhiteSpace(batch))
                await db.Database.ExecuteSqlRawAsync(batch);
        await db.Database.CloseConnectionAsync();
        await db.Database.OpenConnectionAsync();
        try
        {
            await db.Database.ExecuteSqlRawAsync(Regex.Split(script, @"^GO\s*$",
                RegexOptions.Multiline | RegexOptions.IgnoreCase)[0]);
            throw new InvalidOperationException("Fresh script accepted an existing schema.");
        }
        catch (Microsoft.Data.SqlClient.SqlException error) when (error.Number == 51010)
        {
            Console.WriteLine("PASS Fresh script rejects existing schema with SQL 51010");
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("IF @@TRANCOUNT > 0 ROLLBACK;");
            await db.Database.CloseConnectionAsync();
        }
        var paymentScript = await File.ReadAllTextAsync("deployment/sql/upgrade-m09.sql");
        await db.Database.OpenConnectionAsync();
        foreach (var batch in Regex.Split(paymentScript, @"^GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
            if (!string.IsNullOrWhiteSpace(batch))
                await db.Database.ExecuteSqlRawAsync(batch);
        await db.Database.CloseConnectionAsync();
        await db.Database.MigrateAsync(fulfillmentMigration);
        Check(await BootstrapOwner() == 0, "Production first Owner initialized");
        Check(await BootstrapOwner() != 0, "Repeated setup rejected");
        var migrations = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        foreach (var migration in migrations) Console.WriteLine("Migration: " + migration);
        Check(migrations.Length == 10 && migrations[^3] == productionBaseline && migrations[^2] == paymentsMigration && migrations[^1] == fulfillmentMigration,
            "Eight historical migrations plus M09 and fulfillment applied");
        Check(db.Database.GetMigrations().SequenceEqual(migrations), "Production artifact matches applied migrations");
        await CheckManagerIndexes();
        Check(await db.Ownerships.CountAsync() == 1 && await db.StaffAccounts.CountAsync() == 1,
            "One Owner and one staff account");
        Check(await db.Branches.CountAsync() == 5 && await db.Products.CountAsync() == 0,
            "Five branches and zero products");
        Console.WriteLine("Counts: Owners=1 StaffAccounts=1 Branches=5 Products=0");
        customerServer = StartServer(customerPublish, "DineFlow.Customer", customerPort);
        using var emptyCustomer = Client(customerPort);
        await WaitForServer(emptyCustomer, customerServer);
        await Post(emptyCustomer, "/Customer/Takeaway", new(){["bID"]="bID5"}, "/Customer/Takeaway/SelectBranch");
        await Post(emptyCustomer, "/Customer/Takeaway/Menu", new(){["language"]="en"}, "/Customer/Takeaway/SetLanguage");
        var emptyMenuHtml = await emptyCustomer.GetStringAsync("/Customer/Takeaway/Menu");
        Check(emptyMenuHtml.Contains("Takeaway menu") && !emptyMenuHtml.Contains("name=\"productId\""), "Empty Customer menu loads");
        if (freshOnly) return;
        customerServer.Kill(true);
        await customerServer.WaitForExitAsync();
        customerServer.Dispose();
        customerServer = null;
        db.Products.Add(new CatalogProduct { Id = "SG01", CategoryCode = "signature", NameEn = "Egg tart",
            NameMs = "Tart telur", NameZhHans = "蛋挞", Portion = "1 box of 6 egg tarts", UnitsPerPack = 6, PriceMyr = 29.28m });
        await db.SaveChangesAsync();
    }
    if (managerOnly)
    {
        Check(await BootstrapOwner() == 0, "Disposable fixture bootstraps Owner");
        Console.WriteLine($"Disposable database: {database}");
        await CheckManagerIndexes();
        var fixtureOwner = await db.StaffAccounts.AsNoTracking().SingleAsync();
        var vacantBranch = await db.Branches.AsNoTracking().SingleAsync(b => b.BID == "bID2");
        staffServer = StartServer(staffPublish, "DineFlow.Staff", staffPort);
        using var raceOwner = Client();
        await WaitForServer(raceOwner, staffServer);
        await Login(raceOwner, fixtureOwner.Email, 0);
        await CheckAppointmentRace(raceOwner, vacantBranch.Id);
        return;
    }

    if (!freshCumulative)
    {
        await CheckLegacyMigration();
        Check(await BootstrapOwner() == 0, "Staff CLI bootstraps first Owner");
    }
    Check(await BootstrapOwner() != 0, "Staff CLI rejects a second bootstrap");
    Check(await db.Ownerships.CountAsync() == 1, "Exactly one Owner exists");
    Check((await db.Database.GetPendingMigrationsAsync()).Count() == 0, "Shared migration history is current");
    var owner = await db.StaffAccounts.SingleAsync();
    var manager = Account("manager0@example.test");
    var staff = Account("staff0@example.test");
    var branch = await db.Branches.SingleAsync(b => b.BID == "bID5");
    var otherBranch = await db.Branches.SingleAsync(b => b.BID == "bID2");
    db.AddRange(manager, staff);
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
    Check((await ownerClient.GetAsync("/Staff")).Headers.Location?.ToString().Contains("Catalog")==true,"Owner lands on Catalog");
    Check((await managerClient.GetStringAsync("/Staff")).Contains("Manager workspace"),"Manager landing");
    Check((await staffClient.GetAsync("/Staff")).Headers.Location?.ToString().Contains("Operations")==true,"Staff lands on Operations");
    await CheckSchedule(ownerClient,managerClient,staffClient,branch.Id,otherBranch.Id,manager.Id,staff.Id);
    await CheckAttendance(staffClient,managerClient,branch.Id,staff.Id,manager.Id);
    await CheckCatalog(ownerClient,managerClient,staffClient);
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
    var (winner, loser) = await CheckAppointmentRace(ownerClient, otherBranch.Id);
    Task<HttpResponseMessage> Assign(int branchId,int expected,int incoming) =>
        AssignManager(ownerClient, branchId, expected, incoming);
    async Task<int> ManagerAt(int id) => await db.StaffBranches.AsNoTracking().Where(m=>m.BranchId==id && m.IsActive && m.Role=="Manager").Select(m=>m.StaffAccountId).SingleOrDefaultAsync();
    var third=(await db.Branches.SingleAsync(b=>b.BID=="bID3")).Id;
    Check((await Assign(third,0,winner)).StatusCode==HttpStatusCode.Conflict && await ManagerAt(third)==0,"A Manager cannot manage a second branch");
    Check((await Assign(otherBranch.Id,winner,loser)).StatusCode==HttpStatusCode.Redirect && await ManagerAt(otherBranch.Id)==loser,"Atomic Manager replacement");
    Check((await Assign(otherBranch.Id,loser,0)).StatusCode==HttpStatusCode.Redirect && await ManagerAt(otherBranch.Id)==0,"Owner can leave a vacancy");
    var inviteEmail="new-manager0@example.test";
    var managerInvite=await Post(ownerClient,"/Staff/Team",new(){["Email"]=inviteEmail,["Role"]="Manager",["BranchId"]=third.ToString()});
    var managerToken=Regex.Match(await managerInvite.Content.ReadAsStringAsync(),"id=\"invitation-code\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
    Check(managerToken.Length==64,"Owner issued Manager invitation");
    await Assign(third,0,winner);
    using var inviteClient=Client();
    var acceptManager=new Dictionary<string,string>{["Email"]=inviteEmail,["Token"]=managerToken,["Password"]=password};
    var blocked=await Post(inviteClient,"/Staff/Access/Accept",acceptManager);
    Check((await blocked.Content.ReadAsStringAsync()).Contains("branch manager changed") && !await db.StaffAccounts.AnyAsync(a=>a.Email==inviteEmail.ToUpper()),"Occupied branch rejects Manager invitation without creating account");
    var vacancy = await Assign(third, winner, 0);
    Check(vacancy.StatusCode == HttpStatusCode.Redirect && await ManagerAt(third) == 0,
        $"Manager invitation fixture reopened vacancy (HTTP {(int)vacancy.StatusCode})");
    var accepted = await Post(inviteClient, "/Staff/Access/Accept", acceptManager);
    var assignedAfterInvitation = await ManagerAt(third);
    if (accepted.StatusCode != HttpStatusCode.Redirect)
    {
        var validation = Regex.Match(await accepted.Content.ReadAsStringAsync(),
            "validation-summary-errors[^>]*>.*?</ul>", RegexOptions.Singleline).Value;
        Console.WriteLine($"Manager invitation retry HTTP {(int)accepted.StatusCode}, active Manager {assignedAfterInvitation}, {validation}");
    }
    Check(accepted.StatusCode == HttpStatusCode.Redirect && assignedAfterInvitation != 0,
        "Unconsumed Manager invitation accepted after vacancy");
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
    await CheckBasketRestart();
    await CheckPayments();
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
    // A retained run can also supply catalog fixtures for browser verification.
    if (Environment.GetEnvironmentVariable("DINEFLOW_KEEP_VERIFICATION_DATABASE") == "1")
        Console.WriteLine($"Retained verification database: {database}");
    else
        await db.Database.EnsureDeletedAsync();
}

async Task<int> BootstrapOwner()
{
    var start = HostProcess(staffPublish, "DineFlow.Staff");
    start.ArgumentList.Add("--setup-owner");
    start.RedirectStandardInput = true;
    if (!freshOnly && !freshCumulative)
    {
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        start.Environment["DOTNET_ENVIRONMENT"] = "Development";
    }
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
    if (assembly == "DineFlow.Customer")
        start.Environment["Payments__EnableDemoSimulation"] = "true";
    start.Environment["ASPNETCORE_URLS"] = $"https://localhost:{port}";
    return Process.Start(start)!;
}

ProcessStartInfo HostProcess(string directory, string assembly)
{
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true };
    start.ArgumentList.Add(Path.Combine(directory, assembly + ".dll"));
    start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
    start.Environment["DOTNET_ENVIRONMENT"] = "Production";
    start.Environment["ConnectionStrings__Portal"] = connection;
    if (assembly == "DineFlow.Staff")
    {
        // Keep correlated exception stacks and SQL numbers in the runner's output.
        start.Environment["Logging__LogLevel__Microsoft.AspNetCore.Hosting.Diagnostics"] = "Information";
        start.Environment["Logging__LogLevel__Microsoft.AspNetCore.Server.Kestrel"] = "Warning";
        start.Environment["Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command"] = "Error";
    }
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
HttpClient Client(int? port = null, CookieContainer? cookies = null) => new(new HttpClientHandler
{
    AllowAutoRedirect = false,
    CookieContainer = cookies ?? new CookieContainer(),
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

Task<HttpResponseMessage> AssignManager(HttpClient client, int branchId, int expectedId, int incomingId) =>
    Post(client, "/Staff/Team", new()
    {
        ["branchId"] = branchId.ToString(),
        ["expectedId"] = expectedId.ToString(),
        ["incomingId"] = incomingId.ToString()
    }, "/Staff/Team/AssignManager");

async Task<(int Winner, int Loser)> CheckAppointmentRace(HttpClient ownerClient, int branchId)
{
    var candidateA = Account("manager-a@example.invalid");
    var candidateB=Account("manager-b@example.invalid");
    db.AddRange(candidateA,candidateB);
    await db.SaveChangesAsync();
    var race = await Task.WhenAll(
        ObserveAppointment(candidateA.Id, () => AssignManager(ownerClient, branchId, 0, candidateA.Id)),
        ObserveAppointment(candidateB.Id, () => AssignManager(ownerClient, branchId, 0, candidateB.Id)));
    var activeManagers = await db.StaffBranches.AsNoTracking()
        .Where(m => m.BranchId == branchId && m.IsActive && m.Role == "Manager")
        .Select(m => m.StaffAccountId).OrderBy(id => id).ToListAsync();
    foreach (var attempt in race)
        Console.WriteLine($"Manager appointment branch {branchId}, candidate {attempt.CandidateId}: " +
            $"HTTP {attempt.Status?.ToString() ?? "(no response)"}, redirect {attempt.Redirect ?? "(none)"}, " +
            $"{attempt.ElapsedMs} ms, detail {attempt.Detail}");
    Console.WriteLine($"Active Manager IDs after the race: [{string.Join(", ", activeManagers)}]");
    var successful = race.Where(r => r.Status == 302 && r.Redirect == "/Staff/Team").ToArray();
    Check(successful.Length == 1 &&
        race.Count(r => r.Status == 409 && r.Detail == "The branch manager changed. Reload Team.") == 1 &&
        activeManagers.SequenceEqual(successful.Select(r => r.CandidateId)),
        "Exactly one competing Owner appointment succeeds and matches the saved Manager");
    var winner = activeManagers.Single();
    return (winner, winner == candidateA.Id ? candidateB.Id : candidateA.Id);
}

async Task CheckManagerIndexes()
{
    var count = await db.Database.SqlQueryRaw<int>("""
        SELECT COUNT(*) AS [Value]
        FROM sys.indexes i
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE i.object_id = OBJECT_ID(N'dbo.StaffBranches') AND i.is_unique = 1
          AND i.is_disabled = 0 AND i.has_filter = 1 AND ic.key_ordinal = 1
          AND REPLACE(REPLACE(REPLACE(i.filter_definition, ' ', ''), '(', ''), ')', '')
              = N'[IsActive]=1AND[Role]=N''Manager'''
          AND ((i.name = N'IX_StaffBranches_BranchId' AND c.name = N'BranchId')
            OR (i.name = N'IX_StaffBranches_StaffAccountId' AND c.name = N'StaffAccountId'))
          AND NOT EXISTS (SELECT 1 FROM sys.index_columns extra
              WHERE extra.object_id = i.object_id AND extra.index_id = i.index_id AND extra.key_ordinal > 1)
        """).SingleAsync();
    Check(count == 2, "Both filtered unique Manager indexes are applied and enabled");
}

static async Task<(int CandidateId, int? Status, string? Redirect, string Detail, long ElapsedMs)>
    ObserveAppointment(int candidateId, Func<Task<HttpResponseMessage>> send)
{
    var elapsed = Stopwatch.StartNew();
    try
    {
        using var response = await send();
        var location = response.Headers.Location;
        // Redirect query strings and arbitrary HTML may contain form or session data.
        var redirect = location is null ? null : location.IsAbsoluteUri
            ? location.AbsolutePath
            : location.OriginalString.Split('?', '#')[0];
        var detail = response.ReasonPhrase ?? "(no reason phrase)";
        if (response.Content.Headers.ContentType?.MediaType == "text/plain")
        {
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
            var buffer = new char[257];
            var count = await reader.ReadBlockAsync(buffer.AsMemory());
            var body = count <= 256 ? new string(buffer, 0, count).Trim() : "";
            if (body is "The branch manager changed. Reload Team." or "Select an active branch." or
                "Choose a different assignment." or "Choose an active employee." or
                "This employee already manages a branch.")
                detail = body;
        }
        return (candidateId, (int)response.StatusCode, redirect, detail, elapsed.ElapsedMilliseconds);
    }
    catch (HttpRequestException error)
    {
        return (candidateId, (int?)error.StatusCode, null, error.HttpRequestError.ToString(),
            elapsed.ElapsedMilliseconds);
    }
    catch (OperationCanceledException)
    {
        return (candidateId, null, null, "Request timed out or was cancelled", elapsed.ElapsedMilliseconds);
    }
}
async Task CheckPayments()
{
    const string takeaway = "/Customer/Takeaway";
    const string customerPayment = "/Customer/Payments";
    const string staffPayment = "/Staff/Payments";
    const string operations = "/Staff/Operations";
    var setapak = await db.Branches.SingleAsync(b => b.BID == "bID5");
    var other = await db.Branches.SingleAsync(b => b.BID == "bID2");
    var cashier = Account("cashier@example.invalid");
    var otherStaff = Account("other-branch@example.invalid");
    db.StaffBranches.AddRange(
        new StaffBranch { StaffAccount = cashier, Branch = setapak, Role = "Staff" },
        new StaffBranch { StaffAccount = otherStaff, Branch = other, Role = "Staff" });
    await db.SaveChangesAsync();
    if (staffServer is null || customerServer is null) await StartHosts();
    var originalPaymentCount = await db.Payments.CountAsync();
    var originalOrderCount = await db.Orders.CountAsync();
    var originalLineCount = await db.OrderLines.CountAsync();
    using var guest = Client(customerPort);
    using var staff = Client();
    using var wrongBranch = Client();
    await Login(staff, cashier.Email, setapak.Id);
    await Login(wrongBranch, otherStaff.Email, other.Id);
    Check((await guest.GetAsync(staffPayment)).StatusCode == HttpStatusCode.NotFound, "Customer host rejects Staff Payments");

    async Task StartHosts()
    {
        staffServer = StartServer(staffPublish, "DineFlow.Staff", staffPort);
        customerServer = StartServer(customerPublish, "DineFlow.Customer", customerPort);
        using var staffProbe = Client();
        using var guestProbe = Client(customerPort);
        await WaitForServer(staffProbe, staffServer);
        await WaitForServer(guestProbe, customerServer);
    }

    static string Field(string html, string name) => WebUtility.HtmlDecode(Regex.Match(html,
        $"""name="{name}"[^>]*value="([^"]+)" """.TrimEnd()).Groups[1].Value);

    async Task<Order> NewOrder()
    {
        await Post(guest, takeaway, new() { ["bID"] = setapak.BID }, takeaway + "/SelectBranch");
        await Post(guest, takeaway + "/Menu", new() { ["language"] = "en" }, takeaway + "/SetLanguage");
        await Post(guest, takeaway + "/Menu", new() { ["productId"] = "SG01", ["quantity"] = "1" }, takeaway + "/Quantity");
        using var review = await Post(guest, takeaway + "/Menu", new(), takeaway + "/ReviewOrder");
        var attempt = Field(await review.Content.ReadAsStringAsync(), "id");
        using var placed = await Post(guest, takeaway + "/Menu", new() { ["id"] = attempt }, takeaway + "/Place");
        var order = await db.Orders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.AttemptId == Guid.Parse(attempt));
        Check(order.Status == OrderStatus.AwaitingPayment && (await guest.GetStringAsync(placed.Headers.Location!)).Contains($"OD-{order.Id}"),
            "Order number and snapshot exist before payment");
        Check((await guest.GetAsync(Page(order))).StatusCode == HttpStatusCode.OK, "AwaitingPayment permits payment");
        using var accepted = await Post(staff, operations, new() { ["id"] = order.Id.ToString(), ["branchId"] = setapak.Id.ToString() },
            operations + "/Accept");
        Check(accepted.StatusCode == HttpStatusCode.Conflict, "Unpaid order cannot be accepted");
        return order;
    }

    static string Page(Order order) => $"/Customer/Payments?attemptId={order.AttemptId}";
    static string Receipt(Order order) => $"/Customer/Payments/Receipt?attemptId={order.AttemptId}";
    async Task<Dictionary<string, string>> StartForm(Order order, PaymentMethod method) => new()
    {
        ["attemptId"] = order.AttemptId.ToString(), ["method"] = method.ToString(),
        ["requestToken"] = Field(await guest.GetStringAsync(Page(order)), "requestToken")
    };
    async Task<Payment> Start(Order order, PaymentMethod method)
    {
        var form = await StartForm(order, method);
        using var first = await Post(guest, Page(order), form, customerPayment + "/Start");
        using var repeat = await guest.PostAsync(customerPayment + "/Start", new FormUrlEncodedContent(form));
        Check(first.StatusCode == HttpStatusCode.Redirect && repeat.StatusCode == first.StatusCode,
            $"{method}: same request key is reusable");
        return await db.Payments.AsNoTracking().SingleAsync(p => p.OrderId == order.Id && p.Status == PaymentStatus.Pending);
    }
    Task<HttpResponseMessage> Simulate(Order order, Payment payment, string scenario) =>
        Post(guest, takeaway, new() { ["attemptId"] = order.AttemptId.ToString(), ["paymentId"] = payment.Id.ToString(),
            ["scenario"] = scenario }, customerPayment + "/RunSimulation");
    Task<HttpResponseMessage> Confirm(HttpClient actor, Order order, Payment payment) =>
        Post(actor, staffPayment, new() { ["orderId"] = order.Id.ToString(), ["paymentId"] = payment.Id.ToString() },
            staffPayment + "/ConfirmCash");
    async Task<Payment> CheckReceipt(Order order, PaymentMethod method)
    {
        var confirmed = await db.Payments.AsNoTracking().SingleAsync(p => p.OrderId == order.Id && p.Status == PaymentStatus.Confirmed);
        var saved = await db.Orders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == order.Id);
        string Snapshot(Order value) => System.Text.Json.JsonSerializer.Serialize(value.Lines.OrderBy(l => l.ProductId));
        var html = WebUtility.HtmlDecode(await guest.GetStringAsync(Receipt(order)));
        Check(saved.Status == OrderStatus.Received && saved.Total == order.Total && Snapshot(saved) == Snapshot(order) &&
            confirmed.Method == method && confirmed.AmountMyr == order.Total && confirmed.Currency == order.Currency &&
            confirmed.ConfirmedAtUtc.HasValue && html.Contains(confirmed.Reference) && html.Contains($"OD-{order.Id}") &&
            saved.Lines.All(line => html.Contains(line.Name) && html.Contains(line.UnitPrice.ToString("F2"))),
            $"{method}: one confirmed payment and receipt from unchanged saved values");
        return confirmed;
    }

    var cashOrder = await NewOrder();
    var tampered = await StartForm(cashOrder, PaymentMethod.Cash);
    tampered["amountMyr"] = "0.01";
    using var badAmount = await Post(guest, Page(cashOrder), tampered, customerPayment + "/Start");
    Check(badAmount.StatusCode == HttpStatusCode.BadRequest && await db.Payments.CountAsync() == originalPaymentCount, "Tampered amount saves no payment");
    var cash = await Start(cashOrder, PaymentMethod.Cash);
    Check((await guest.GetStringAsync(Page(cashOrder))).Contains("Awaiting cash confirmation.") &&
        (await Simulate(cashOrder, cash, "Success")).StatusCode == HttpStatusCode.Conflict, "Cash waits for Staff");
    Check((await Confirm(wrongBranch, cashOrder, cash)).StatusCode == HttpStatusCode.NotFound,
        "Wrong-branch Staff cannot confirm cash");
    var cashResults = await Task.WhenAll(Confirm(staff, cashOrder, cash), Confirm(staff, cashOrder, cash));
    Check(cashResults.All(r => r.StatusCode == HttpStatusCode.Redirect) &&
        cashResults[0].Headers.Location == cashResults[1].Headers.Location, "Concurrent cash confirmation returns same receipt");
    var paidCash = await CheckReceipt(cashOrder, PaymentMethod.Cash);
    Check(paidCash.ResolvedByStaffAccountId == cashier.Id &&
        (await wrongBranch.GetAsync($"{staffPayment}/Receipt?orderId={cashOrder.Id}")).StatusCode == HttpStatusCode.NotFound,
        "Cash audit identifies Staff and wrong branch cannot read receipt");

    var cardOrder = await NewOrder();
    var declined = await Start(cardOrder, PaymentMethod.CardSimulation);
    Check((await Simulate(cardOrder, declined, "Failure")).StatusCode == HttpStatusCode.Redirect &&
        await db.Payments.AnyAsync(p => p.Id == declined.Id && p.Status == PaymentStatus.Failed) &&
        await db.Orders.AnyAsync(o => o.Id == cardOrder.Id && o.Status == OrderStatus.AwaitingPayment) &&
        (await guest.GetAsync(Receipt(cardOrder))).StatusCode == HttpStatusCode.Redirect, "Card decline leaves order AwaitingPayment and no receipt");
    var card = await Start(cardOrder, PaymentMethod.CardSimulation);
    Check((await Confirm(staff, cardOrder, card)).StatusCode == HttpStatusCode.Conflict &&
        (await Simulate(cardOrder, card, "Success")).StatusCode == HttpStatusCode.Redirect, "Only simulator confirms Card");
    await CheckReceipt(cardOrder, PaymentMethod.CardSimulation);

    var gatewayOrder = await NewOrder();
    var cancelled = await Start(gatewayOrder, PaymentMethod.GatewaySimulation);
    using var cancellation = await Post(guest, Page(gatewayOrder), new() { ["attemptId"] = gatewayOrder.AttemptId.ToString(),
        ["paymentId"] = cancelled.Id.ToString() }, customerPayment + "/Cancel");
    Check(cancellation.StatusCode == HttpStatusCode.Redirect &&
        await db.Payments.AnyAsync(p => p.Id == cancelled.Id && p.Status == PaymentStatus.Cancelled) &&
        (await guest.GetAsync(Receipt(gatewayOrder))).StatusCode == HttpStatusCode.Redirect, "Cancelled gateway has no receipt");
    var gateway = await Start(gatewayOrder, PaymentMethod.GatewaySimulation);
    Check((await Simulate(gatewayOrder, gateway, "Pending")).StatusCode == HttpStatusCode.Redirect &&
        await db.Payments.AnyAsync(p => p.Id == gateway.Id && p.Status == PaymentStatus.Pending), "Gateway can remain pending");
    Check((await Simulate(gatewayOrder, gateway, "Success")).StatusCode == HttpStatusCode.Redirect, "Gateway confirms same pending attempt");
    var paidGateway = await CheckReceipt(gatewayOrder, PaymentMethod.GatewaySimulation);

    var expiredOrder = await NewOrder();
    var expiredForm = await StartForm(expiredOrder, PaymentMethod.Cash);
    await db.CheckoutAttempts.Where(a => a.Id == expiredOrder.AttemptId)
        .ExecuteUpdateAsync(update => update.SetProperty(a => a.GuestExpiresAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1)));
    Check((await Post(guest, takeaway, expiredForm, customerPayment + "/Start")).StatusCode == HttpStatusCode.Unauthorized &&
        !await db.Payments.AnyAsync(p => p.OrderId == expiredOrder.Id), "Expired guest cannot create payment");

    foreach (var host in new[] { staffServer!, customerServer! })
    {
        host.Kill(true);
        await host.WaitForExitAsync();
        host.Dispose();
    }
    await StartHosts();
    var refreshed = await CheckReceipt(gatewayOrder, PaymentMethod.GatewaySimulation);
    Check(refreshed.Reference == paidGateway.Reference && refreshed.ConfirmedAtUtc == paidGateway.ConfirmedAtUtc,
        "Receipt refresh after both hosts restart retains reference and confirmation time");
    Check(await db.Payments.CountAsync() == originalPaymentCount + 5 && await db.Orders.CountAsync() == originalOrderCount + 4 &&
        await db.OrderLines.CountAsync() == originalLineCount + 4,
        "Final counts: three confirmed, one failed, one cancelled, four original orders and lines");
}

async Task CheckBasketRestart()
{
    const string takeaway = "/Customer/Takeaway";
    const string menu = takeaway + "/Menu";
    const string basketCookie = "__Host-DineFlowBasket";
    var cookies = new CookieContainer();
    using var browser = Client(customerPort, cookies);
    using var firstVisit = Client(customerPort);
    Check(!(await firstVisit.GetStringAsync(takeaway)).Contains("Your basket is no longer available"),
        "First visit shows ordinary branch selection");
    Check((await firstVisit.GetAsync(menu)).StatusCode == HttpStatusCode.Redirect,
        "Direct menu visit without a basket returns to branch selection");

    async Task StartBasket()
    {
        using var branch = await Post(browser, takeaway, new() { ["bID"] = "bID5" }, takeaway + "/SelectBranch");
        if (branch.StatusCode != HttpStatusCode.Redirect)
            throw new InvalidOperationException("Could not select the test branch.");
        Check(cookies.GetCookies(browser.BaseAddress!)[basketCookie] is { Secure: true, HttpOnly: true, Path: "/" },
            "Branch selection creates a protected browser session");
        using var language = await Post(browser, menu, new() { ["language"] = "en" }, takeaway + "/SetLanguage");
        Check(language.StatusCode == HttpStatusCode.Redirect, "Test basket uses English");
        using var quantity = await Post(browser, menu, new() { ["productId"] = "SG01", ["quantity"] = "1" }, takeaway + "/Quantity");
        Check(quantity.StatusCode == HttpStatusCode.Redirect, "Test basket contains SG01");
    }

    async Task<string> ReviewBasket()
    {
        using var review = await Post(browser, menu, new(), takeaway + "/ReviewOrder");
        var id = Regex.Match(await review.Content.ReadAsStringAsync(), "name=\"id\" type=\"hidden\" value=\"([^\"]+)").Groups[1].Value;
        Check(review.IsSuccessStatusCode && Guid.TryParse(id, out _), "Basket review shows a valid checkout attempt");
        return id;
    }

    static bool Recovers(HttpResponseMessage response) => response.StatusCode == HttpStatusCode.Redirect &&
        response.Headers.Location?.OriginalString.Contains("basketLost=True", StringComparison.OrdinalIgnoreCase) == true;

    await StartBasket();
    var savedAttempt = await ReviewBasket();
    using var placed = await Post(browser, menu, new() { ["id"] = savedAttempt }, takeaway + "/Place");
    var confirmation = placed.Headers.Location?.OriginalString ?? throw new InvalidOperationException("Missing order confirmation.");
    var saved = await db.Orders.AsNoTracking().SingleAsync(order => order.AttemptId == Guid.Parse(savedAttempt));
    await StartBasket();
    var openAttempt = await ReviewBasket();
    var attemptRow = await db.CheckoutAttempts.AsNoTracking().SingleAsync(a => a.Id == Guid.Parse(openAttempt));
    Check(await db.Branches.AnyAsync(b => b.Id == attemptRow.BranchId && b.BID == "bID5"), "Basket review retains Setapak");
    using var quantityUpdate = await Post(browser, menu, new() { ["productId"] = "SG01", ["quantity"] = "2" }, takeaway + "/Quantity");
    Check(quantityUpdate.StatusCode == HttpStatusCode.Redirect, "Basket quantity changed to two");
    openAttempt = await ReviewBasket();
    string ReadQuantity(string html) => Regex.Match(html, "name=\"productId\" value=\"SG01\"[^>]*>.*?name=\"quantity\"[^>]*value=\"([0-9]+)\"",
        RegexOptions.Singleline).Groups[1].Value;
    Check(ReadQuantity(await browser.GetStringAsync(menu)) == "2", "Refresh preserves SG01 quantity two");
    using var languageSwitch = await Post(browser, menu, new() { ["language"] = "zh-Hans" }, takeaway + "/SetLanguage");
    var switchedMenu = WebUtility.HtmlDecode(await browser.GetStringAsync(menu));
    Check(languageSwitch.StatusCode == HttpStatusCode.Redirect && switchedMenu.Contains("外带菜单") &&
        ReadQuantity(switchedMenu) == "2" && switchedMenu.Contains("RM 29.28") && await ReviewBasket() == openAttempt,
        "Language switch preserves branch, product ID, quantity and price");
    using var english = await Post(browser, menu, new() { ["language"] = "en" }, takeaway + "/SetLanguage");

    staffServer!.Kill(true);
    await staffServer.WaitForExitAsync();
    staffServer.Dispose();
    staffServer = StartServer(staffPublish, "DineFlow.Staff", staffPort);
    using var staffProbe = Client();
    await WaitForServer(staffProbe, staffServer);
    Check(await ReviewBasket() == openAttempt, "Staff restart retains Customer basket");
    Check((await browser.GetStringAsync(confirmation)).Contains("OD-" + saved.Id), "Saved order survives Staff restart");

    customerServer!.Kill(true);
    await customerServer.WaitForExitAsync();
    customerServer.Dispose();
    customerServer = StartServer(customerPublish, "DineFlow.Customer", customerPort);
    await WaitForServer(browser, customerServer);
    using var lostMenu = await browser.GetAsync(menu);
    Check(Recovers(lostMenu) && (await browser.GetStringAsync(lostMenu.Headers.Location!)).Contains("Your basket is no longer available"),
        "Customer restart clears unfinished basket and displays recovery");
    var before = await db.Orders.CountAsync();
    var linesBefore = await db.OrderLines.CountAsync();
    using var lostPlace = await Post(browser, takeaway, new() { ["id"] = openAttempt }, takeaway + "/Place");
    using var replay = await Post(browser, takeaway, new() { ["id"] = savedAttempt }, takeaway + "/Place");
    Check(Recovers(lostPlace) && replay.Headers.Location?.OriginalString == confirmation &&
        await db.Orders.CountAsync() == before && await db.OrderLines.CountAsync() == linesBefore,
        "Lost checkout and repeated checkout add zero orders or lines and replay reopens original order");
    using var switched = await Post(browser, confirmation, new() { ["language"] = "ms", ["returnUrl"] = confirmation }, takeaway + "/SetLanguage");
    var translated = await browser.GetStringAsync(confirmation);
    Check(switched.StatusCode == HttpStatusCode.Redirect && translated.Contains("Pesanan OD-" + saved.Id),
        "Saved order remains accessible in Malay after Customer restart and basket loss");
    await Post(browser, confirmation, new() { ["language"] = "en" }, takeaway + "/SetLanguage");

    await StartBasket();
    var jar = cookies.GetCookies(browser.BaseAddress!);
    var session = jar[basketCookie] ?? throw new InvalidOperationException("Basket cookie missing.");
    session.Expired = true;
    using var expired = await browser.GetAsync(menu);
    Check(Recovers(expired), "Expired browser session cookie returns to recovery");
    cookies.Add(browser.BaseAddress!, new Cookie(basketCookie, "invalid", "/") { Secure = true });
    using var invalid = await Post(browser, takeaway, new(), takeaway + "/ReviewOrder");
    using var direct = await Post(browser, takeaway, new() { ["productId"] = "SG01", ["quantity"] = "1" }, takeaway + "/Quantity");
    using var invalidPlace = await Post(browser, takeaway, new() { ["id"] = openAttempt }, takeaway + "/Place");
    Check(Recovers(invalid) && Recovers(direct) && Recovers(invalidPlace) &&
        await db.Orders.CountAsync() == before && await db.OrderLines.CountAsync() == linesBefore,
        "Invalid or expired session and direct checkout recover with zero new Order or OrderLine rows");
    Console.WriteLine($"Final row counts: Orders={before}, OrderLines={linesBefore}");
}

async Task CheckCatalog(HttpClient owner,HttpClient manager,HttpClient employee)
{
    const string catalog="/Staff/Catalog";
    const string menu="/Customer/Takeaway/Menu";
    const string tea="Catalog verification tea";
    using var setapak=Client(customerPort);
    using var subang=Client(customerPort);
    await Post(setapak,"/Customer/Takeaway",new(){["bID"]="bID5"},"/Customer/Takeaway/SelectBranch");
    await Post(subang,"/Customer/Takeaway",new(){["bID"]="bID2"},"/Customer/Takeaway/SelectBranch");
    var firstMenu=await setapak.GetStringAsync(menu);
    Check(firstMenu.Contains("Choose your menu language") && !firstMenu.Contains("Egg tart ·"),
        "First menu visit requires language confirmation before products render");
    async Task<HttpResponseMessage> Choose(HttpClient client,string code) => await Post(client,menu,
        new(){["language"]=code,["returnUrl"]="/Customer/Takeaway/Menu"},"/Customer/Takeaway/SetLanguage");
    Check((await Choose(setapak,"invalid")).StatusCode==HttpStatusCode.BadRequest &&
        (await setapak.GetStringAsync(menu)).Contains("Choose your menu language"),
        "Unsupported language cannot set a preference");
    var englishChoice=await Choose(setapak,"en");
    Check(englishChoice.StatusCode==HttpStatusCode.Redirect &&
        englishChoice.Headers.TryGetValues("Set-Cookie",out var languageCookies) &&
        languageCookies.Any(c=>c.Contains("__Host-DineFlowLanguage=en") && c.Contains("secure",StringComparison.OrdinalIgnoreCase) &&
            c.Contains("httponly",StringComparison.OrdinalIgnoreCase) && c.Contains("samesite=lax",StringComparison.OrdinalIgnoreCase) &&
            !c.Contains("expires=",StringComparison.OrdinalIgnoreCase) && !c.Contains("max-age=",StringComparison.OrdinalIgnoreCase)) &&
        (await Choose(subang,"en")).StatusCode==HttpStatusCode.Redirect &&
        (await setapak.GetStringAsync(menu)).Contains("Egg tart"),
        "Server-rendered language form sets a protected preference without JavaScript");
    Check((await Choose(setapak,"ms")).StatusCode==HttpStatusCode.Redirect &&
        (await setapak.GetStringAsync(menu)).Contains("Tart telur") &&
        (await setapak.GetStringAsync(menu)).Contains("1 kotak berisi 6 tart telur"),
        "Malay menu uses translated name, description and portion");
    var chineseChoice=await Choose(setapak,"zh-Hans");
    var chineseMenu=await setapak.GetStringAsync(menu);
    chineseMenu=WebUtility.HtmlDecode(chineseMenu);
    Check(chineseChoice.StatusCode==HttpStatusCode.Redirect &&
        chineseMenu.Contains("蛋挞") && chineseMenu.Contains("1盒6个蛋挞"),
        "Chinese menu uses translated name, description and portion");
    await Choose(setapak,"en");
    var before=await db.Products.CountAsync();
    var form=new Dictionary<string,string>{["CategoryCode"]="beverages",["NameEn"]=tea,["NameMs"]="Teh",["NameZhHans"]="茶",
        ["DescriptionEn"]="Tea",["DescriptionMs"]="Teh",["DescriptionZhHans"]="茶",["Portion"]="One cup",["UnitsPerPack"]="1",["PriceMyr"]="5.00"};
    async Task<int> Count() => await db.Products.CountAsync(p=>p.NameEn==tea);
    await Post(owner,catalog+"/Create",form);
    var p=await db.Products.AsNoTracking().SingleAsync(x=>x.NameEn==tea);
    var id=p.Id;
    await owner.GetStringAsync(catalog);
    Check(await Count()==1 && await db.Products.CountAsync()==before+1,"Create and refresh save exactly one product");
    var edit=catalog+"/Edit?id="+id;
    var delete=catalog+"/Delete?id="+id;
    Check((await owner.GetAsync(catalog+"/NoSuchAction")).StatusCode==HttpStatusCode.NotFound,"Missing action is distinct from access denial");
    var emptyName=await Post(owner,edit,new(form){["NameEn"]="   "});
    Check((await emptyName.Content.ReadAsStringAsync()).Contains("field-validation-error") && await Count()==1,"Blank name rejected");
    form["PriceMyr"]="-1";
    var invalid=await Post(owner,edit,form);
    Check((await invalid.Content.ReadAsStringAsync()).Contains("field-validation-error") && await db.Products.Where(x=>x.Id==id).Select(x=>x.PriceMyr).SingleAsync()==5m,"Invalid edit redisplays and preserves price");
    form["PriceMyr"]="5.50";
    await Post(owner,edit,form);
    foreach(var c in new[]{setapak,subang})
    {
        var html=await c.GetStringAsync(menu);
        Check(html.Contains(tea) && html.Contains("5.50"),"Customer sees saved product and price");
    }
    foreach(var c in new[]{manager,employee})
    {
        foreach(var page in new[]{catalog,catalog+"/Create",edit,delete})
            Check((await c.GetAsync(page)).Headers.Location?.ToString().Contains("Denied")==true,"Catalog GET denied");
        foreach(var action in new[]{"Create","Edit","Delete","SetVisibility"})
        {
            var denied=await Post(c,"/Staff/Fulfillment",new(form){["id"]=id},catalog+"/"+action);
            Check(denied.Headers.Location?.ToString().Contains("Denied")==true,"Catalog POST denied with valid role token");
        }
    }
    var noToken=await owner.PostAsync(catalog+"/Delete",new FormUrlEncodedContent(new Dictionary<string,string>{{"id",id}}));
    Check(noToken.StatusCode==HttpStatusCode.BadRequest && await Count()==1,"Owner missing token rejected without deletion");
    var branchId=(await db.Branches.SingleAsync(b=>b.BID=="bID5")).Id.ToString();
    async Task Visibility(bool visible) => await Post(owner,catalog,new(){["id"]=id,["branchId"]=branchId,["visible"]=visible.ToString()},catalog+"/SetVisibility");
    await Post(setapak,menu,new(){["productId"]=id,["quantity"]="1"},"/Customer/Takeaway/Quantity");
    await Choose(setapak,"ms");
    Check((await setapak.GetStringAsync(menu)).Contains("Teh") &&
        (await setapak.GetStringAsync(menu)).Contains("value=\"1\"") &&
        (await setapak.GetStringAsync(menu)).Contains("5.50"),
        "Changing language preserves basket quantity, product and price");
    await Choose(setapak,"zh-Hans");
    Check(WebUtility.HtmlDecode(await setapak.GetStringAsync(menu)).Contains("茶") &&
        (await setapak.GetStringAsync(menu)).Contains("value=\"1\""),
        "Manual Chinese selection takes precedence over prior Malay choice");
    await Choose(setapak,"en");
    async Task<string> Review() {
        var r=await Post(setapak,menu,new(),"/Customer/Takeaway/ReviewOrder");
        return Regex.Match(await r.Content.ReadAsStringAsync(),"name=\"id\" type=\"hidden\" value=\"([^\"]+)").Groups[1].Value;
    }
    async Task<HttpResponseMessage> Place(string attempt) => await Post(setapak,menu,new(){["id"]=attempt},"/Customer/Takeaway/Place");
    var first=await Review();
    Check(Guid.TryParse(first,out _),"Customer reviewed basket");
    await Visibility(false); await Visibility(false);
    Check(!(await setapak.GetStringAsync(menu)).Contains(tea) && (await subang.GetStringAsync(menu)).Contains(tea),"Hide is branch scoped");
    await Choose(setapak,"ms");
    Check(!(await setapak.GetStringAsync(menu)).Contains("<h2>Teh</h2>") && (await subang.GetStringAsync(menu)).Contains(tea),"Hidden product stays hidden in Malay");
    await Choose(setapak,"zh-Hans");
    Check(!WebUtility.HtmlDecode(await setapak.GetStringAsync(menu)).Contains("<h2>茶</h2>") && (await subang.GetStringAsync(menu)).Contains(tea),"Hidden product stays hidden in Chinese");
    await Choose(setapak,"en");
    Check((await Place(first)).StatusCode==HttpStatusCode.Conflict,"Hidden product cannot be ordered from stale review");
    await Visibility(true); await Visibility(true);
    Check((await setapak.GetStringAsync(menu)).Contains(tea),"Show restores Setapak menu");
    form["PriceMyr"]="6.75";
    await Post(owner,edit,form);
    Check((await Place(first)).StatusCode==HttpStatusCode.Conflict,"Price edit requires fresh review");
    var second=await Review();
    Check(second!=first && (await Place(second)).StatusCode==HttpStatusCode.Redirect,"New review places order");
    var saved=await db.Orders.AsNoTracking().SingleAsync(o=>o.AttemptId==Guid.Parse(second));
    var operations="/Staff/Operations";
    var selected=operations+"?branchId="+branchId;
    var oid = "OD-" + saved.Id;
    var orderConfirmation = "/Customer/Takeaway/Confirmation?id=" + second;
    var paymentPage = "/Customer/Payments?attemptId=" + second;
    Check(saved.Status == OrderStatus.AwaitingPayment &&
        !(await employee.GetStringAsync(operations)).Contains(oid) &&
        !(await manager.GetStringAsync(operations)).Contains(oid) &&
        !(await owner.GetStringAsync(selected)).Contains(oid), "Unpaid order excluded from all queues");
    using var stranger = Client(customerPort);
    Check((await stranger.GetAsync(orderConfirmation)).StatusCode == HttpStatusCode.Unauthorized, "Missing guest denied");

    var requestToken = WebUtility.HtmlDecode(Regex.Match(await setapak.GetStringAsync(paymentPage),
        "name=\"requestToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
    using var pending = await Post(setapak, paymentPage,
        new() { ["attemptId"] = second, ["method"] = "Cash", ["requestToken"] = requestToken }, "/Customer/Payments/Start");
    Check(pending.StatusCode == HttpStatusCode.Redirect, "Cash attempt starts before fulfillment");
    var cash = await db.Payments.AsNoTracking().SingleAsync(p => p.OrderId == saved.Id);
    Task<HttpResponseMessage> Move(HttpClient actor, string action, string branch) =>
        Post(actor, actor == owner ? selected : operations,
            new() { ["id"] = saved.Id.ToString(), ["branchId"] = branch }, operations + "/" + action);
    Task<string> Status() => db.Orders.Where(o => o.Id == saved.Id).Select(o => o.Status).SingleAsync();
    Check((await Move(employee, "Accept", branchId)).StatusCode == HttpStatusCode.Conflict &&
        (await Move(manager, "MarkReady", branchId)).StatusCode == HttpStatusCode.Conflict &&
        await Status() == OrderStatus.AwaitingPayment, "Unpaid acceptance and preparation rejected");
    var releaseRace = await Task.WhenAll(
        Post(employee, "/Staff/Payments", new()
            { ["orderId"] = saved.Id.ToString(), ["paymentId"] = cash.Id.ToString() }, "/Staff/Payments/ConfirmCash"),
        Move(owner, "HandOff", branchId));
    Check(releaseRace[0].StatusCode == HttpStatusCode.Redirect && releaseRace[1].StatusCode == HttpStatusCode.Conflict &&
        await Status() == OrderStatus.Received, "Cash confirmation racing premature handoff releases without handing off");
    Check((await employee.GetStringAsync(operations)).Contains(oid) &&
        (await manager.GetStringAsync(operations)).Contains(oid) &&
        (await owner.GetStringAsync(selected)).Contains(oid), "Paid Received enters authorized queues");

    var wrongId = (await db.Branches.SingleAsync(b => b.BID == "bID2")).Id.ToString();
    Check((await Move(manager, "Accept", wrongId)).StatusCode == HttpStatusCode.NotFound &&
        (await Move(employee, "Accept", wrongId)).StatusCode == HttpStatusCode.NotFound &&
        await Status() == OrderStatus.Received, "Cross-branch transitions denied without writes");
    using var viewer = Client();
    var restricted = Account("fulfillment-viewer@example.invalid");
    db.StaffBranches.Add(new StaffBranch { StaffAccount = restricted, BranchId = int.Parse(branchId), Role = "Viewer" });
    await db.SaveChangesAsync();
    await Login(viewer, restricted.Email, int.Parse(branchId));
    var deniedRole = await Post(viewer, "/Staff/Access",
        new() { ["id"] = saved.Id.ToString(), ["branchId"] = branchId }, operations + "/Accept");
    Check(deniedRole.StatusCode == HttpStatusCode.Redirect && deniedRole.Headers.Location?.ToString().Contains("/Denied") == true &&
        await Status() == OrderStatus.Received, "Unauthorized role denied without writes");
    var noTokenPost = await employee.PostAsync(operations + "/Accept",
        new FormUrlEncodedContent(new Dictionary<string,string> { ["id"] = saved.Id.ToString(), ["branchId"] = branchId }));
    Check(noTokenPost.StatusCode == HttpStatusCode.BadRequest && await Status() == OrderStatus.Received,
        "Missing antiforgery leaves Received");

    async Task Race(string action, HttpClient first, HttpClient secondActor, string target)
    {
        var outcomes = await Task.WhenAll(Move(first, action, branchId), Move(secondActor, action, branchId));
        Check(outcomes.All(response => response.StatusCode == HttpStatusCode.Redirect) && await Status() == target,
            $"Concurrent {action}: success and idempotent retry reach {target}");
    }
    await Race("Accept", manager, employee, OrderStatus.Accepted);
    await Post(setapak, orderConfirmation, new() { ["language"] = "ms", ["returnUrl"] = orderConfirmation }, "/Customer/Takeaway/SetLanguage");
    Check(WebUtility.HtmlDecode(await setapak.GetStringAsync(orderConfirmation)).Contains("Pesanan anda telah diterima oleh cawangan."),
        "Malay confirmation renders Accepted");
    await Race("MarkReady", manager, employee, OrderStatus.Ready);
    await Post(setapak, orderConfirmation, new() { ["language"] = "zh-Hans", ["returnUrl"] = orderConfirmation }, "/Customer/Takeaway/SetLanguage");
    Check(WebUtility.HtmlDecode(await setapak.GetStringAsync(orderConfirmation)).Contains("可取餐"),
        "Simplified Chinese confirmation renders Ready");
    Check((await Move(manager, "Accept", branchId)).StatusCode == HttpStatusCode.Conflict, "Stale acceptance rejected");
    await Race("HandOff", owner, manager, OrderStatus.HandedOff);
    await Post(setapak, orderConfirmation, new() { ["language"] = "en", ["returnUrl"] = orderConfirmation }, "/Customer/Takeaway/SetLanguage");
    Check((await setapak.GetStringAsync(orderConfirmation)).Contains("Order collected.") &&
        await db.Payments.CountAsync(p => p.OrderId == saved.Id && p.Status == PaymentStatus.Confirmed) == 1,
        "English handoff confirmation retains one confirmed payment");
    await Post(owner,delete,new(){["id"]=id},catalog+"/Delete");
    var line=await db.OrderLines.AsNoTracking().SingleAsync(x=>x.ProductId==id);
    Check(await Count()==1 && line.Name==tea && line.UnitPrice==6.75m && line.Quantity==1 && line.Portion=="One cup","Sold product and snapshots protected");
    var newBranch = new Branch { BID="testnew",Name="Verification branch",IsActive=false };
    db.Branches.Add(newBranch);
    await db.SaveChangesAsync();
    newBranch.IsActive=true;
    await db.SaveChangesAsync();
    using var newGuest=Client(customerPort);
    await Post(newGuest,"/Customer/Takeaway",new(){["bID"]=newBranch.BID},"/Customer/Takeaway/SelectBranch");
    await Choose(newGuest,"en");
    Check((await newGuest.GetStringAsync(menu)).Contains(tea),"Newly activated branch shows shared product by default");

    form["NameEn"]="Concurrent sale fixture";
    await Post(owner,catalog+"/Create",form);
    var raceProduct=await db.Products.AsNoTracking().SingleAsync(x=>x.NameEn=="Concurrent sale fixture");
    var raceLine=new OrderLine { OrderId=line.OrderId, ProductId=raceProduct.Id, Name=raceProduct.NameEn, Portion=raceProduct.Portion, UnitPrice=raceProduct.PriceMyr,Quantity=1 };
    // Hold the sale open as the Owner submits deletion, then release it.
    await using var saleDb=new PortalDb(options);
    await using var saleTx=await saleDb.Database.BeginTransactionAsync();
    saleDb.OrderLines.Add(raceLine);
    await saleDb.SaveChangesAsync();
    var deleteDuringSale=Post(owner,catalog+"/Delete?id="+raceProduct.Id,new(){["id"]=raceProduct.Id},catalog+"/Delete");
    await saleTx.CommitAsync();
    await deleteDuringSale;
    Check(await db.Products.AnyAsync(x=>x.Id==raceProduct.Id) && await db.OrderLines.AnyAsync(x=>x.ProductId==raceProduct.Id),"Sale racing deletion retains product and order line");
    form["NameEn"]="Unsold test tea";
    await Post(owner,catalog+"/Create",form);
    var unused=await db.Products.AsNoTracking().SingleAsync(x=>x.NameEn=="Unsold test tea");
    var confirmation=catalog+"/Delete?id="+unused.Id;
    await owner.GetStringAsync(confirmation); await owner.GetStringAsync(confirmation); await owner.GetStringAsync(catalog);
    Check(await db.Products.AnyAsync(x=>x.Id==unused.Id),"Delete confirmation refresh and cancel are read-only");
    await Post(owner,confirmation,new(){["id"]=unused.Id},catalog+"/Delete");
    Check(!await db.Products.AnyAsync(x=>x.Id==unused.Id) && !(await subang.GetStringAsync(menu)).Contains(unused.NameEn),"Unused product removed from storage and customer menu");
}


async Task CheckLegacyMigration()
{
    var migrator=db.GetService<IMigrator>();
    await migrator.MigrateAsync("20261119000100_TakeawayCheckout");
    await db.Database.ExecuteSqlRawAsync("""
        DECLARE @attempt uniqueidentifier=NEWID();
        INSERT checkoutattempt_dup VALUES (@attempt,(SELECT Id FROM Branches WHERE bID='bID5'),'guest',NEWID(),'hash','recovery','old',SYSDATETIMEOFFSET(),SYSDATETIMEOFFSET(),1);
        INSERT Orders VALUES (@attempt,SYSDATETIMEOFFSET(),'Takeaway','MYR',2);
        DECLARE @sale bigint=SCOPE_IDENTITY();
        INSERT OrderLines VALUES (@sale,'SG01','Original tart','Legacy pack',1,1),(@sale,'CHECK-UNKNOWN','Synthetic unknown','Test portion',1,1);
        """);
    try {
        await migrator.MigrateAsync();
        throw new InvalidOperationException("Expected unmapped legacy ID to stop migration");
    }
    catch (Microsoft.Data.SqlClient.SqlException e) when(e.Number==51001 && e.Message.Contains("CHECK-UNKNOWN")) {
        Check(true,"Unknown synthetic ID reported before order-line FK");
    }
    Check(await db.OrderLines.CountAsync()==2,"Rejected upgrade preserves original lines");
    // Remove only the deliberate failure fixture from this disposable database.
    await db.OrderLines.Where(l=>l.ProductId=="CHECK-UNKNOWN").ExecuteDeleteAsync();
    await migrator.MigrateAsync("20261123000100_OrderAcknowledgement");
    // Explicitly opt the disposable demo catalog into draft copy. Leave two
    // records with reviewed fields to exercise preservation during upgrade.
    await db.Database.ExecuteSqlRawAsync("""
        UPDATE Products SET NameMs=N'', NameZhHans=N'', DescriptionMs=N'', DescriptionZhHans=N'';
        UPDATE Products SET NameMs=NameEn, DescriptionMs=DescriptionEn WHERE Id=N'D01';
        UPDATE Products SET NameZhHans=N'已审名称' WHERE Id=N'D02';
        """);
    await migrator.MigrateAsync(paymentsMigration);
    var legacy=await db.OrderLines.AsNoTracking().SingleAsync();
    Check(legacy.ProductId=="SG01" && legacy.Name=="Original tart" && legacy.Portion=="Legacy pack" && legacy.UnitPrice==1 && legacy.Quantity==1,
        "Mapped historical ID and sale snapshots survived upgrade");
    Check(await db.Products.CountAsync()==58 && await db.Products.AnyAsync(p=>p.Id=="SG01" && p.UnitsPerPack==6) &&
        await db.Products.AnyAsync(p=>p.Id=="SG02" && p.UnitsPerPack==2),"58 legacy products retained including both tart packs");
    Check(await db.Products.CountAsync(p=>p.DescriptionMs!="" && p.DescriptionZhHans!="")==58 &&
        await db.Products.CountAsync(p=>p.Id=="SG01" && p.NameMs=="Tart telur" && p.NameZhHans=="蛋挞" && p.PriceMyr==29.28m)==1 &&
        await db.Products.CountAsync(p=>p.Id=="SG02" && p.NameMs=="Tart telur (2 biji)" && p.NameZhHans=="双份蛋挞" && p.PriceMyr==9.81m)==1,
        "All 58 imported products have draft translations without changing tart identities or prices");
    var unchanged = await db.Products.AsNoTracking().SingleAsync(p=>p.Id=="D01");
    var retainedName = await db.Products.AsNoTracking().SingleAsync(p=>p.Id=="D02");
    Check(unchanged.NameMs==unchanged.NameEn && unchanged.DescriptionMs==unchanged.DescriptionEn,
        "Migration preserves reviewed Malay copy identical to English");
    Check(retainedName.NameZhHans=="已审名称" && retainedName.DescriptionZhHans.StartsWith("已审名称 · "),
        "Draft description uses the retained Owner name");
    await db.Database.ExecuteSqlRawAsync("UPDATE Products SET DescriptionZhHans=N'已审描述' WHERE Id=N'D02';");
    await migrator.MigrateAsync("20261123000100_OrderAcknowledgement");
    await migrator.MigrateAsync();
    Check(await db.Orders.AsNoTracking().Where(o=>o.Id==legacy.OrderId).Select(o=>o.Status).SingleAsync()==OrderStatus.AwaitingPayment,
        "Existing unpaid takeaway order moves to AwaitingPayment without changing its identity");
    Check(await db.Products.AnyAsync(p=>p.Id=="D02" && p.DescriptionZhHans=="已审描述"),
        "Rolling translation migration back and forward preserves later Owner edits");
}


async Task CheckSchedule(HttpClient owner,HttpClient manager,HttpClient staff,int branch,int other,int managerId,int staffId)
{
    const string schedule="/Staff/Schedule";
    const string from="/Staff/Fulfillment";
    const string week="2030-01-07";
    Dictionary<string,string> Form(int employee,string start,string end,int? at=null)=>new(){
        ["BranchId"]=(at??branch).ToString(),["EmployeeId"]=employee.ToString(),["Start"]=start,["End"]=end};
    Task<HttpResponseMessage> Create(HttpClient actor,Dictionary<string,string> fields)=>Post(actor,from,fields,schedule+"/Create");
    var overnight=Form(staffId,week+"T20:00","2030-01-08T08:00");
    var concurrent=await Task.WhenAll(Create(manager,new(overnight)),Create(manager,new(overnight)));
    Check(concurrent.Count(r=>r.StatusCode==HttpStatusCode.Redirect)==1 &&
        await db.Shifts.CountAsync()==1 && (await concurrent.Single(r=>r.StatusCode!=HttpStatusCode.Redirect).Content.ReadAsStringAsync()).Contains("overlapping shift"),
        "Concurrent overlapping requests save exactly one shift");
    var shift=await db.Shifts.AsNoTracking().SingleAsync();
    var personal=await staff.GetStringAsync(schedule+"?week="+week);
    Check(personal.Contains("Mon 07 Jan 2030 20:00") && personal.Contains("Tue 08 Jan 2030 08:00"),"Personal overnight shift displays both local dates");
    var adjacent=await Create(manager,Form(staffId,"2030-01-08T08:00","2030-01-08T09:00"));
    Check(adjacent.StatusCode==HttpStatusCode.Redirect,"Adjacent shifts allowed");
    Check((await Create(manager,Form(managerId,week+"T20:00",week+"T19:00"))).StatusCode==HttpStatusCode.OK && await db.Shifts.CountAsync()==2,"Invalid end cannot save");
    Check((await Create(manager,Form(managerId,week+"T20:00","2030-01-08T04:00"))).StatusCode==HttpStatusCode.Redirect,"Manager schedules self");
    Check(!(await staff.GetStringAsync(schedule+"?week="+week)).Contains("MANAGER0@EXAMPLE.TEST"),"Employee cannot see manager shift");
    bool Denied(HttpResponseMessage r)=>r.StatusCode==HttpStatusCode.Redirect && r.Headers.Location!.ToString().Contains("Denied");
    Check(Denied(await manager.GetAsync(schedule+"?branchId="+other)) &&
        Denied(await Create(manager,Form(staffId,week+"T20:00","2030-01-08T04:00",other))),"Manager denied another branch on GET and POST");
    Check(Denied(await staff.GetAsync(schedule+"?employeeId="+managerId)) && Denied(await staff.GetAsync(schedule+"?branchId="+other))
        && Denied(await Post(staff,from,new(overnight),schedule+"/Edit?id="+shift.Id)),"Staff cannot request another employee, branch or write action");
    Check(Denied(await Create(owner,Form(staffId,week+"T20:00","2030-01-08T04:00",other))),"Owner cannot schedule an unassigned employee");
    db.StaffBranches.Add(new StaffBranch{BranchId=other,StaffAccountId=staffId,Role="Staff"});await db.SaveChangesAsync();
    var conflict=await Create(owner,Form(staffId,week+"T21:00","2030-01-08T01:00",other));
    Check((await conflict.Content.ReadAsStringAsync()).Contains("overlapping shift"),"Owner override respects cross-branch overlap");
    var edit=schedule+"/Edit?id="+shift.Id;
    var overlapEdit=await Post(owner,from,Form(staffId,week+"T22:00","2030-01-08T08:30"),edit);
    Check((await overlapEdit.Content.ReadAsStringAsync()).Contains("overlapping shift"),"Edit cannot overlap adjacent shift");
    Check((await Post(owner,from,Form(staffId,week+"T22:00","2030-01-08T05:30"),edit)).StatusCode==HttpStatusCode.Redirect &&
        (await staff.GetStringAsync(schedule+"?week="+week)).Contains("Tue 08 Jan 2030 05:30"),"Owner edits existing shift");
    Check(Denied(await Post(manager,from,new(){["id"]=shift.Id.ToString(),["branchId"]=other.ToString()},schedule+"/Cancel")),"Cancel rejects forged branch");
    Check((await Post(manager,from,new(){["id"]=shift.Id.ToString(),["branchId"]=branch.ToString()},schedule+"/Cancel")).StatusCode==HttpStatusCode.Redirect &&
        (await Create(owner,Form(staffId,week+"T22:00","2030-01-08T05:30",other))).StatusCode==HttpStatusCode.Redirect,"Cancellation frees interval for another branch");
}

async Task CheckAttendance(HttpClient employee,HttpClient manager,int branchId,int employeeId,int managerId)
{
    var start=new DateTimeOffset(2032,11,22,20,0,0,TimeSpan.FromHours(8));
    Shift NewShift(DateTimeOffset at,int who,bool cancelled=false)=>new(){Start=at,End=at.AddHours(12),EmployeeId=who,BranchId=branchId,Cancelled=cancelled};
    var night=NewShift(start,employeeId);
    var missed=NewShift(start.AddDays(1),employeeId);
    var cancelled=NewShift(start.AddDays(2),employeeId,true);
    var live=NewShift(DateTimeOffset.UtcNow.AddHours(-1),employeeId);
    var other=NewShift(live.Start,managerId);
    db.AddRange(night,missed,cancelled,live,other);await db.SaveChangesAsync();
    async Task<Microsoft.AspNetCore.Mvc.IActionResult> At(Shift shift,DateTimeOffset instant,bool arriving)
    {
        await using var context=new PortalDb(options);
        var controller=new DineFlow.Areas.Staff.Controllers.ScheduleController(context,new AttendanceClock(instant));
        controller.ControllerContext.HttpContext=new Microsoft.AspNetCore.Http.DefaultHttpContext{
            User=PortalSecurity.Principal(await db.StaffAccounts.FindAsync(employeeId) ?? throw new Exception(),"Staff",branchId)};
        return arriving ? await controller.CheckIn(shift.Id) : await controller.CheckOut(shift.Id);
    }
    bool Conflict(Microsoft.AspNetCore.Mvc.IActionResult result)=>result is Microsoft.AspNetCore.Mvc.ConflictObjectResult;
    bool Saved(Microsoft.AspNetCore.Mvc.IActionResult result)=>result is Microsoft.AspNetCore.Mvc.RedirectToActionResult;
    Check(Conflict(await At(night,start.AddTicks(-1),true)) && Conflict(await At(night,start,false)) &&
        Conflict(await At(missed,missed.End,true)) && Conflict(await At(cancelled,cancelled.Start,true)) &&
        !await db.Attendances.AnyAsync(),"Early, exact-end, cancelled and checkout-before-arrival leave zero rows");
    Check(Saved(await At(night,start,true)) && Saved(await At(night,start.AddHours(6),true)),"Exact start accepted and overnight duplicate redirected");
    var late=night.End.AddHours(1);
    Check(Saved(await At(night,late,false)) && Saved(await At(night,late.AddMinutes(3),false)),"Late checkout and retry accepted");
    var record=await db.Attendances.AsNoTracking().SingleAsync();
    Check(record.ShiftId==night.Id && record.CheckedIn==start && record.CheckedOut==late,"Controlled clock: one row retains both first timestamps");

    const string path="/Staff/Schedule";
    Task<HttpResponseMessage> Action(string name,int id)=>Post(employee,"/Staff/Fulfillment",new(){["id"]=id.ToString()},path+"/"+name);
    Check((await Action("CheckIn",other.Id)).StatusCode==HttpStatusCode.NotFound &&
          (await Action("CheckOut",other.Id)).StatusCode==HttpStatusCode.NotFound,"Another employee attendance cannot be accessed by shift ID");
    var invalid=await employee.PostAsync(path+"/CheckIn",new FormUrlEncodedContent(new Dictionary<string,string>{{"id",live.Id.ToString()},{"__RequestVerificationToken","invalid"}}));
    Check(invalid.StatusCode==HttpStatusCode.BadRequest && await db.Attendances.CountAsync()==1,"Invalid antiforgery token leaves attendance unchanged");
    var arrivals=await Task.WhenAll(Action("CheckIn",live.Id),Action("CheckIn",live.Id));
    var first=await db.Attendances.AsNoTracking().SingleAsync(a=>a.ShiftId==live.Id);
    Check(arrivals.All(r=>r.StatusCode==HttpStatusCode.Redirect) && first.CheckedOut==null,"Concurrent HTTP check-ins create one open attendance");
    var liveWeek=live.Start.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd");
    var openPage=await employee.GetStringAsync(path+"?week="+liveWeek);
    Check(openPage.Contains(">Check out</button>") && openPage.Contains("Actual check-in"),"My Shifts shows actual attendance and checkout action");
    var departures=await Task.WhenAll(Action("CheckOut",live.Id),Action("CheckOut",live.Id));
    var closed=await db.Attendances.AsNoTracking().SingleAsync(a=>a.ShiftId==live.Id);
    await Action("CheckOut",live.Id);
    var retry=await db.Attendances.AsNoTracking().SingleAsync(a=>a.ShiftId==live.Id);
    Check(departures.All(r=>r.StatusCode==HttpStatusCode.Redirect) && await db.Attendances.CountAsync()==2 &&
        first.CheckedIn==retry.CheckedIn && closed.CheckedOut!=null && closed.CheckedOut==retry.CheckedOut,"Concurrent HTTP checkouts and retry retain first timestamps");
    Check((await employee.GetStringAsync(path+"?week="+liveWeek)).Contains("Attendance complete"),"My Shifts refresh displays completed attendance");
    async Task<string> Snapshot() => System.Text.Json.JsonSerializer.Serialize(await db.Shifts.AsNoTracking().Where(s => s.Id == live.Id)
        .Select(s => new { s.Id, s.EmployeeId, s.BranchId, s.Start, s.End, s.Cancelled,
            s.Attendance!.CheckedIn, s.Attendance.CheckedOut }).SingleAsync());

    async Task<bool> Rejected(string action, HttpResponseMessage response, string before)
    {
        var after = await Snapshot();
        var body = await response.Content.ReadAsStringAsync();
        const string guard = "This shift is locked because attendance has been recorded.";
        var reason = body == guard ? guard : "No attendance guard message";
        var redirect = response.Headers.Location?.OriginalString.Split('?')[0] ?? "(none)";
        Console.WriteLine($"{action}: HTTP {(int)response.StatusCode}, redirect {redirect}, {reason}. Before {before}; after {after}");
        return response.StatusCode == HttpStatusCode.Conflict && reason == guard && before == after;
    }

    var beforeEdit = await Snapshot();
    var editPage = $"{path}/Edit?id={live.Id}";
    using var edit = await Post(manager, editPage, new()
    {
        ["BranchId"] = branchId.ToString(), ["EmployeeId"] = managerId.ToString(),
        ["Start"] = "2033-01-01T08:00", ["End"] = "2033-01-01T16:00"
    });
    var editRejected = await Rejected("Edit", edit, beforeEdit);
    Task<HttpResponseMessage> Cancel(int id) => Post(manager, editPage,
        new() { ["branchId"] = branchId.ToString(), ["id"] = id.ToString() }, path + "/Cancel");
    var beforeCancel = await Snapshot();
    using var cancel = await Cancel(live.Id);
    var cancelRejected = await Rejected("Cancel", cancel, beforeCancel);
    Check(editRejected, "Attended shift rejects Manager reassignment and time edits without changing saved state");
    Check(cancelRejected, "Attended shift rejects Manager cancellation without changing saved state");
    // Reuse the missed shift, with its clock set to exact start, to race a real Manager cancellation.
    var arriving=At(missed,missed.Start,true);
    var cancelling=Cancel(missed.Id);
    await Task.WhenAll(arriving,cancelling);
    var final=await db.Shifts.AsNoTracking().Include(s=>s.Attendance).SingleAsync(s=>s.Id==missed.Id);
    Check((Saved(await arriving) && (await cancelling).StatusCode==HttpStatusCode.Conflict && !final.Cancelled && final.Attendance?.CheckedIn==missed.Start) ||
          (Conflict(await arriving) && (await cancelling).StatusCode==HttpStatusCode.Redirect && final.Cancelled && final.Attendance==null),
          "Check-in racing cancellation has exactly one consistent winner");
}
sealed class AttendanceClock(DateTimeOffset instant):TimeProvider
{
    public override DateTimeOffset GetUtcNow()=>instant.ToUniversalTime();
}
