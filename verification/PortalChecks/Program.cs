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
    await CheckLegacyMigration();
    Check(await BootstrapOwner() == 0, "Staff CLI bootstraps first Owner");
    Check(await BootstrapOwner() != 0, "Staff CLI rejects a second bootstrap");
    Check(await db.Ownerships.CountAsync() == 1, "Exactly one Owner exists");
    Check((await db.Database.GetPendingMigrationsAsync()).Count() == 0, "Shared migration history is current");
    var owner = await db.StaffAccounts.SingleAsync();
    var manager = Account("manager@example.invalid");
    var staff = Account("staff@example.invalid");
    var branch = await db.Branches.SingleAsync(b => b.BID == "bID1");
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
async Task CheckCatalog(HttpClient owner,HttpClient manager,HttpClient employee)
{
    const string catalog="/Staff/Catalog";
    const string menu="/Customer/Takeaway/Menu";
    const string tea="Catalog verification tea";
    using var setapak=Client(customerPort);
    using var subang=Client(customerPort);
    await Post(setapak,"/Customer/Takeaway",new(){["bID"]="bID5"},"/Customer/Takeaway/SelectBranch");
    await Post(subang,"/Customer/Takeaway",new(){["bID"]="bID2"},"/Customer/Takeaway/SelectBranch");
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
    async Task<string> Review() {
        var r=await Post(setapak,menu,new(),"/Customer/Takeaway/ReviewOrder");
        return Regex.Match(await r.Content.ReadAsStringAsync(),"name=\"id\" type=\"hidden\" value=\"([^\"]+)").Groups[1].Value;
    }
    async Task<HttpResponseMessage> Place(string attempt) => await Post(setapak,menu,new(){["id"]=attempt},"/Customer/Takeaway/Place");
    var first=await Review();
    Check(Guid.TryParse(first,out _),"Customer reviewed basket");
    await Visibility(false); await Visibility(false);
    Check(!(await setapak.GetStringAsync(menu)).Contains(tea) && (await subang.GetStringAsync(menu)).Contains(tea),"Hide is branch scoped");
    Check((await Place(first)).StatusCode==HttpStatusCode.Conflict,"Hidden product cannot be ordered from stale review");
    await Visibility(true); await Visibility(true);
    Check((await setapak.GetStringAsync(menu)).Contains(tea),"Show restores Setapak menu");
    form["PriceMyr"]="6.75";
    await Post(owner,edit,form);
    Check((await Place(first)).StatusCode==HttpStatusCode.Conflict,"Price edit requires fresh review");
    var second=await Review();
    Check(second!=first && (await Place(second)).StatusCode==HttpStatusCode.Redirect,"New review places order");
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
    await migrator.MigrateAsync();
    var legacy=await db.OrderLines.AsNoTracking().SingleAsync();
    Check(legacy.ProductId=="SG01" && legacy.Name=="Original tart" && legacy.Portion=="Legacy pack" && legacy.UnitPrice==1 && legacy.Quantity==1,
        "Mapped historical ID and sale snapshots survived upgrade");
    Check(await db.Products.CountAsync()==58 && await db.Products.AnyAsync(p=>p.Id=="SG01" && p.UnitsPerPack==6) &&
        await db.Products.AnyAsync(p=>p.Id=="SG02" && p.UnitsPerPack==2),"58 legacy products retained including both tart packs");
}
