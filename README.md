# DineFlow MVC prototype

Open DineFlow.slnx in Visual Studio 2026 with the .NET 10 SDK. Select either web project as the startup project, or configure both as startup projects. Use the named launch profiles to run the sites side by side.

| Project | Launch profile | Local address |
|---|---|---|
| DineFlow.Customer | DineFlow Customer | http://localhost:5180 |
| DineFlow.Customer | DineFlow Customer HTTPS | https://localhost:7180 and http://localhost:5180 |
| DineFlow.Staff | DineFlow Staff HTTPS | https://localhost:7181/Staff/Access |

For HTTPS, trust the ASP.NET Core development certificate once with `dotnet dev-certs https --trust`. Visual Studio uses the launch profile to open a browser. If you run either command below from PowerShell, open the corresponding address in the table after the console prints `Now listening on`.

```powershell
dotnet run --project src/DineFlow.Customer --launch-profile "DineFlow Customer HTTPS"
dotnet run --project src/DineFlow.Staff --launch-profile "DineFlow Staff HTTPS"
```

The Customer HTTPS profile starts one application on HTTPS port 7180 and HTTP port 5180. Open https://localhost:7180/Customer/Takeaway. HTTP requests to port 5180 redirect automatically to HTTPS. Keep the terminal running while using the website.

The customer host serves the customer and public display screens. The staff host serves the staff portal and owns the staff database connection. DineFlow.Core holds the EF model and existing migrations. For first-owner initialization and deployment configuration, follow [staff portal setup](docs/staff-portal.md).

The solution file stays at the repository root. The three project folders are siblings under `src/`, and `verification/` and `docs/` stay at the root. When running the Staff project locally, the expected content root is `src/DineFlow.Staff`, where that host reads its configuration and finds its web assets.

## Team boundaries

| Proposed owner | Modules | Working folders |
|---|---|---|
| Student A | M01 staff access, M02 branch/table/session operations, M03 menu administration | src/DineFlow.Staff/Areas/Staff controllers and views for Access, Operations and Catalog |
| Student B | M04–M05 browse and basket, M06 checkout/order control | src/DineFlow.Customer/Areas/Customer, including typed checkout input in Models |
| Student C | M07–M08 kitchen/handoff, M09 payments/receipts, M10 history | src/DineFlow.Staff/Areas/Staff controllers and views for Fulfillment, Payments and History, plus src/DineFlow.Customer/Areas/Display |

Each area follows Controllers, Views/{Controller}/{Action}.cshtml, and Models for area-specific view models when needed. Shared layout, stylesheet, startup, and the shared schema require coordination. Keep the shared order and state contracts in a single coordinated change when updating EF. Each owner can then wire their screens against that contract without duplicating entities. The ownership slots are placeholders.

## Coding style

Use C# MVC with file-scoped namespaces, nullable reference checking, small controller actions, strongly typed Razor forms and tag helpers. This follows P01’s shared layout and P04’s GET/POST and annotated view-model conventions. Checkout demonstrates an anti-forgery-protected POST and server validation. Persisted actions can follow POST, validate, save, and redirect with TempData feedback. Add client-side form validation when wiring the persistent actions.

P07 informs staff manual cookie authentication and branch authorization. P09 informs the session basket and saving the order and lines together, adapted so checkout issues the number before payment. Extend the annotated EF Core model in DineFlow.Core with SQL Server Express and code-first migrations. Split entity files as the domain grows. Keep area form models separate from EF entities.

## Database handoff

| Flow checkpoint | Implemented and planned rules |
|---|---|
| Select branch, browse menu | Read shared catalog products and apply branch visibility. |
| Basket | Keep item keys and quantities in server session, scoped to the selected branch. Reload current prices and availability at checkout. |
| Checkout | Validate branch and basket on the server. Dine-in requires a table in the selected branch and an open DiningSession. Takeaway has no session. Save Order and OrderLine atomically and issue the order number before payment. |
| Private status and payment | Enforce owner access independently of the displayed order number. Save confirmed Payment separately. Derive the paid receipt from saved payment and order lines. |
| Kitchen, board and handoff | Staff publish readiness by order number within their branch. The board shows only published numbers awaiting handoff. Staff or the owning customer can confirm dine-in delivery. Staff-confirmed takeaway pickup remains a prototype assumption. |
| Manual session closure | Authorized staff close only when all active orders are paid, readiness was published and delivery was recorded. Coordinate closure with concurrent checkout and decide how abandoned orders leave the active set. |
| Staff access and history | StaffAccount and StaffBranch establish identity, branch membership and role. Filter history at query time by authorized branch. |

See [ERDv2](docs/ERDv2.wsd) for implemented and planned entities. Takeaway checkout saves the order and its lines together and issues the order number before payment. Staff acceptance unlocks M09 payments and receipts. Team persists invitations, acceptance, Manager appointments, replacements and vacancies. Managers schedule their branch employees, Owners can override schedules, and employees view their own shifts and record check-in and check-out. Dine-in table/session handling, kitchen readiness, handoff and table closure remain preview workflows.

## Walkthrough

1. Follow Customer → branch preview → menu → basket → checkout.
2. Submit without a mode to see validation. Submit a valid takeaway basket and refresh the confirmation to see the saved order number.
3. Open order status to see where the order number, paid receipt and handoff appear.
4. In the Staff preview screens, follow payment confirmation, kitchen readiness, handoff and session closure. Open Ready board separately to see the public display.

## Laptop demo sign-in (Setapak)

Open PowerShell and run:

```powershell
Set-Location 'C:\Users\junnw\Documents\ChatGPT\Web and mobile system design\DineFlow-Repository'
$env:ConnectionStrings__Portal = 'Server=(localdb)\MSSQLLocalDB;Database=DineFlowSchedulingDemo;Integrated Security=true;TrustServerCertificate=true'
dotnet run --project .\src\DineFlow.Staff --configuration Release --no-launch-profile -- --urls https://localhost:7281
```

Open https://localhost:7281/Staff/Access. Use branch number **5** (Setapak, bID5). Manager login: **manager0@example.test**. Staff login: **staff0@example.test**. In a second PowerShell window, copy the password from the credential file encrypted for your Windows user:

```powershell
(Import-Clixml "$env:LOCALAPPDATA\DineFlowSchedulingDemo\manager0.xml").GetNetworkCredential().Password | Set-Clipboard
```

For Staff, substitute staff0.xml. Paste into the password field, sign in, then clear the clipboard with `Set-Clipboard -Value ''`. Manager opens **Weekly Schedule**; Staff opens **My Shifts**. Both display Malaysia time (UTC+8). Sign out before switching roles. Stop the host with Ctrl+C.

For the saved lecturer demonstration, choose **23 November 2026** in **Week containing**, then **View week**. Manager0 and Staff0 should both see Staff0 at Setapak from Monday 23 November 20:00 to Tuesday 24 November 08:00.

Staff0 can check in from Monday 23 November 2026 at 20:00 inclusive through Tuesday 24 November at 08:00 exclusive, Malaysia time (UTC+8). After checking in, Staff0 can check out even after 08:00. The 22 November observation showed Upcoming with blank actual times and zero attendance rows. Staff0 subsequently completed the manual attendance walkthrough, as reported by the user.

Checkpoint and dated test evidence are in the [canonical progress record](<C:/Users/junnw/Documents/ChatGPT/Web and mobile system design/DineFlow/docs/progress/weekly-progress.md>). The local Team, scheduling and attendance commit is 3c3f594. Customer confirmation shows the saved status and links to payment after Staff accepts. Readiness, dining sessions and table closure remain later work.

## Takeaway acknowledgement demo

Run both hosts against the same designated demo database using a local `ConnectionStrings__Portal` override. Choose Setapak (bID5) in the Customer takeaway page, add one available item, review the basket and place the order. Keep the Customer browser session open and note the OD number on its confirmation, which initially shows Received. Sign in to the Staff host as Staff0 at branch 5, open Operations and accept that OD number. Refresh the original Customer confirmation to see Accepted. A repeated acceptance returns a conflict and leaves the order Accepted. The order number and saved lines remain the same. The guest confirmation requires its original private browser credential until expiry.

## Customer menu language

On the first Customer takeaway menu visit, choose English, Bahasa Melayu or 简体中文 before products load. The dialog suggests a language from the browser settings. Its server-rendered form also works without JavaScript. The visible language switcher keeps the current branch and active basket. The Customer host stores the validated preference in a Secure, HttpOnly, SameSite=Lax session cookie with Path=/. The preference survives refresh and server restarts while the browser retains the cookie.

Run one Customer process for the assignment. Its in-memory basket survives refresh and a Staff restart. The Customer process can lose unfinished baskets on restart or after the five-hour session idle timeout. A lost checkout offers branch selection and creates no replacement order. Reopen a saved order from its original confirmation link in the same browser within the original five-hour guest-access deadline. Basket activity does not extend that deadline.

The basket session cookie uses Secure, HttpOnly, SameSite=Lax and Path=/. With multiple Customer instances, sticky sessions keep requests on the assigned instance while it is available. Shared basket storage would require a distributed session provider such as Redis or SQL Server. This assignment setup requires no migration or ERD change.

The shared catalog retains the 58 stable product IDs, prices, pack sizes and branch visibility. The translation migration fills blank Malay and Simplified Chinese fields for the demo IDs. It preserves all existing copy, including text identical to English. The legacy catalog seeded English into all language fields, so those existing entries retain their copy until the Owner reviews and saves replacements. Review the drafts in the migration, especially food names and ingredient implications. Missing translations fall back to English. Checkout captures the displayed name, portion and price on each saved order line, so a later language change does not rewrite historical orders. The confirmation keeps the original order number, total and status.
# Fresh production database installation

The default build excludes the draft CustomerCatalogTranslations migration. The eight historical migrations retain their IDs and original source. Development first-Owner setup still applies the historical demo seed. Production first-Owner setup requires the reviewed schema to be applied first.

For a new, empty database, review and run `deployment/sql/fresh-production.sql` with SQL Server tooling. For example, replace `NewDineFlowDatabase` with the approved new target and use `sqlcmd -S '(localdb)\MSSQLLocalDB' -d NewDineFlowDatabase -E -b -i deployment/sql/fresh-production.sql`. The database must already exist and contain no user tables. The script runs in one transaction, creates the historical schema and history entries, and omits the demo catalog inserts. Existing databases require a separate upgrade review.

Publish each production host with `dotnet publish src/DineFlow.Customer -c Release` and `dotnet publish src/DineFlow.Staff -c Release`. Supply the same approved `ConnectionStrings__Portal` and set `DOTNET_ENVIRONMENT=Production` before running the published Staff DLL with `--setup-owner`. One Owner and the five configured branches will exist, with zero products. Add approved products through Owner Catalog.

To deliberately include the draft demo translation migration, publish both hosts and run PortalChecks with `-p:DemoCatalog=true`. This option is for demo verification. A build property applies at compilation, so use clean output directories when publishing different variants.

After applying the eight-migration baseline, apply `deployment/sql/upgrade-m09.sql` to the same fresh database before first-Owner setup. The forward script adds the Payment table and migration history entry. For existing databases, review the applied migration history and rehearse on a restored copy before applying the pending M09 migration.

Regenerate the reviewed baseline with `dotnet run --project verification/PortalChecks -c Release -- --write-fresh-sql deployment/sql/fresh-production.sql`, inspect the diff, and run the focused test from the repository root with `dotnet run --project verification/PortalChecks -c Release -- CustomerPublishDirectory StaffPublishDirectory --fresh-install`. It uses a generated disposable LocalDB database and deletes it in its cleanup path.

## M09 takeaway demonstration

Publish both demo hosts with `-p:DemoCatalog=true` and point them at the same isolated demo database. Set `Payments__EnableDemoSimulation=true` on Customer. Submit a Setapak takeaway order and record its OD number. Accept it in Staff Operations, then refresh Customer confirmation and open **Payment and receipt**.

For Cash, select Cash and confirm it from Staff Payments as an authorized branch operator. For Card or External Gateway simulation, select the method and choose a local demo outcome. Electronic success confirms within the simulation. The receipt displays the saved order and line values alongside the payment reference. The fulfillment state stays Accepted.

Run the focused disposable test with `dotnet run --project verification/PortalChecks -c Release -p:DemoCatalog=true -- CustomerPublishDirectory StaffPublishDirectory --m09`.
