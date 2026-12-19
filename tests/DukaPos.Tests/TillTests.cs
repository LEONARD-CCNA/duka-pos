using DukaPos.Core;

namespace DukaPos.Tests;

public sealed class TillTests : IDisposable
{
    private readonly TestShop shop = new();

    public void Dispose() => shop.Dispose();

    private Store S => shop.Store;

    private User Brian => shop.Cashier;

    [Fact]
    public void Scanning_adds_items_and_scanning_again_adds_one_more()
    {
        S.Scan(Brian, TestShop.Flour);
        S.Scan(Brian, TestShop.Oil, 2);
        Sale sale = S.Scan(Brian, TestShop.Flour);
        Assert.Equal([2, 2], sale.Lines.Select(l => l.Quantity));
        Assert.Equal(2 * 210m + 2 * 380m, sale.Total);
        Assert.Equal(4, sale.ItemCount);
    }

    [Fact]
    public void The_open_sale_survives_between_requests()
    {
        long id = S.Scan(Brian, TestShop.Flour).Id;
        Assert.Equal(id, S.OpenSale(Brian).Id);
        Assert.NotEqual(id, S.OpenSale(shop.Manager).Id); // Each cashier has their own.
    }

    [Fact]
    public void Unknown_barcodes_and_missing_stock_are_explained()
    {
        Assert.Equal("No product has barcode 999.", Assert.Throws<PosException>(() => S.Scan(Brian, "999")).Message);
        S.Scan(Brian, TestShop.Milk, 2);
        Assert.Equal("Only 2 Fresh milk 500ml left in stock.", Assert.Throws<PosException>(() => S.Scan(Brian, TestShop.Milk)).Message);
        Assert.Throws<PosException>(() => S.Scan(Brian, TestShop.Oil, 0));
    }

    [Fact]
    public void Quantity_can_be_changed_or_set_to_zero_to_remove()
    {
        S.Scan(Brian, TestShop.Flour);
        S.Scan(Brian, TestShop.Oil);
        Assert.Equal(5, S.SetQuantity(Brian, shop.FlourId, 5).Lines[0].Quantity);
        Sale sale = S.SetQuantity(Brian, shop.FlourId, 0);
        Assert.Equal(["Cooking oil 1L"], sale.Lines.Select(l => l.Name));
    }

    [Fact]
    public void The_price_is_fixed_when_the_item_is_scanned()
    {
        S.Scan(Brian, TestShop.Oil);
        S.ChangePrice(shop.Manager, shop.OilId, 400m);
        Assert.Equal(380m, S.OpenSale(Brian).Total);
        Assert.Equal(380m, S.Scan(Brian, TestShop.Oil).Lines[0].UnitPrice);
    }

    [Fact]
    public void Cash_payment_gives_change_and_takes_stock()
    {
        S.Scan(Brian, TestShop.Flour, 2);
        S.Scan(Brian, TestShop.Oil);
        Sale sale = S.Pay(Brian, new Store.Tender(1000m, 0, null));
        Assert.Equal(SaleStatus.Completed, sale.Status);
        Assert.Equal("2026-000001", sale.Number);
        Assert.Equal(1000m, sale.CashTendered);
        Assert.Equal(200m, sale.Change);
        Assert.Equal(new Payment(PaymentMethod.Cash, 800m, null), Assert.Single(sale.Payments));
        Assert.Equal(18, shop.StockOf(shop.FlourId));
        Assert.Equal(9, shop.StockOf(shop.OilId));
        Assert.Equal("sale", S.StockHistory(shop.OilId)[0].Reason);
        Assert.Equal("2026-000001", S.StockHistory(shop.OilId)[0].Sale);
        Assert.Empty(S.OpenSale(Brian).Lines); // The next customer starts fresh.
    }

    [Fact]
    public void Mpesa_and_cash_can_be_split()
    {
        S.Scan(Brian, TestShop.Oil, 2);
        Sale sale = S.Pay(Brian, new Store.Tender(500m, 300m, "tlk3q9xb2m"));
        Assert.Equal(40m, sale.Change);
        Assert.Equal(
            [new Payment(PaymentMethod.Cash, 460m, null), new Payment(PaymentMethod.Mpesa, 300m, "TLK3Q9XB2M")],
            sale.Payments);
    }

    [Fact]
    public void Mpesa_alone_for_the_exact_amount()
    {
        S.Scan(Brian, TestShop.Oil);
        Sale sale = S.Pay(Brian, new Store.Tender(0, 380m, "QWE1RTY2UI"));
        Assert.Equal(0m, sale.Change);
        Assert.Equal(PaymentMethod.Mpesa, Assert.Single(sale.Payments).Method);
    }

    [Fact]
    public void Payments_are_checked_before_anything_changes()
    {
        Assert.Equal("There's nothing in this sale yet.", Assert.Throws<PosException>(() => S.Pay(Brian, new Store.Tender(100, 0, null))).Message);
        S.Scan(Brian, TestShop.Oil);
        Assert.Equal("That's KES 80.00 short of the total.", Assert.Throws<PosException>(() => S.Pay(Brian, new Store.Tender(300, 0, null))).Message);
        Assert.Contains("Change can only be given in cash", Assert.Throws<PosException>(() => S.Pay(Brian, new Store.Tender(0, 500, "QWE1RTY2UI"))).Message, StringComparison.Ordinal);
        Assert.Contains("10-character M-Pesa code", Assert.Throws<PosException>(() => S.Pay(Brian, new Store.Tender(0, 380, "SHORT"))).Message, StringComparison.Ordinal);
        Assert.Throws<PosException>(() => S.Pay(Brian, new Store.Tender(-1, 400, "QWE1RTY2UI")));
        Assert.Equal(10, shop.StockOf(shop.OilId));
        Assert.Equal(SaleStatus.Open, S.OpenSale(Brian).Status);
    }

    [Fact]
    public void An_mpesa_code_can_only_pay_once()
    {
        S.Scan(Brian, TestShop.Oil);
        S.Pay(Brian, new Store.Tender(0, 380, "QWE1RTY2UI"));
        S.Scan(Brian, TestShop.Oil);
        var e = Assert.Throws<PosException>(() => S.Pay(Brian, new Store.Tender(0, 380, "qwe1rty2ui")));
        Assert.Equal("M-Pesa code QWE1RTY2UI has already paid for another sale.", e.Message);
    }

    [Fact]
    public void Stock_is_checked_again_at_payment()
    {
        S.Scan(Brian, TestShop.Milk, 2);
        S.Scan(shop.Manager, TestShop.Milk, 1);
        S.Pay(shop.Manager, new Store.Tender(100, 0, null)); // The manager sells one first.
        var e = Assert.Throws<PosException>(() => S.Pay(Brian, new Store.Tender(200, 0, null)));
        Assert.Contains("Only 1 Fresh milk 500ml left", e.Message, StringComparison.Ordinal);
        Assert.Equal(1, shop.StockOf(shop.MilkId));
    }

    [Fact]
    public void Sale_numbers_have_no_gaps_and_restart_each_year()
    {
        for (int i = 0; i < 3; i++)
        {
            S.Scan(Brian, TestShop.Flour);
            Assert.Equal($"2026-00000{i + 1}", S.Pay(Brian, new Store.Tender(210, 0, null)).Number);
        }

        S.Scan(Brian, TestShop.Flour);
        Assert.Throws<PosException>(() => S.Pay(Brian, new Store.Tender(1, 0, null))); // A failed payment uses no number.
        shop.Time.UtcNow = new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.Zero); // Midnight in Nairobi.
        Assert.Equal("2027-000001", S.Pay(Brian, new Store.Tender(210, 0, null)).Number);
    }

    [Fact]
    public void Clearing_a_sale_is_audited()
    {
        S.Scan(Brian, TestShop.Oil, 3);
        Assert.Empty(S.VoidSale(Brian).Lines);
        Store.AuditEntry e = S.AuditLog().First();
        Assert.Equal("sale.void", e.Action);
        Assert.Equal("3 item(s) worth KES 1,140.00 cleared", e.Detail);
        Assert.Equal("Brian", e.User);
    }

    [Fact]
    public void Refunds_need_a_manager_and_a_reason_and_restock()
    {
        S.Scan(Brian, TestShop.Oil, 2);
        string number = S.Pay(Brian, new Store.Tender(760, 0, null)).Number!;
        Assert.Throws<PosException>(() => S.Refund(Brian, number, "customer changed mind"));
        Assert.Throws<PosException>(() => S.Refund(shop.Manager, number, "  "));
        Sale refunded = S.Refund(shop.Manager, number, "bottle leaking");
        Assert.Equal(SaleStatus.Refunded, refunded.Status);
        Assert.Equal("bottle leaking", refunded.RefundReason);
        Assert.Equal(10, shop.StockOf(shop.OilId));
        Assert.Contains("already refunded", Assert.Throws<PosException>(() => S.Refund(shop.Manager, number, "again")).Message, StringComparison.Ordinal);
        Assert.Throws<PosException>(() => S.Refund(shop.Manager, "2026-999999", "no such sale"));
    }
}
