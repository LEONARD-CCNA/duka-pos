using DukaPos.Core;

namespace DukaPos.Tests;

public sealed class ReceiptTests : IDisposable
{
    private readonly TestShop shop = new();

    public void Dispose() => shop.Dispose();

    private Sale SplitSale()
    {
        shop.Store.Scan(shop.Cashier, TestShop.Flour, 2);
        shop.Store.Scan(shop.Cashier, TestShop.Oil);
        shop.Store.Scan(shop.Cashier, TestShop.Milk);
        return shop.Store.Pay(shop.Cashier, new Store.Tender(500, 500, "TLK3Q9XB2M"));
    }

    [Fact]
    public void Every_line_fits_a_thermal_printer()
    {
        string text = Receipt.Render(SplitSale(), ShopInfo.Demo with { KraPin = "P051234567Z", Phone = "0712 345 678" });
        Assert.All(text.Split('\n'), line => Assert.True(line.Length <= Receipt.Width, $"Too wide: '{line}'"));
    }

    [Fact]
    public void Shows_items_totals_payments_and_vat()
    {
        string text = Receipt.Render(SplitSale(), ShopInfo.Demo);
        string[] lines = text.Split('\n');
        Assert.Contains("Sale 2026-000001        19/12/2026 09:00", lines);
        Assert.Contains("Served by Brian", lines);
        Assert.Contains("  2 x 210.00                    420.00 Z", lines);
        Assert.Contains("TOTAL                         KES 865.00", lines);
        Assert.Contains("M-Pesa TLK3Q9XB2M                 500.00", lines);
        Assert.Contains("Cash                              500.00", lines);
        Assert.Contains("Change                            135.00", lines);
        Assert.Contains("A 16% on 380.00                VAT 52.41", lines);
        Assert.Contains("E exempt on 65.00               VAT 0.00", lines);
        Assert.Contains("Asante kwa kununua!", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Long_names_are_cut_to_fit()
    {
        shop.Store.AddProduct(shop.Manager, "777", "A very long product name that goes on and on past the edge", 10, VatClass.Standard, 5, 0);
        shop.Store.Scan(shop.Cashier, "777");
        string text = Receipt.Render(shop.Store.Pay(shop.Cashier, new Store.Tender(10, 0, null)), ShopInfo.Demo);
        Assert.Contains("A very long product name that goes on a~", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Refunded_sales_say_so()
    {
        Sale sale = SplitSale();
        shop.Store.Refund(shop.Manager, sale.Number!, "damaged");
        string text = Receipt.Render(shop.Store.FindSale(sale.Number!)!, ShopInfo.Demo);
        Assert.Contains("*** REFUNDED ***", text, StringComparison.Ordinal);
    }
}
