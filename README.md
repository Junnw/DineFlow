# DineFlow MVC prototype

Open DineFlow.slnx in Visual Studio 2026 with the .NET 10 SDK. Select either web project as the startup project, or configure both as startup projects. Use the named launch profiles to run the sites side by side.

| Project | Launch profile | Local address |
|---|---|---|
| DineFlow.Customer | DineFlow Customer | http://localhost:5180 |
| DineFlow.Customer | DineFlow Customer HTTPS | https://localhost:7180 |
| DineFlow.Staff | DineFlow Staff HTTPS | https://localhost:7181/Staff/Access |

For HTTPS, trust the ASP.NET Core development certificate once with `dotnet dev-certs https --trust`. Visual Studio uses the launch profile to open a browser. If you run either command below from PowerShell, open the corresponding address in the table after the console prints `Now listening on`.

```powershell
dotnet run --project src/DineFlow.Customer --launch-profile "DineFlow Customer"
dotnet run --project src/DineFlow.Staff --launch-profile "DineFlow Staff HTTPS"
```

The customer host serves the customer and public display screens. The staff host serves the staff portal and owns the staff database connection. DineFlow.Core holds the EF model and existing migrations. For first-owner initialization and deployment configuration, follow [staff portal setup](docs/staff-portal.md).

The solution file stays at the repository root. The three project folders are siblings under `src/`, and `verification/` and `docs/` stay at the root. When running the Staff project locally, the expected content root is `src/DineFlow.Staff`, where that host reads its configuration and finds its web assets.

## Team boundaries

| Proposed owner | Modules | Working folders |
|---|---|---|
| Student A | M01 staff access, M02 branch/table/session operations, M03 menu administration | src/DineFlow.Staff/Areas/Staff controllers and views for Access, Operations and Catalog |
| Student B | M04–M05 browse and basket, M06 checkout/order control | src/DineFlow.Customer/Areas/Customer, including typed checkout input in Models |
| Student C | M07–M08 kitchen/handoff, M09 payments/receipts, M10 history | src/DineFlow.Staff/Areas/Staff controllers and views for Fulfillment, Payments and History, plus src/DineFlow.Customer/Areas/Display |

Each area follows Controllers, Views/{Controller}/{Action}.cshtml, and Models for area-specific view models when needed. Shared layout, stylesheet, startup, and the future schema require coordination. Keep the shared order and state contracts in a single coordinated change when introducing EF. Each owner can then wire their screens against that contract without duplicating entities. The ownership slots are placeholders.

## Coding style

Use C# MVC with file-scoped namespaces, nullable reference checking, small controller actions, strongly typed Razor forms and tag helpers. This follows P01’s shared layout and P04’s GET/POST and annotated view-model conventions. Checkout demonstrates an anti-forgery-protected POST and server validation. Persisted actions can follow POST, validate, save, and redirect with TempData feedback. Add client-side form validation when wiring the persistent actions.

P07 informs staff manual cookie authentication and branch authorization. P09 informs the future session basket and saving the order and lines together, adapted so checkout issues the number before payment. Extend the annotated EF Core model in DineFlow.Core with SQL Server Express and code-first migrations. Split entity files as the domain grows. Keep area form models separate from EF entities.

## Database handoff

| Flow checkpoint | Future backing data and rule |
|---|---|
| Select branch, browse menu | Read active Branch and branch-scoped MenuCategory and MenuItem. Use real database keys when data is connected. |
| Basket | Keep item keys and quantities in server session, scoped to the selected branch. Reload current prices and availability at checkout. |
| Checkout | Validate branch and basket on the server. Dine-in requires a table in the selected branch and an open DiningSession. Takeaway has no session. Save Order and OrderLine atomically and issue the order number before payment. |
| Private status and payment | Enforce owner access independently of the displayed order number. Save confirmed Payment separately. Derive the paid receipt from saved payment and order lines. |
| Kitchen, board and handoff | Staff publish readiness by order number within their branch. The board shows only published numbers awaiting handoff. Staff or the owning customer can confirm dine-in delivery. Staff-confirmed takeaway pickup remains a prototype assumption. |
| Manual session closure | Authorized staff close only when all active orders are paid, readiness was published and delivery was recorded. Coordinate closure with concurrent checkout and decide how abandoned orders leave the active set. |
| Staff access and history | StaffAccount and StaffBranch establish identity, branch membership and role. Filter history at query time by authorized branch. |

See [ERDv2](docs/ERDv2.wsd) for implemented and planned entities. The checkout mode form is interactive. Staff account management uses the database. Order submission and operational staff commands remain previews.

## Walkthrough

1. Follow Customer → branch preview → menu → basket → checkout.
2. Submit without a mode to see validation. Try dine-in and takeaway separately and compare the requirements.
3. Open order status to see where the order number, paid receipt and handoff appear.
4. In Staff workspace, follow payment confirmation, kitchen readiness, handoff and session closure. Open Ready board separately to see the public display.
