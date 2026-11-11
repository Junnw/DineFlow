# DineFlow ASP.NET Core 10 MVC prototype

## 1. Assignment modules

Use one C# ASP.NET Core MVC application with Razor views, EF Core code-first migrations and the course's file-based SQL Server Express setup. Use annotated entities and view models, repeat business checks on the server, and implement staff authentication with manual cookies and password hashing. The prototype's main business process is branch-scoped table service from checkout to staff-controlled session closure.

The eight proposed core modules consolidate the ten DineFlow planning areas. The three ownership slots illustrate the assignment's approximate two to three core modules per student. Named PICs and any additional features claimed for marks remain open.

| Proposed PIC | Core module | Planning area | Demo behavior and data |
|---|---|---|---|
| Student A | Staff access | M01 | Sign in and restrict staff actions to assigned branches and roles. Uses StaffAccount and StaffBranch. |
| Student A | Branch, table and session operations | M02 | Select a branch, validate a dine-in table, view its open session and close it manually after all active orders qualify. Uses Branch, DiningTable and DiningSession. |
| Student A | Menu administration | M03 | Maintain branch categories, item prices, availability and a menu photo. Uses MenuCategory and MenuItem. |
| Student B | Menu discovery and basket | M04–M05 | Browse the selected branch, filter items and edit quantities in a server-session basket. Reads Branch, MenuCategory and MenuItem. |
| Student B | Checkout and order control | M06 | Choose mode first, verify basket and table server-side, then save the order and its lines and show the order number before payment. Uses Order, OrderLine and DiningSession for dine-in. |
| Student C | Kitchen, readiness and handoff | M07–M08 | Track preparation, publish readiness using the order number, show active numbers on the public board and confirm delivery or collection. Uses Order and staff or customer access checks. |
| Student C | Payments and receipts | M09 | Cashier confirms one full payment and the paid receipt becomes available. Uses Payment, Order and OrderLine. |
| Student C | Order history and review | M10 | Staff review branch order history, and a customer with a valid order credential can revisit that order. Uses read queries over Order, OrderLine and Payment. |

Relevant course evidence includes P04 slides 7–21 for annotated form and server checks, P05 slides 3–7 for many-to-many relationships, P07 slides 7–18 for manual cookies and roles, and P09 slides 4–8 and 20–31 for session baskets, order persistence and ownership. DineFlow adds branch validation, payment confirmation, handoff and manual session closure to the P09 flow.

## 2. First ERD

See [DineFlow_Prototype_ERD_v1.puml](DineFlow_Prototype_ERD_v1.puml) for the crow's-foot diagram with primary keys, foreign keys, required fields and multiplicities. This is the design diagram. The recorded brief calls for the taught Visual Studio 2026 entity-class export for the final report, as demonstrated in Chapter 5 slides 74–91.

| Relationship | Resolution |
|---|---|
| StaffAccount ↔ Branch | StaffBranch resolves M:N with composite PK (StaffAccountId, BranchId). A branch-specific role belongs to the membership. |
| Order ↔ MenuItem | OrderLine resolves M:N with composite PK (OrderId, MenuItemId). Each item appears once per order with a quantity and checkout snapshots of its name and unit price. |
| Branch → DiningTable → DiningSession | Each table belongs to one branch and can host multiple sessions over time. Each session belongs to one table. |
| Branch → MenuCategory → MenuItem | Each category belongs to one branch and each item belongs to one category. The branch is derived through the category. |
| Branch → Order and DiningSession → Order | Every order belongs to one branch. A dine-in order belongs to exactly one session, and a takeaway order has no session. Each persisted session has one or more dine-in orders. |
| Order → Payment | The shared PK/FK OrderId permits zero or one confirmed payment per order. The paid receipt is generated from the saved payment and order lines. |
| StaffAccount → Payment and DiningSession | Every payment has one confirming staff account. A session has an optional closing staff account, populated with its closure timestamp. |

### Integrity rules and prototype assumptions

- Table codes are unique within a branch. Enforce one open session per table with a filtered unique index where ClosedAtUtc is null. Use a migration for the filtered index and relational checks where annotations cannot express them.
- Validate that the selected table, session and all items belong to the order's branch. A server-side check must also enforce active staff membership and the required branch role on each staff operation. Retain referenced records for history, and mark discontinued items or tables inactive instead of deleting them.
- At checkout, revalidate availability and quantities and calculate MYR totals from current database prices. Save any newly opened session, order and lines atomically. Use a globally unique order number and a per-checkout request ID for retries. Scope retries to the same private owner credential and submitted checkout intent.
- For the guest prototype, issue a random private order credential in a protected browser cookie and persist its hash with an expiry. Use it for private order reads and customer delivery confirmation. Keep the displayed order number public. Guest access on another device and recovery after cookie loss need a separate decision.
- Treat payment, fulfillment, readiness publication and session closure independently. A Payment row records confirmed full payment. Fulfillment can move through queued, preparing, ready and handed off after payment. ReadyPublishedAtUtc supplies the display flag, and HandedOffAtUtc records delivery or collection. Restrict the public board to published orders awaiting handoff and show only public order numbers.
- For the first prototype, propose cashier-confirmed payment, staff-confirmed takeaway collection and session creation with the first valid dine-in order. Staff or the owning customer may confirm dine-in delivery after readiness publication. Takeaway scope remains subject to tutor confirmation.
- Staff close a session manually after every active order has confirmed payment, recorded readiness and delivery. With cancellation outside v1, every order in the session counts. Recheck the gate atomically and coordinate closure with concurrent checkout for the same table so a late order cannot enter a closed session.

## 3. Gap review after ERD v1

| Priority | Candidate or missing module capability | Purpose and relationship |
|---|---|---|
| Resolve before the full demo | Cancellation and abandoned checkout | An unpaid dine-in order can block session closure. Agree who may cancel it, when it stops counting and how to handle a payment arriving at the same time. A first revision can add cancellation time, actor and reason to Order. Use OrderStatusEvent if multiple transitions require a durable history. |
| Resolve with the guest-access decision | CustomerAccount or OrderAccessGrant | CustomerAccount supports account-based history through a nullable Order FK. OrderAccessGrant supports reissuing, revoking or expiring multiple order credentials with a 1:N Order relationship. The v1 cookie only covers the originating browser until expiry. |
| Add if handoff accountability is assessed | OrderHandoff | Records whether staff or the owning customer confirmed delivery or collection, when, and the staff actor when applicable. A shared PK/FK OrderId gives each order at most one final handoff. |
| Add if branch menus share items | BranchMenuItem | Separates a shared item definition from each branch's price, availability and category. Its branch/item key resolves Branch ↔ MenuItem M:N. OrderLine would reference the branch offering and retain snapshots. |
| Add if payment scope expands | PaymentAttempt and Refund | PaymentAttempt gives Order a 1:N record of failures, retries and external references. Refund links to the confirmed payment and records reversal amount and reason. The v1 payment model covers one confirmed full payment. |
| Add if kitchen workflow requires traceability | OrderStatusEvent | Records transitions, actor and timestamp per order. It supports explaining who prepared, published or handed off an order and lets staff reconstruct delays. Keep the current status on Order for operational queries. |
| Optional assignment feature | PasswordResetToken | Adds expiring, single-use password recovery to staff access. StaffAccount has zero or more issued tokens with hash, expiry and consumption time. See P08 slide 14. |
| Optional assignment feature | OrderFeedback | Adds customer ratings or comments after handoff. Order has at most one feedback record for a simple prototype, gated by ownership and handoff state. Staff history can remain a read query. |

The basket can stay in server session for the demo. A persistent Basket and BasketLine become relevant if customers need cross-device recovery. A QR code can point to the branch route, and a paid receipt can be generated as a view. Separate QR or Receipt tables become relevant if issued codes or numbered receipt reissues need their own lifecycle.

### Demo scenarios to verify after implementation

1. Reject a wrong-branch table or item submitted directly to checkout. A valid dine-in checkout saves the order number before any payment row exists.
2. Create two orders for one table. With one unpaid or undelivered, manual closure is refused. Pay, publish and deliver both, then close the session as authorized staff.
3. Complete takeaway through payment, readiness and staff-confirmed collection. The order has no DiningSessionId and leaves the public board after handoff.
4. Try an order number without the private owner credential and verify that private details and customer delivery confirmation are denied.
5. Retry checkout and payment confirmation and verify there is one order for that checkout and at most one confirmed payment.
