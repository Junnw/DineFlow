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
    var candidateA=Account("manager-a@example.invalid");
    var candidateB=Account("manager-b@example.invalid");
    db.AddRange(candidateA,candidateB);
    await db.SaveChangesAsync();
    Task<HttpResponseMessage> Assign(int branchId,int expected,int incoming) => Post(ownerClient,"/Staff/Team",
        new(){["branchId"]=branchId.ToString(),["expectedId"]=expected.ToString(),["incomingId"]=incoming.ToString()},"/Staff/Team/AssignManager");
    var race=await Task.WhenAll(Assign(otherBranch.Id,0,candidateA.Id),Assign(otherBranch.Id,0,candidateB.Id));
    Check(race.Count(r=>r.StatusCode==HttpStatusCode.Redirect)==1 && race.Count(r=>r.StatusCode==HttpStatusCode.Conflict)==1,"Exactly one competing Owner appointment succeeds");
    async Task<int> ManagerAt(int id) => await db.StaffBranches.AsNoTracking().Where(m=>m.BranchId==id && m.IsActive && m.Role=="Manager").Select(m=>m.StaffAccountId).SingleOrDefaultAsync();
    var winner=await ManagerAt(otherBranch.Id);
    var loser=winner==candidateA.Id?candidateB.Id:candidateA.Id;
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
    await Assign(third,winner,0);
    var accepted=await Post(inviteClient,"/Staff/Access/Accept",acceptManager);
    Check(accepted.StatusCode==HttpStatusCode.Redirect && await ManagerAt(third)!=0,"Unconsumed Manager invitation accepted after vacancy");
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
    var saved=await db.Orders.AsNoTracking().SingleAsync(o=>o.AttemptId==Guid.Parse(second));
    var operations="/Staff/Operations";
    var selected=operations+"?branchId="+branchId;
    Check(saved.Status=="Received" && (await employee.GetStringAsync(operations)).Contains("OD-"+saved.Id) &&
        (await manager.GetStringAsync(operations)).Contains("OD-"+saved.Id),"Staff and Manager see received Setapak order");
    Check((await owner.GetStringAsync(operations)).Contains("Select an active branch") &&
        (await owner.GetStringAsync(selected)).Contains("OD-"+saved.Id),"Owner selects branch to see order");
    Check((await manager.GetAsync(operations+"?branchId="+(await db.Branches.SingleAsync(b=>b.BID=="bID2")).Id)).StatusCode==HttpStatusCode.Redirect &&
        (await employee.GetAsync(operations+"?branchId="+(await db.Branches.SingleAsync(b=>b.BID=="bID2")).Id)).StatusCode==HttpStatusCode.Redirect,
        "Manager and Staff cannot read another branch queue");
    using var stranger=Client(customerPort);
    Check((await stranger.GetAsync("/Customer/Takeaway/Confirmation?id="+second)).StatusCode==HttpStatusCode.Unauthorized,
        "Different guest cannot read saved order");
    var orderConfirmation="/Customer/Takeaway/Confirmation?id="+second;
    Check((await setapak.GetStringAsync(orderConfirmation)).Contains("Received"),"Guest confirmation shows Received");
    var noAcceptToken=await employee.PostAsync(operations+"/Accept",new FormUrlEncodedContent(new Dictionary<string,string>{["id"]=saved.Id.ToString(),["branchId"]=branchId}));
    Check(noAcceptToken.StatusCode==HttpStatusCode.BadRequest && await db.Orders.Where(o=>o.Id==saved.Id).Select(o=>o.Status).SingleAsync()=="Received",
        "Invalid antiforgery leaves order Received");
    var cross=await Post(employee,operations,new(){["id"]=saved.Id.ToString(),["branchId"]=(await db.Branches.SingleAsync(b=>b.BID=="bID2")).Id.ToString()},operations+"/Accept");
    Check(cross.StatusCode==HttpStatusCode.Redirect && await db.Orders.Where(o=>o.Id==saved.Id).Select(o=>o.Status).SingleAsync()=="Received",
        "Cross-branch acceptance leaves order untouched");
    Task<HttpResponseMessage> Accept(HttpClient client)=>Post(client,operations,new(){["id"]=saved.Id.ToString(),["branchId"]=branchId},operations+"/Accept");
    var accepts=await Task.WhenAll(Accept(employee),Accept(manager));
    Check(accepts.Count(r=>r.StatusCode==HttpStatusCode.Redirect)==1 && accepts.Count(r=>r.StatusCode==HttpStatusCode.Conflict)==1 &&
        await db.Orders.Where(o=>o.Id==saved.Id).Select(o=>o.Status).SingleAsync()=="Accepted",
        "Concurrent Manager and Staff accepts produce one transition");
    async Task<Order> ReceivedFixture()
    {
        var attempt=new CheckoutAttempt { Id=Guid.NewGuid(), Revision=Guid.NewGuid(), BranchId=int.Parse(branchId),
            GuestHash=Guid.NewGuid().ToString("N"), RequestHash="fixture", RecoveryHash=Guid.NewGuid().ToString("N"),
            CatalogVersion="fixture", CreatedAtUtc=DateTimeOffset.UtcNow, GuestExpiresAtUtc=DateTimeOffset.UtcNow.AddHours(1), State=AttemptState.Committed };
        var fixture=new Order { Attempt=attempt, CreatedAtUtc=DateTimeOffset.UtcNow, Status="Received", Total=1m };
        db.Orders.Add(fixture);
        await db.SaveChangesAsync();
        return fixture;
    }
    var managerOrder=await ReceivedFixture();
    var ownerOrder=await ReceivedFixture();
    Check((await Post(manager,operations,new(){["id"]=managerOrder.Id.ToString(),["branchId"]=branchId},operations+"/Accept")).StatusCode==HttpStatusCode.Redirect &&
        (await Post(owner,operations,new(){["id"]=ownerOrder.Id.ToString(),["branchId"]=branchId},operations+"/Accept")).StatusCode==HttpStatusCode.Redirect &&
        await db.Orders.CountAsync(o=>o.Id==managerOrder.Id && o.Status=="Accepted")==1 &&
        await db.Orders.CountAsync(o=>o.Id==ownerOrder.Id && o.Status=="Accepted")==1,
        "Manager and Owner independently accept authorized branch orders");
    Check((await Accept(owner)).StatusCode==HttpStatusCode.Conflict && (await setapak.GetStringAsync(orderConfirmation)).Contains("Accepted"),
        "Repeated accept is rejected and same guest sees Accepted after refresh");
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
    Check(await db.Orders.AsNoTracking().Where(o=>o.Id==legacy.OrderId).Select(o=>o.Status).SingleAsync()=="Received",
        "Existing takeaway order gains Received without changing its identity");
    Check(legacy.ProductId=="SG01" && legacy.Name=="Original tart" && legacy.Portion=="Legacy pack" && legacy.UnitPrice==1 && legacy.Quantity==1,
        "Mapped historical ID and sale snapshots survived upgrade");
    Check(await db.Products.CountAsync()==58 && await db.Products.AnyAsync(p=>p.Id=="SG01" && p.UnitsPerPack==6) &&
        await db.Products.AnyAsync(p=>p.Id=="SG02" && p.UnitsPerPack==2),"58 legacy products retained including both tart packs");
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
