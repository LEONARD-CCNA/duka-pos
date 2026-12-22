using System.Net;
using System.Text.RegularExpressions;
using DukaPos.Core;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace DukaPos.Tests;

/// <summary>The real web app, in memory, with its own database, driven like a browser.</summary>
public sealed partial class WebTests : IDisposable
{
    private static readonly string FlourCode = Barcodes.WithCheckDigit("200000000000");
    private readonly string dbPath = Path.Combine(Path.GetTempPath(), $"duka-web-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> factory;

    public WebTests()
    {
        factory = Factory(demo: true);
    }

    private WebApplicationFactory<Program> Factory(bool demo) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("Database", dbPath);
        b.UseSetting("Demo", demo ? "true" : "false");
        b.UseEnvironment("Production");
    });

    public void Dispose()
    {
        factory.Dispose();
        SqliteConnection.ClearAllPools();
        foreach (string f in new[] { dbPath, dbPath + "-wal", dbPath + "-shm" })
        {
            File.Delete(f);
        }
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();

    private static HttpClient Browser(WebApplicationFactory<Program> f) =>
        f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> Post(HttpClient client, string pageUrl, string postUrl, params (string, string)[] fields)
    {
        string page = await client.GetStringAsync(pageUrl);
        string token = TokenPattern().Match(page).Groups[1].Value;
        var form = new List<KeyValuePair<string, string>> { new("__RequestVerificationToken", token) };
        form.AddRange(fields.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2)));
        return await client.PostAsync(postUrl, new FormUrlEncodedContent(form));
    }

    private async Task<HttpClient> SignedIn(string name, string pin)
    {
        HttpClient client = Browser(factory);
        HttpResponseMessage r = await Post(client, "/Login", "/Login", ("Name", name), ("Pin", pin));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return client;
    }

    [Fact]
    public async Task A_new_install_starts_with_setting_up_a_manager()
    {
        using WebApplicationFactory<Program> fresh = Factory(demo: false);
        HttpClient client = Browser(fresh);
        Assert.Equal("/Setup", (await client.GetAsync("/Login")).Headers.Location?.OriginalString);
        HttpResponseMessage weak = await Post(client, "/Setup", "/Setup", ("Name", "Wanjiru"), ("Pin", "1234"));
        Assert.Contains("run of digits", await weak.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        HttpResponseMessage ok = await Post(client, "/Setup", "/Setup", ("Name", "Wanjiru"), ("Pin", "4826"));
        Assert.Equal("/Products", ok.Headers.Location?.OriginalString);
        Assert.Contains("Welcome, Wanjiru", await client.GetStringAsync("/Products"), StringComparison.Ordinal);
        Assert.Equal("/Login", (await Browser(fresh).GetAsync("/Setup")).Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Pages_need_signing_in()
    {
        HttpResponseMessage r = await Browser(factory).GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("http://localhost/Login?ReturnUrl=%2F", r.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_pin_is_shown_on_the_page()
    {
        HttpResponseMessage r = await Post(Browser(factory), "/Login", "/Login", ("Name", "Brian"), ("Pin", "9999"));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("That name and PIN don&#x27;t match.", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cashier_sells_and_gets_a_receipt()
    {
        HttpClient brian = await SignedIn("Brian", Demo.CashierPin);
        HttpResponseMessage scan = await Post(brian, "/", "/?handler=Scan", ("Barcode", FlourCode), ("Quantity", "2"));
        Assert.Equal(HttpStatusCode.Redirect, scan.StatusCode);
        string till = await brian.GetStringAsync("/");
        Assert.Contains("Maize flour 2kg", till, StringComparison.Ordinal);
        Assert.Contains("KES 420.00", till, StringComparison.Ordinal);

        HttpResponseMessage pay = await Post(brian, "/", "/?handler=Pay", ("Cash", "500"), ("Mpesa", ""), ("MpesaCode", ""));
        Assert.Equal("/Receipt?number=2026-000001", pay.Headers.Location?.OriginalString);
        string receipt = await brian.GetStringAsync("/Receipt?number=2026-000001");
        Assert.Contains("Give KES 80.00 change.", receipt, StringComparison.Ordinal);
        Assert.Contains("TOTAL                         KES 420.00", receipt, StringComparison.Ordinal);
        Assert.DoesNotContain("Refund this sale", receipt, StringComparison.Ordinal);
        Assert.Contains("2026-000001", await brian.GetStringAsync("/Sales"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Till_mistakes_come_back_as_messages()
    {
        HttpClient brian = await SignedIn("Brian", Demo.CashierPin);
        HttpResponseMessage r = await Post(brian, "/", "/?handler=Scan", ("Barcode", "424242"), ("Quantity", "1"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Contains("No product has barcode 424242.", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await Post(brian, "/", "/?handler=Scan", ("Barcode", FlourCode), ("Quantity", "1"));
        HttpResponseMessage pay = await Post(brian, "/", "/?handler=Pay", ("Cash", "abc"), ("Mpesa", ""), ("MpesaCode", ""));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, pay.StatusCode);
    }

    [Fact]
    public async Task Cashiers_cannot_reach_manager_pages_or_refund()
    {
        HttpClient brian = await SignedIn("Brian", Demo.CashierPin);
        foreach (string page in new[] { "/Report", "/Staff", "/Audit", "/Backup" })
        {
            HttpResponseMessage r = await brian.GetAsync(page);
            Assert.StartsWith("http://localhost/Denied", r.Headers.Location!.ToString(), StringComparison.Ordinal);
        }

        await Post(brian, "/", "/?handler=Scan", ("Barcode", FlourCode), ("Quantity", "1"));
        await Post(brian, "/", "/?handler=Pay", ("Cash", "210"), ("Mpesa", ""), ("MpesaCode", ""));
        HttpResponseMessage refund = await Post(brian, "/Receipt?number=2026-000001", "/Receipt?handler=Refund",
            ("number", "2026-000001"), ("Reason", "trying"));
        Assert.NotEqual(HttpStatusCode.OK, refund.StatusCode);
        Store store = factory.Services.GetRequiredService<Store>();
        Assert.Equal(SaleStatus.Completed, store.FindSale("2026-000001")!.Status);
    }

    [Fact]
    public async Task A_manager_refunds_and_sees_it_in_the_day_report()
    {
        HttpClient brian = await SignedIn("Brian", Demo.CashierPin);
        await Post(brian, "/", "/?handler=Scan", ("Barcode", FlourCode), ("Quantity", "1"));
        await Post(brian, "/", "/?handler=Pay", ("Cash", "210"), ("Mpesa", ""), ("MpesaCode", ""));

        HttpClient amani = await SignedIn("Amani", Demo.ManagerPin);
        HttpResponseMessage refund = await Post(amani, "/Receipt?number=2026-000001", "/Receipt?handler=Refund",
            ("number", "2026-000001"), ("Reason", "flour was damp"));
        Assert.Equal(HttpStatusCode.Redirect, refund.StatusCode);
        Assert.Contains("REFUNDED", await amani.GetStringAsync("/Receipt?number=2026-000001"), StringComparison.Ordinal);
        string report = await amani.GetStringAsync("/Report");
        Assert.Contains("Cash that should be in the drawer", report, StringComparison.Ordinal);
        Assert.Contains("flour was damp", await amani.GetStringAsync("/Audit"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_manager_adds_a_product()
    {
        HttpClient amani = await SignedIn("Amani", Demo.ManagerPin);
        HttpResponseMessage r = await Post(amani, "/Products", "/Products?handler=Add",
            ("Barcode", "501"), ("Name", "Charcoal, small tin"), ("Price", "150"), ("Vat", "Exempt"), ("Stock", "12"), ("Reorder", "4"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(12, factory.Services.GetRequiredService<Store>().FindByBarcode("501")!.Stock);
    }

    [Fact]
    public async Task A_manager_downloads_a_backup()
    {
        HttpClient amani = await SignedIn("Amani", Demo.ManagerPin);
        HttpResponseMessage r = await Post(amani, "/Backup", "/Backup");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.StartsWith("duka-", r.Content.Headers.ContentDisposition!.FileName!.Trim('"'), StringComparison.Ordinal);
        byte[] file = await r.Content.ReadAsByteArrayAsync();
        Assert.Equal("SQLite format 3", System.Text.Encoding.ASCII.GetString(file, 0, 15));
    }

    [Fact]
    public async Task Posts_without_the_form_token_are_rejected()
    {
        HttpClient brian = await SignedIn("Brian", Demo.CashierPin);
        HttpResponseMessage r = await brian.PostAsync("/?handler=Scan",
            new FormUrlEncodedContent([new("Barcode", FlourCode), new("Quantity", "1")]));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Pages_carry_security_headers()
    {
        HttpResponseMessage r = await Browser(factory).GetAsync("/Login");
        Assert.Contains("frame-ancestors 'none'", r.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
    }
}
