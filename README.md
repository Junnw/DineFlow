# DineFlow MVC prototype

The protected Staff Portal is available through the HTTPS profile. Follow [staff portal setup](docs/staff-portal.md) for first-owner initialization and invitations. See [weekly progress](docs/weekly-progress.md) and [ERDv2](docs/ERDv2.wsd).

Open `DineFlow.slnx` in Visual Studio 2026. Select the **DineFlow** launch profile and press **Ctrl+F5** to run the walkthrough. The application listens at `http://localhost:5180`.

For HTTPS, follow the certificate and launch instructions in [summary.md](summary.md).

You can also run the local walkthrough with the .NET 10 SDK.

```powershell
dotnet run --project .\DineFlow\DineFlow.csproj
```

Open http://localhost:5180. The launch profile binds to localhost and enables the Development-only routes. Run the command from the parent workspace.

## Team boundaries

| Proposed owner | Modules | Working folders |
|---|---|---|
| Student A | M01 staff access, M02 branch/table/session operations, M03 menu administration | Areas/Staff/Controllers and Views for Access, Operations and Catalog |
| Student B | M04–M05 browse and basket, M06 checkout/order control | Areas/Customer, including typed checkout input in Models |
| Student C | M07–M08 kitchen/handoff, M09 payments/receipts, M10 history | Areas/Staff/Controllers and Views for Fulfillment, Payments and History, plus Areas/Display |

Each area follows Controllers, Views/{Controller}/{Action}.cshtml, and Models for area-specific view models when needed. Shared layout, stylesheet, startup, and the future schema require coordination. Keep the shared order and state contracts in a single coordinated change when introducing EF. Each owner can then wire their screens against that contract without duplicating entities. The ownership slots are placeholders.

## Coding style

Use one C# MVC app with file-scoped namespaces, nullable reference checking, small controller actions, strongly typed Razor forms and tag helpers. This follows P01’s shared layout and P04’s GET/POST and annotated view-model conventions. Checkout demonstrates an anti-forgery-protected POST and server validation. Persisted actions can follow POST, validate, save, and redirect with TempData feedback. Add client-side form validation when wiring the persistent actions.

P07 informs future manual cookie authentication and branch authorization. P09 informs the future session basket and saving the order and lines together, adapted so checkout issues the number before payment. Adopt a shared Models/DB.cs for the initial annotated EF Core model, with file-based SQL Server Express and code-first migrations. Split entity files as the domain grows. Keep area form models separate from EF entities.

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
