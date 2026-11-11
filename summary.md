# DineFlow solution summary

Open DineFlow.slnx in Visual Studio 2026 and choose the startup projects and launch profiles in the [README](README.md). Customer HTTP uses port 5180, customer HTTPS uses 7180, and staff HTTPS uses 7181. Use the protocol and port shown in the startup log.

| Project | Responsibility |
|---|---|
| DineFlow.Customer | Landing page, Customer and Display MVC areas, customer views and static files |
| DineFlow.Staff | Staff MVC area, manual cookie sign-in, role policies, invitation flows and first-owner setup |
| DineFlow.Core | Shared EF entities, PortalDb and the original migrations |
| verification/PortalChecks | Exercises both published hosts using HTTPS and a temporary LocalDB database |

## Why both Areas and Models exist

`Areas` is the standard ASP.NET Core MVC name for a folder that groups features by route and view location. An area can contain its own `Controllers`, `Views` and `Models`. Here `[Area("Customer")]` on `CheckoutController` matches the `Customer` route segment and Razor finds its index view at `Areas/Customer/Views/Checkout/Index.cshtml`. Renaming `Areas` to `Model` would break conventional Razor view discovery. Keep the plural `Models` name for model code such as `Areas/Customer/Models/CheckoutVm.cs`. [Microsoft Areas documentation](https://learn.microsoft.com/en-us/aspnet/core/mvc/controllers/areas?view=aspnetcore-10.0)

The shared `src/DineFlow.Core/Models` folder now holds PortalDb and staff access entities. Future `Order`, `OrderLine` and `Payment` entities will serve multiple areas. The checkout form model stays with the customer area because it describes user input for one screen.

## What works today

The walkthrough shows the branch, menu, basket and order-status screens alongside staff and public views. Checkout is interactive. A GET renders the mode form. A POST validates the antiforgery token and submitted `CheckoutVm`, then renders the appropriate preview. Dine-in shows the future branch table selector. Takeaway shows collection details.

Staff sign-in, invitations, branch creation, account suspension and ownership transfer now use the staff database. Order placement, payment, readiness publication, handoff and session closure remain prototypes. The [team guide](README.md) maps responsibilities and [ERDv2](docs/ERDv2.wsd) records implemented and planned relationships.
