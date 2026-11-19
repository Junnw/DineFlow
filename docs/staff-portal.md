# Staff Portal setup and structure

Open DineFlow.slnx in Visual Studio 2026. Use the DineFlow Staff HTTPS launch profile and visit https://localhost:7181/Staff/Access.

Visual Studio opens the sign-in page when you start the Staff project with that profile. From PowerShell, run the command below from the solution directory and open the sign-in address manually after the server starts.

```powershell
dotnet run --project src/DineFlow.Staff --launch-profile "DineFlow Staff HTTPS"
```

The account database uses SQL Server Express LocalDB, database DineFlowPortal. The Development profile uses the existing LocalDB database for your Windows account. For a published staff host, supply ConnectionStrings__Portal externally and configure HTTPS. Use a distinct staff hostname in deployment because cookies are scoped by hostname, and ports alone do not isolate cookies.

From the solution folder, initialize the first Owner once.

```powershell
dotnet run --project src/DineFlow.Staff --launch-profile "DineFlow Staff HTTPS" -- --setup-owner
```

This applies the EF code-first migrations and prompts locally for the Owner email and a hidden password of 15–128 characters. The fixed ownership row prevents repeated bootstrap. Start the web application afterward. Owner signs in with branch 0.

In Team, the Owner creates a branch and notes its number. The Owner invites a Manager using that branch number. Copy the invitation code privately to the intended recipient. The recipient opens /Staff/Access/Accept, enters the code and matching email, and chooses a password. An existing account supplies its current password. The Manager signs in with the branch number and can invite Staff for branches they manage.

Invitations expire in 24 hours and can be revoked by number. They grant Manager or Staff membership. A code is stored as a SHA-256 digest and consumed in a serializable transaction. Acceptance rechecks the issuer's current account, role, branch and active status. Existing membership requires an explicit access review.

Owner can suspend another account in Ownership after reauthenticating. Suspension invalidates the account's cookies on subsequent requests. The Owner can also issue a transfer code to another active account. The recipient signs in, opens Accept ownership transfer, and accepts with their password. The one-hour code is consumed atomically, ownership changes, and both users' existing sessions are invalidated. Any earlier branch memberships remain recorded and determine the previous Owner's subsequent branch access. The current Owner cannot be suspended through the portal.

## Code responsibilities

- src/DineFlow.Core/Models/PortalDb.cs defines annotated account, branch membership, ownership, invitation, transfer and audit entities.
- src/DineFlow.Core/Migrations contains the generated schema changes.
- Security/PortalSecurity.cs validates current database authority and refreshes role claims on each cookie-authenticated request.
- Security/StaffAreaConvention.cs protects every Staff controller by default and requires HTTPS. Anonymous access is explicitly limited to sign-in, invitation acceptance and access-denied responses.
- Security/OwnerSetup.cs supplies the operator-only initial setup.
- Areas/Staff/Models/PortalPresentation.cs supplies a common abstract presentation type with Owner, Manager and Staff implementations.
- Areas/Staff/Views/_ViewStart.cshtml places the presentation in ViewBag and selects one of the three role layouts. Each layout uses the common portal shell and stylesheet.
- Controller policies independently authorize manager-only and owner-only operations. Navigation visibility is presentation.

The protected portal is recorded as Staff Portal and Delegated Account Management, a proposed additional feature under M01. Tutor acceptance of the marking classification remains pending.

The solution builds and publishes the customer and staff hosts independently. Staff authentication, controller discovery and Owner initialization live in DineFlow.Staff. Staff routes and static assets are absent from DineFlow.Customer. Existing staff users sign in again after switching to the staff host because it uses its own Data Protection application name.

## Remaining operational work

Menu, order, kitchen, payment and session pages remain previews awaiting the operational database implementation. Account administration, invitations, suspension and ownership transfer are database-backed.

Automated email delivery, password recovery, Owner MFA and operator recovery after losing the sole Owner credentials remain future work. Invitations are handed to recipients privately for this assignment implementation.

ERDv2.wsd distinguishes the implemented staff schema from the planned operational schema. Its PlantUML source has been reviewed but has not been visually rendered.
