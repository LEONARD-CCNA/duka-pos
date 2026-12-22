# Duka POS

A point-of-sale system for a small Kenyan shop, in C# and ASP.NET Core. Cashiers scan items and take cash, M-Pesa or both; the stock goes down, VAT is worked out, and a receipt prints on an 80mm thermal printer. Managers add products, receive deliveries, give refunds, and cash up with an end-of-day report. Everything is kept in one SQLite file on the shop's own computer.

Built for KCA University's Advanced Application Programming unit: a layered .NET application with the business rules in their own library, a web interface on top, and 88 automated tests over both.

```text
             DUKA LA AMANI
     Thika Road, Roysambu, Nairobi
----------------------------------------
Sale 2026-000001        20/12/2026 01:41
Served by Brian
----------------------------------------
Maize flour 2kg
  1 x 210.00                    210.00 Z
Cooking oil 1L
  1 x 380.00                    380.00 A
Sugar 1kg
  1 x 190.00                    190.00 A
Fresh milk 500ml
  1 x 65.00                      65.00 E
----------------------------------------
TOTAL                         KES 845.00
4 items
M-Pesa TLK3Q9XB2M                 500.00
Cash                              500.00
Change                            155.00
----------------------------------------
A 16% on 570.00                VAT 78.62
Z 0% on 210.00                  VAT 0.00
E exempt on 65.00               VAT 0.00
----------------------------------------
          Asante kwa kununua!
```

That receipt came from the running app, for a sale paid partly by M-Pesa and partly in cash.

![The till: five items in the basket, KES 1,105.00 to pay, with KES 700 cash and KES 500 by M-Pesa entered](docs/screenshots/till.png)

More in [docs/screenshots](docs/screenshots): the receipt, the products page and the end-of-day report, all taken from the running demo shop by [a workflow](.github/workflows/screenshots.yml) that rings up two sales in a real browser.

## Try it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/DukaPos.Web --launch-profile demo
```

Open http://localhost:5080 and sign in as **Brian** (cashier, PIN 1357) or **Amani** (manager, PIN 2468). The demo profile fills a separate `demo.db` with sample products; their barcodes are on the Products page. Type one into the till's barcode box and press Enter, as a scanner would.

For a real shop, run it without the demo profile. The first visit asks for the first manager's name and PIN; the manager then adds products and staff.

```bash
dotnet publish src/DukaPos.Web -c Release -o duka
cd duka && ASPNETCORE_URLS=http://0.0.0.0:5080 dotnet DukaPos.Web.dll
```

Set the shop's name, address, KRA PIN and phone for the receipt in `appsettings.json`. Any device on the shop's network, such as a till PC or a tablet, can then use it in a browser.

## What it does

**At the till**
- Scan or type a barcode; scan again for one more, or change the quantity. Each cashier has their own open sale, which survives a refresh, a closed tab or a crash.
- The price is fixed when an item is scanned, so a price change halfway through a sale doesn't surprise the customer.
- Pay in cash, by M-Pesa, or split between them. Change is worked out and only ever given in cash, so M-Pesa can't be more than the total.
- M-Pesa codes are checked for the right format, and each code can pay for only one sale, which stops one confirmation SMS being shown twice.
- Stock is checked when an item is scanned and again at payment, in case another till sold the last one in between.
- Sale numbers run 2026-000001, 2026-000002 and so on with no gaps, starting again each year.

**For managers**
- Products with barcodes (manufacturer barcodes are checked against their check digit), VAT-inclusive prices, VAT class and a reorder level. Low-stock items are flagged.
- Deliveries add stock; stock counts set it to what's on the shelf and record why it differed. Every change to stock is kept, so the history always adds up to the current figure.
- Full refunds with a reason: the items go back into stock and the receipt is marked refunded.
- An end-of-day report: number of sales, takings, cash that should be in the drawer after refunds, M-Pesa received, VAT by class, takings by cashier and the best sellers.
- A backup of everything in one file, made while the tills keep selling. Copying the database file by hand can miss the latest sales, which SQLite keeps in a separate log until it folds them in.
- An audit log of price changes, refunds, cleared sales, stock corrections, new staff and lockouts.

## VAT

Shelf prices in Kenya include VAT, so VAT is taken out of the price rather than added: a standard-rated item at KES 116 contains KES 16 of VAT. Each product is standard-rated (16%), zero-rated or exempt. The day report adds up the VAT from each receipt, so it agrees with the receipts to the cent.

This is not a KRA eTIMS invoicing system. A business registered for VAT also has to issue electronic tax invoices through eTIMS.

## How it's built

```text
src/DukaPos.Core     the shop's rules: Store (staff, catalogue, till, refunds, reports), Receipt, Money,
                     Pins, Barcodes, Mpesa, and the SQLite schema. No web code at all.
src/DukaPos.Web      ASP.NET Core Razor Pages on top of Core: sign-in, till, receipts, products, reports.
tests/DukaPos.Tests  xUnit tests for Core, and tests that drive the real web app in memory.
```

- **The rules live in one place.** Every operation goes through `Store`, which takes the signed-in user and checks they're allowed: a cashier can't refund or change prices even if a page forgets to hide the button. Each operation is one database transaction, so a sale is either completely paid, numbered and taken off stock, or none of those.
- **Money is never a floating-point number.** It's `decimal` in C# and whole cents in the database, rounded half away from zero.
- **Time is injected.** The store takes a `TimeProvider`, so the tests can set the clock to 00:30 in Nairobi and check that the sale lands on the right day, or jump to New Year to check sale numbers restart.
- **The page after a form post is a redirect**, so refreshing the till never scans an item twice or takes a payment again.

## Security

- Staff sign in with a name and a 4 to 6 digit PIN. Guessable PINs such as 0000 and 1234 are refused. PINs are stored only as salted PBKDF2-SHA256 hashes.
- Five wrong PINs lock the account for five minutes, so nobody can try all 10,000 four-digit PINs. A wrong PIN and an unknown name get the same message.
- Sign-in cookies are HTTP-only and same-site strict, and every click checks the signed-in person against the staff list.
- Every form carries an anti-forgery token, every value goes into SQL as a parameter, and pages send a strict Content-Security-Policy.

Run it on the shop's own network. To reach it from outside, put it behind HTTPS.

## Tests

```bash
dotnet test
```

88 tests. The Core tests use a real SQLite database in a temporary file and a clock the tests control. They cover PIN rules and lockout, barcode check digits, VAT arithmetic, scanning, quantities, stock checks, cash, M-Pesa and split payments, change, reused M-Pesa codes, sale numbering, refunds, the day report across midnight, and the receipt's layout. The web tests start the whole app in memory and use it like a browser: first-time setup, signing in, selling and printing a receipt, error messages, a cashier being kept out of manager pages, a manager refunding, and forms without the anti-forgery token being refused.

The build treats every compiler and analyser warning as an error. GitHub Actions builds and tests on Linux and Windows, then publishes the app, starts it and signs in.

## Licence

MIT
