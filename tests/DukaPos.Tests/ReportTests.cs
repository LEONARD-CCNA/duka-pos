using DukaPos.Core;

namespace DukaPos.Tests;

public sealed class ReportTests : IDisposable
{
    private readonly TestShop shop = new();

    public void Dispose() => shop.Dispose();

    private Store S => shop.Store;

    private Sale Sell(User who, Store.Tender tender, params (string Code, int Qty)[] items)
    {
        foreach ((string code, int qty) in items)
        {
            S.Scan(who, code, qty);
        }

        return S.Pay(who, tender);
    }

    [Fact]
    public void The_day_report_adds_up()
    {
        Sell(shop.Cashier, new Store.Tender(1000, 0, null), (TestShop.Flour, 2), (TestShop.Oil, 1)); // 800 cash
        Sell(shop.Cashier, new Store.Tender(0, 380, "AAAAAAAAA1"), (TestShop.Oil, 1));             // 380 M-Pesa
        Sell(shop.Manager, new Store.Tender(100, 30, "AAAAAAAAA2"), (TestShop.Milk, 2));           // 100 cash, 30 M-Pesa

        Store.DayReport r = S.Day(new DateOnly(2026, 12, 19));
        Assert.Equal(3, r.SalesCount);
        Assert.Equal(6, r.ItemsSold);
        Assert.Equal(1310m, r.Gross);
        Assert.Equal(900m, r.Cash);
        Assert.Equal(410m, r.Mpesa);
        Assert.Equal(r.Gross, r.Cash + r.Mpesa);
        Assert.Equal([("Amani", 1, 130m), ("Brian", 2, 1180m)], r.ByCashier);
        Assert.Equal(("Cooking oil 1L", 2, 760m), r.TopProducts[0]);

        Assert.Equal([VatClass.Standard, VatClass.ZeroRated, VatClass.Exempt], r.Vat.Select(v => v.Vat));
        VatLine standard = r.Vat[0];
        Assert.Equal(760m, standard.Gross);
        Assert.Equal(52.41m * 2, standard.VatAmount); // Two receipts with 52.41 each, matching to the cent.
        Assert.Equal(0m, r.Vat[1].VatAmount);
    }

    [Fact]
    public void Days_follow_Nairobi_time_not_UTC()
    {
        shop.Time.UtcNow = new DateTimeOffset(2026, 12, 19, 21, 30, 0, TimeSpan.Zero); // 00:30 on the 20th in Nairobi.
        Sell(shop.Cashier, new Store.Tender(210, 0, null), (TestShop.Flour, 1));
        Assert.Equal(0, S.Day(new DateOnly(2026, 12, 19)).SalesCount);
        Assert.Equal(1, S.Day(new DateOnly(2026, 12, 20)).SalesCount);
        Assert.Single(S.SalesOn(new DateOnly(2026, 12, 20)));
    }

    [Fact]
    public void Refunds_count_on_the_day_they_are_given_and_come_out_of_cash()
    {
        string number = Sell(shop.Cashier, new Store.Tender(0, 380, "AAAAAAAAA3"), (TestShop.Oil, 1)).Number!;
        Sell(shop.Cashier, new Store.Tender(500, 0, null), (TestShop.Flour, 2));
        shop.Time.Advance(TimeSpan.FromDays(1));
        S.Refund(shop.Manager, number, "wrong item");

        Store.DayReport yesterday = S.Day(new DateOnly(2026, 12, 19));
        Assert.Equal(0, yesterday.RefundCount);
        Store.DayReport today = S.Day(new DateOnly(2026, 12, 20));
        Assert.Equal(1, today.RefundCount);
        Assert.Equal(380m, today.Refunds);
        Assert.Equal(-380m, today.CashExpected);
        Assert.Equal(SaleStatus.Refunded, S.SalesOn(new DateOnly(2026, 12, 19)).Single(s => s.Number == number).Status);
    }
}
