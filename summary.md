# DineFlow solution summary

The Staff Portal now uses manual cookie authentication, SQL Server LocalDB account records, invitations and three role layouts. Follow [staff portal setup](docs/staff-portal.md) for the current access flow. The customer and operational pages described below remain prototypes.

## Running on your laptop

The startup log shows that DineFlow started successfully in Development and listened at **http://localhost:5180**. Enter that exact address while the console is running. The original launch profile specified HTTP only, so `https://localhost:5180` could not connect. The Windows DPAPI message is informational and describes protection for ASP.NET Core Data Protection keys. HTTPS uses a separate TLS certificate.

Both Visual Studio profiles now open the browser on launch. Stop the existing run and start again to apply the profile settings.

| Visual Studio profile | Address | Prerequisite |
|---|---|---|
| DineFlow | http://localhost:5180 | .NET 10 SDK |
| DineFlow HTTPS | https://localhost:7180 | Trusted ASP.NET Core development certificate |

To use the HTTPS profile, run `dotnet dev-certs https --trust` in a regular PowerShell window under your Windows account and approve the Windows certificate prompt if it appears. In Visual Studio, select **DineFlow HTTPS** and press **Ctrl+F5**. Use the address printed in the new startup log. The separate port keeps the protocol explicit. [Microsoft MVC setup guide](https://learn.microsoft.com/en-us/aspnet/core/tutorials/first-mvc-app/start-mvc?view=aspnetcore-10.0)

## How the code is organized

| File or folder | Responsibility |
|---|---|
| `DineFlow.slnx` and `DineFlow.csproj` | Visual Studio solution and its single ASP.NET Core web project targeting .NET 10. |
| `Program.cs` | Registers MVC controllers with views. In Development it serves static assets and maps area routes before the main route. The development restriction keeps the unauthenticated staff preview out of a production run. |
| `Properties/launchSettings.json` | Sets local HTTP and HTTPS bindings, the Development environment and browser launch. |
| `Controllers/HomeController.cs` and `Views/Home/Index.cshtml` | Site-wide starting page linking to the customer, staff and display experiences. |
| `Areas/Customer` | Branch, menu, basket, checkout and order-status screens. Its `Models` folder holds the checkout form model and mode enum. |
| `Areas/Staff` | Staff workspace and separate controllers and views for access, branch/table/session operations, menu administration, kitchen/handoff, payments and history. |
| `Areas/Display` | Public readiness-board preview. |
| `Views/Shared/_Layout.cshtml`, `_ViewStart.cshtml`, `_ViewImports.cshtml` | Common navigation and page shell, layout selection and MVC Tag Helper imports. |
| `wwwroot/css/site.css` | Shared responsive styles. |

## Why both Areas and Models exist

`Areas` is the standard ASP.NET Core MVC name for a folder that groups features by route and view location. An area can contain its own `Controllers`, `Views` and `Models`. Here `[Area("Customer")]` on `CheckoutController` matches the `Customer` route segment and Razor finds its index view at `Areas/Customer/Views/Checkout/Index.cshtml`. Renaming `Areas` to `Model` would break conventional Razor view discovery. Keep the plural `Models` name for model code such as `Areas/Customer/Models/CheckoutVm.cs`. [Microsoft Areas documentation](https://learn.microsoft.com/en-us/aspnet/core/mvc/controllers/areas?view=aspnetcore-10.0)

The shared root `Models` folder now holds PortalDb and staff access entities. Future `Order`, `OrderLine` and `Payment` entities will serve multiple areas. The checkout form model stays with the customer area because it describes user input for one screen.

## What works today

The walkthrough shows the branch, menu, basket and order-status screens alongside staff and public views. Checkout is interactive. A GET renders the mode form. A POST validates the antiforgery token and submitted `CheckoutVm`, then renders the appropriate preview. Dine-in shows the future branch table selector. Takeaway shows collection details.

Staff sign-in, invitations, branch creation, account suspension and ownership transfer now use the staff database. Order placement, payment, readiness publication, handoff and session closure remain prototypes. The [team guide](README.md) maps responsibilities and [ERDv2](docs/ERDv2.wsd) records implemented and planned relationships.
