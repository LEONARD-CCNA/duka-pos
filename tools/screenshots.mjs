// Takes the README's screenshots from the running demo shop.
// Run by .github/workflows/screenshots.yml against `dotnet DukaPos.Web.dll` with Demo=true.
import { chromium } from "playwright";
import { mkdir } from "node:fs/promises";

const base = process.env.BASE_URL ?? "http://127.0.0.1:5080";
const out = "docs/screenshots";
await mkdir(out, { recursive: true });

// The demo products' barcodes: 20000000000 + index, with an EAN-13 check digit.
function barcode(i) {
  const digits = `2000000000${String(i).padStart(2, "0")}`;
  const sum = [...digits].reduce((s, d, k) => s + Number(d) * (k % 2 ? 3 : 1), 0);
  return digits + ((10 - (sum % 10)) % 10);
}

const browser = await chromium.launch();

// Stop if the stylesheet didn't load, rather than saving screenshots of an unstyled page.
async function assertStyled(page) {
  const styled = await page.evaluate(() => [...document.styleSheets].some((s) => s.cssRules.length > 0));
  if (!styled) throw new Error(`No stylesheet loaded on ${page.url()}`);
}

async function signIn(name, pin) {
  const page = await browser.newPage({ viewport: { width: 1100, height: 825 }, deviceScaleFactor: 2 });
  await page.goto(`${base}/Login`);
  await page.fill('input[name="Name"]', name);
  await page.fill('input[name="Pin"]', pin);
  await Promise.all([page.waitForURL(`${base}/`), page.click('button[type="submit"]')]);
  return page;
}

async function scan(page, index, quantity = 1) {
  await page.fill("#barcode", barcode(index));
  await page.fill('form.scan input[name="Quantity"]', String(quantity));
  await Promise.all([page.waitForLoadState("load"), page.press("#barcode", "Enter")]);
}

// A cashier rings up a sale.
const till = await signIn("Brian", "1357");
await scan(till, 0);        // maize flour
await scan(till, 1);        // cooking oil
await scan(till, 3);        // sugar
await scan(till, 2, 2);     // two loaves
await scan(till, 4, 3);     // three packets of milk
await till.fill('input[name="Mpesa"]', "500");
await till.fill('input[name="MpesaCode"]', "TLK3Q9XB2M");
await till.fill('input[name="Cash"]', "700");   // basket is KES 1,105: 500 by M-Pesa, 700 cash, 95 change
await assertStyled(till);
await till.screenshot({ path: `${out}/till.png` });

await Promise.all([till.waitForURL(/Receipt/), till.click("button.primary")]);
await till.screenshot({ path: `${out}/receipt.png`, fullPage: true });

// A second sale, so the day report has more than one line.
await till.goto(`${base}/`);
await scan(till, 6);        // rice
await scan(till, 8);        // eggs
await till.fill('input[name="Cash"]', "1000");
await Promise.all([till.waitForURL(/Receipt/), till.click("button.primary")]);

// A manager's view.
const office = await signIn("Amani", "2468");
await office.goto(`${base}/Products`);
await office.screenshot({ path: `${out}/products.png` });
await office.goto(`${base}/Report`);
await office.screenshot({ path: `${out}/report.png`, fullPage: true });

await browser.close();
console.log("Saved till, receipt, products and report screenshots.");
