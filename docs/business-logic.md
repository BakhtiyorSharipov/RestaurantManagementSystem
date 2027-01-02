# Business logic

This page describes how the restaurant application behaves today. It is derived from the code, not from plans. "Not enforced" marks a rule the code does not check. Source paths are relative to `src/`.

Open items from the pre-release audit (2026-12-31) are listed at the end.

## Roles

Defined in `RestaurantManagementSystem.Domain/Enums/EmployeeRole.cs`:

| Role | Purpose |
|---|---|
| SystemAdmin | Full access, including role changes. Reserved for the developer; no screen creates one today (see Known gaps). |
| Admin | Restaurant owner or manager. Manages menu, staff (Cashier/Cook only), expenses, reports and settings. |
| Cashier | Takes orders and payments. Sees only orders they created. |
| Cook | Kitchen screen: starts and finishes preparation. |

The API enforces roles with `[Authorize(Roles = ...)]` on every controller (`RestaurantManagementSystem.API/Controllers/V1`), and most handlers check again. Frontend route guards only hide screens.

### Permissions (`/api/v1/...`)

| Feature | SystemAdmin | Admin | Cashier | Cook | Anonymous |
|---|---|---|---|---|---|
| Login | | | | | yes |
| Own profile, change own password | yes | yes | yes | yes | |
| Employees: list, view, create, update, deactivate, reactivate, reset password | all | Cashier/Cook only | | | |
| Change an employee's role | yes | | | | |
| Categories and products: view | yes (incl. inactive, with cost) | yes | active only, cost hidden | active only, cost hidden | |
| Categories and products: create, edit, deactivate, reactivate | yes | yes | | | |
| Orders: create, payment method, confirm payment, complete, cancel, view, list | yes | yes | own orders only | | |
| Kitchen list, start preparing, mark ready | yes | yes | | yes | |
| Hall list (order numbers and status) | | | | | yes |
| Expense categories and expenses | yes | yes | | | |
| Dashboard and reports | yes | yes | | | |
| Customers: find, add, view balance and statement, take a payment | yes | yes | yes (active customers; cannot allow pay later) | | |
| Customers: edit, pay later and limit, own prices, regular orders, cancel a payment, deactivate | yes | yes | | | |
| Settings: view | | | | | yes |
| Settings: update | yes | yes | | | |

Nobody can deactivate themselves or reset their own password through the reset endpoint (they use change password). The last active SystemAdmin cannot be deactivated.

## Menu

- **Category:** name 1–100 characters, unique ignoring case. Can be deactivated and reactivated, never deleted.
- **Product:**
  - Belongs to one category. Name 1–150 characters; duplicate names are allowed.
  - `Price > 0` and `UnitCost >= 0`, stored as `numeric(18,2)`.
  - `SendToKitchen` decides whether the item appears on the kitchen screen.
  - Optional image: JPEG, PNG or WebP, at most 5 MB. MIME type, extension and file signature are all checked, and the file is stored under a random name in `/uploads/products/`.
- **Sales unit and quick amounts:** each product has a unit (default piece) and optional one-tap amounts for the till (up to 6, for example "1, 5, 10, 25"), which must fit the unit. At the till, products sold by weight or volume, or with quick amounts, open an amount picker; others are added one at a time.
- **Product option:**
  - Name 1–150 characters, with type `Remove` (for example "no onion") or `Extra` (for example "extra cheese").
  - `AdditionalPrice >= 0`; it must be `0` for `Remove`.
  - Name and type are unique per product.
  - Editing a product with "replace options" keeps the ID of every option that stays (same name and type), updates its price, adds new ones and deletes the rest.
- Cashier and Cook only see active products in active categories. Ordering checks both.
- **Combo:** an ordinary product (usually in a "Combos" category) with its own price, whose contents are set under *Products → Combo contents* (`PUT /products/{id}/combo`, Admin and SystemAdmin):
  - **Always included** items (burger, fries), each with an amount that fits its unit (1 piece, 0.2 kg).
  - **Choice groups** (up to 10), for example "Drink: pick 1" or "Sauces: up to 2": a name, at least `MinChoices` (0 or more) and at most `MaxChoices` (1 or more, not above the number of choices). Each choice may cost extra (a juice upgrade +3).
  - A combo is sold by the piece and cannot hold another combo; a product inside a combo cannot become a combo. Changing the unit of a product inside a combo is refused if its amount there no longer fits.
  - Saving again keeps the IDs of choices that stay (same group name and product), so a till with the old menu can still order them.
  - Empty contents turn it back into an ordinary product. The product's own `UnitCost` is not used for a combo.
  - The till does not show a combo whose always-included item is off the menu, or whose group has fewer choices on the menu than the customer must pick. Choices that are off the menu are hidden.

## Regular customers

A regular customer is a shop, office or person who orders often (`customers`). The word is generic on purpose: the same feature serves a burger place delivering to offices and a shop buying strips by the kilogram.

- **Fields:** name (required, 150), phone (30), address (500), notes (500), "may pay later", and an optional limit on what they may owe.
- **Phone lookup:** the phone is also stored as digits only, so "+992 90 111-22-33", "992901112233" and "111 22 33" find the same customer. One phone number belongs to one active customer (unique index); a customer without a phone is allowed.
- **Who:** cashiers find customers and add new ones at the till (a cashier's new customer never has pay later or a limit); managers edit them, set pay later and limits, own prices and regular orders. Customers are deactivated, never deleted, because orders point to them.
- **Own prices** (`customer_prices`): a price per product that replaces the menu price on this customer's orders. Options and combo upgrades are still added. Products without an own price use the menu price.
- **On an order:** `CustomerId` links the order. An empty name, phone or address is filled from the customer. Changing the customer of an unpaid order reprices it and clears a "pay later" choice.
- **Regular orders** (`regular_orders`, `regular_order_items`): a name, days of the week (bit 0 = Monday … bit 6 = Sunday), order type, note and products with amounts (no combos: they need choices at the till). The till lists the active ones due today (business day, Asia/Dushanbe); "Load" puts one into the cart for its customer, where it can still change. An order made from it stores `RegularOrderId`; the list shows it as done once a non-cancelled order exists for it today.
- **Delivery note:** deliveries and orders for regular customers can print an A4 delivery note from order details (items, amounts, prices, total, payment, two signature lines).

### Pay later

Off by default (**Settings → Allow pay later**). When on, the till offers **Pay later** (`PaymentMethod.Account = 2`) for an order whose customer is active and allowed to pay later.

- Choosing and confirming pay later are both checked: the setting, the customer, and the limit (`balance + this order ≤ limit`).
- Confirming works like any payment (the payment is Succeeded, the order goes to the kitchen), but no money is taken: the amount is added to what the customer owes.
- **Balance** = sum of Succeeded "pay later" payments of the customer's non-cancelled orders − sum of the customer's payments that are not cancelled. Cancelling an order removes it from the balance.
- **Customer payments** (`customer_payments`): cash or non-cash (with a provider from Settings), amount > 0, optional note. They are not tied to an order. A mistake is cancelled by a manager with a reason, never deleted.
- **Statement:** orders on account and payments in a period (default the last 30 days), with the balance at the start and at the end; printable on A4.

## Orders

### Creating an order (`CreateOrderCommandHandler`)

- Order types: `DineIn`, `Takeaway`, `Delivery`. A delivery address is required for `Delivery`.
- 1–100 lines. Each product has a **sales unit**: piece, kilogram, gram, litre, portion or box. Pieces, portions and boxes are whole numbers; kilograms, grams and litres allow up to 3 decimals (for example 5.5 kg). Quantities go up to 10,000.
- Customer fields are limited to the database sizes: name 150, phone 30, address 500, instructions 500.
- Every product must be active and in an active category.
- Each selected option must belong to the product and be active. Selecting the same option twice is rejected.
- Each line can carry a free-text **note** (max 200, for example "sauce separately"). It has no price and is shown on the kitchen screen, in order details and on the receipt. Owner-defined options remain the way to offer priced or common choices.
- A **table number** (max 20) can be given for `DineIn` orders; it is ignored for other types.
- **Correcting an unpaid order:** `PUT orders/{id}/items` replaces all lines of an order that is still PendingPayment with a Pending payment. The order keeps its number; the total and the payment amount are recalculated.
- The line total is rounded to the cent (5.5 kg × 12.99 = 71.45); the order total is the sum of the rounded lines.
- **Price snapshot:** each order item stores the product name, unit price, unit cost and selected options as they were at order time. Later menu changes do not alter existing orders.

### Pricing

```
unit price = product price + sum of selected Extra option prices   (Remove options cost 0)
             (product price = the customer's own price when the order has a customer with one)
line total = unit price × quantity
order total = sum of line totals
payment amount = order total
cost of goods = sum of (product unit cost × quantity)               (options carry no cost)

combo unit price = combo price + Extra options + upgrade prices of the choices picked
combo unit cost  = sum of (unit cost × amount) of the products inside, rounded to 2 decimals
```

A combo line stores a copy of what it holds (`order_item_components`: product, group, amount per combo, unit, cost, upgrade price), so later menu changes do not rewrite past orders. The line goes to the kitchen if any product inside does; kitchen cards list only those products, as totals for the line (2 combos = 2 burgers), and "to prepare today" counts them with the ordinary lines.

There is no tax, discount, service charge or rounding step. Money is stored as `numeric(18,2)`.

### Order number

- `generate_daily_order_number(date)` in PostgreSQL increments a per-day counter atomically (migration `AddOrderCounter`).
- Numbers start at 1 each business day. The business day is the calendar date in **Asia/Dushanbe** (UTC+5).
- The number is unique together with the business date.
- A failed order can leave a gap in the sequence.

### Status flow

```
PendingPayment ──confirm payment──► Paid ──start──► Preparing ──ready──► Ready ──complete──► Completed
       │                  └── no kitchen items ──────────────────────────► Ready
       └──────────── cancel (from any state except Completed / Cancelled) ───────────► Cancelled
```

| Step | Who | Rule |
|---|---|---|
| Create | SystemAdmin, Admin, Cashier | Creates the order, its items and a Pending payment without a method, in one save |
| Set payment method (Cash, Non-cash or Pay later) | Same, Cashier own orders only | Order must be PendingPayment. The method can be changed until payment is confirmed. Non-cash can name a provider, which must be one of the providers set up in Settings. Pay later: see Regular customers |
| Confirm payment | Same | A method must be set. Payment becomes Succeeded; `PaidAtUtc`, `ConfirmedBy` and `ConfirmedAtUtc` are recorded. For cash, the amount received can be given: it must cover the total, and the received amount and change are saved. Goes to Paid, or straight to Ready when no item is sent to the kitchen |
| Start preparing | SystemAdmin, Admin, Cook | Paid → Preparing. The order must have kitchen items |
| Mark ready | SystemAdmin, Admin, Cook | Preparing → Ready |
| Complete | SystemAdmin, Admin, Cashier (own) | Ready → Completed. Records `CompletedAtUtc`. Only completed orders count as revenue |
| Cancel | SystemAdmin, Admin, Cashier (own) | Allowed from PendingPayment, Paid, Preparing and Ready. A reason (max 500) is **required once the order is paid**, optional before. **The payment stays Succeeded; no refund is recorded** (refunds are planned for v2) |

## Kitchen, hall and realtime updates

- **Kitchen screen:** orders in Paid, Preparing or Ready that have kitchen items, from today and yesterday (business date). Only kitchen items are shown, oldest first. An older order nobody completed drops off the screen but is not completed automatically.
- **Production today:** above the kitchen board, a total per kitchen product for today's paid orders (for example "Strips 42.5 kg"), with how much is already ready or completed. Cancelled and unpaid orders are not counted (`GET orders/kitchen/production`).
- **Hall screen:** public, no login. Shows today's and yesterday's order numbers and statuses in Paid, Preparing or Ready, so orders still being made after midnight stay on the board.
- **SignalR hub `/hubs/restaurant`:** anonymous connections are allowed.
  - Groups are assigned when a connection starts: everyone joins `hall`; Cashier, Admin and SystemAdmin join `cashier:{employeeId}`, so whoever rang up an order hears that it is ready; Cook, Admin and SystemAdmin join `kitchen`.

| Event | Sent to | When |
|---|---|---|
| `KitchenOrderPaid` | kitchen | Payment confirmed for an order with kitchen items (order number, type, items with options, paid time) |
| `KitchenOrderStatusChanged` | kitchen | Start preparing, mark ready, complete; on cancel only if the order was paid and has kitchen items |
| `CashierOrderReady` | the cashier who created the order | Mark ready, or payment confirmed for an order without kitchen items |
| `HallOrderStatusChanged` | hall | Confirm payment, start, ready, complete, cancel (order number and status only) |

Events are sent after the database save. A failed send is logged and does not undo the change.

## Expenses

- Expense category: name 1–100, unique ignoring case. It can be deactivated, never deleted.
- A new restaurant starts with ready-made categories (ingredients, meat, bread, drinks, packaging, salaries, rent, utilities, transport, repairs, other). They are created only while no category exists, and can be renamed or deactivated. A category can also be created from inside the expense form.
- Expense: an active category, `Amount > 0` with at most 2 decimals, description up to 500, and the **day it was spent** (today or up to a year back, never in the future). Reports and the dashboard use that day.
- Expenses can be **edited** (category, amount, description, day) and **deleted**. A deleted expense disappears from every list, report and the dashboard, but stays in the database with who deleted it and when.
- The list can be filtered by text, category, author, amount range and date range (start inclusive, end exclusive). Pages hold up to 100 rows.

## Dashboard and reports

All periods are calculated in **Asia/Dushanbe** time and converted to a half-open UTC range `[start, end)`.

- **Dashboard periods:** today; this week (starting Monday); this month.
- **Report range:** `FromDate`–`ToDate`, both inclusive. `FromDate` must not be after `ToDate`, and there is no maximum length.

| Figure | Formula |
|---|---|
| Revenue | Sum of totals of **Completed** orders whose `CompletedAtUtc` is in the period. Reports sum the Succeeded payment amounts of those orders |
| Cost of goods | Sum of item unit cost × quantity for those orders |
| Gross profit | Revenue − cost of goods |
| Expenses | Sum of expenses recorded in the period |
| Net profit | Revenue − cost of goods − expenses |
| Average order value | Revenue ÷ completed orders (rounded to 2 decimals in reports) |
| Completion rate | Completed ÷ (completed + cancelled) × 100, using orders completed or cancelled in the period |
| Top products | Quantity and revenue per product, ordered by quantity and then revenue. Dashboard limit 1–50 (default 10), report limit 1–100 (default 10) |
| Revenue by category | Uses the product's **current** category, not the category at order time |
| Sales trend | Hourly buckets for today, daily buckets for week and month |
| Top products | Ranked by revenue, then quantity; each quantity is shown in the product's unit, because kilograms and pieces cannot be compared |
| Sold inside combos | The top products report lists the combo with its revenue, and separately how much of each product went out inside combos (no revenue, so nothing is counted twice) |

Paid orders that are never completed and cancelled orders are not revenue. A paid order that is later cancelled is shown only in the cancelled count.

The sales report also splits revenue by payment type: cash, non-cash, each non-cash provider set up in Settings, and pay later.

**Regular customers** (shown when Settings → "Show customer sales separately" is on, the default): walk-in revenue and orders; regular-customer revenue and orders, with the part bought on account; revenue per customer (top 50); and money customers paid towards their accounts in the period, by payment type. Customer payments are not revenue: the sale was counted when the order was completed.

## Settings

- A single settings record is created on first start: name "Restaurant", colours `#171717` / `#FACC15` / `#FFFFFF`, clock on, weather off.
- Update rules:
  - Name is required (max 150). Phone max 30. Address max 300.
  - Primary and accent colours use the format `#RRGGBB`.
  - A weather location (max 150) is required when weather is on.
  - A logo upload replaces the old logo.
- **Allow pay later** (off by default) and **Show customer sales separately** (on by default): see Regular customers and Dashboard and reports.
- **Non-cash payment types:** a comma-separated list (up to 10 names of 50 characters, for example "Alif, DC, Eskhata"). Each becomes a button at the till and a line in the sales report. Empty means a single "Non-cash" button.
- **Not supported:** changing the background colour or removing the logo.
- Weather is the only feature that uses the internet (open-meteo.com). It is off by default.

## Accounts and sign-in

- **First owner:**
  - Created once by Setup with `--seed-owner`, which reads the password from standard input (14–64 characters from `A–Z a–z 0–9 . _ ! @ % + -`).
  - Username `admin`, role **Admin**.
  - The API refuses to start with an empty employee table and no owner password.
- **Passwords:**
  - Stored with the ASP.NET Identity password hasher.
  - At least 8 characters for new accounts, password changes and resets.
  - A password change needs the current password, and the new password must differ from it.
- **Tokens:**
  - HS256 JWT with role and `token_version` claims. Admin and SystemAdmin tokens last 30 minutes; Cashier and Cook tokens last 12 hours. No clock skew is allowed.
  - Every request checks that the employee is still active and that the token version matches.
  - The version increases on password change, password reset, role change and deactivation, which immediately signs out all of that employee's sessions. After changing their own password, the user is asked to sign in again with it.
  - Realtime connections are checked only when they start.
- **Login:**
  - The username is case-sensitive and the account must be active.
  - A wrong username or password returns 401. Unknown usernames take as long as wrong passwords, so timing does not reveal which accounts exist.
  - 5 wrong passwords for one username within 5 minutes lock that account for 2 minutes (429 "Too many failed login attempts"). Other staff can still sign in: every tablet reaches the API through the same Docker address, so the limit is per account, not per device. A coarse limit of 60 login requests per minute for the whole restaurant guards against floods.
  - The response's `expiresAt` is the token's real expiry (30 minutes or 12 hours by role).
- **Owner password reset:** Manager's "Reset owner password" runs `--reset-owner`, which sets a new password for `admin`, reactivates it and signs out its sessions.
- **Role change:** only a SystemAdmin can change roles. Nobody can change their own role, and the last active SystemAdmin keeps the role.

## Errors and concurrency

- Error responses share one JSON shape (`statusCode`, `code`, `message`, `traceId`, optional `errors`).
- 400 validation errors name the field. Upload problems (size, type, content) and wrong current passwords are validation errors.
- 401 means not signed in or the session is no longer valid; the web app then signs out. 403 means the role may not do this.
- 409 covers business rules (for example, an order that is already cancelled), a duplicate name, and **concurrent edits**: orders and payments carry a row version (PostgreSQL `xmin`), so when a cashier and a cook change the same order at once, the second save is refused with "Someone else changed this record at the same time. Refresh and try again."
- Unexpected errors return 500 with a generic message. Their details are only in the API log.
- Cost prices (`unitCost`) are 0 for cashiers in order details, as on the product endpoints.

## Web app behaviour

- **Live updates** reconnect by themselves for as long as it takes (quick retries, then every 15 seconds). While they are down, the cashier, kitchen and hall screens show a red "reconnecting" badge, and the kitchen and hall screens also refresh every 30 seconds.
- The live connection is closed on login and logout, so a shared tablet never keeps the previous person's kitchen or cashier notifications.
- **Sign-in survives reloads and short outages:** only a 401 signs a device out. If the server is unreachable while a page reloads (for example during an update), the device keeps its session and retries every 5 seconds.
- Session length is measured from when the device received its token, so a wrong tablet clock does not sign staff out early.
- Two minutes before a session ends, a banner counts down and offers "Stay signed in", which gets a new token (`POST authentication/refresh`) without losing the page.
- **Cashier:**
  - Each "Create order" attempt carries an ID. If the answer is lost and the cashier taps again, the server returns the order already created instead of a second one.
  - The cart stays after "Create order". Changing it shows "Update order #N", which corrects the same order; payment waits until the order matches the cart.
  - The payment method can be changed until payment is confirmed. For cash, a change calculator offers quick buttons for the exact amount and common notes and shows the change in large digits.
  - "Clear cart" asks for confirmation; with an unpaid order on screen it also cancels that order (the server refuses if it was paid meanwhile). Logging out with an unpaid order asks for confirmation too.
  - Product buttons are blocked while an order is being created or paid.
  - If the answer to "Confirm payment" is lost, the app checks the order and continues when the payment did go through.
  - An order still awaiting payment (for example after the till was reloaded) can be paid from Order details.
- Requests time out after 15 seconds (photo uploads after 2 minutes), so a Wi-Fi dead spot shows an error that can be retried instead of hanging.
- Sound stays switched on after a reload; the first tap anywhere re-enables it (browsers require one), and a banner asks for that tap.
- Live notifications are sent even if the tablet that made the change drops off the Wi-Fi right after the save.
- Error messages show the real cause: the field that failed, a concurrent edit, no connection, too many login attempts, or a server fault.
- The restaurant name and logo on the login page, receipt and browser tab come from Settings. Nothing is hard-coded.
- Each device remembers its language. Photos up to 5 MB can be uploaded.
- After an update, devices load the new version on the next page load: the page is never cached, built files are cached permanently under unique names.

## Known gaps (audit 2026-12-31)

These rules are planned or under discussion, and not yet in the code:

1. Cancelling after payment records no refund, and reports show the collected money only as a cancelled order. Refunds are planned for v2.
2. There is no screen to create a SystemAdmin. A SystemAdmin page is planned.
3. Revenue counts only completed orders. A paid order that is never completed is not revenue.
4. Realtime connections are checked only when they start, so a deactivated cook keeps receiving kitchen events until they disconnect.
5. Free ("on the house") orders and discounts are not supported yet (planned with cash shifts).
