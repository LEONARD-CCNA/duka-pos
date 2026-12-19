using DukaPos.Core;

namespace DukaPos.Tests;

public sealed class CatalogTests : IDisposable
{
    private readonly TestShop shop = new();

    public void Dispose() => shop.Dispose();

    [Fact]
    public void Opening_stock_is_counted_once_and_recorded()
    {
        Assert.Equal(20, shop.StockOf(shop.FlourId));
        Store.StockMove move = Assert.Single(shop.Store.StockHistory(shop.FlourId));
        Assert.Equal(20, move.Change);
        Assert.Equal("opening stock", move.Reason);
    }

    [Theory]
    [InlineData("5000112637923", "Soap", "100", "last digit")]
    [InlineData("2000000000015", "Soap", "100", "already in use")]
    [InlineData("101", "S", "100", "2 to 60")]
    [InlineData("101", "Soap", "0", "more than 0")]
    [InlineData("101", "Soap", "10.555", "more than 0")]
    public void Bad_products_are_refused(string barcode, string name, string price, string because)
    {
        var e = Assert.Throws<PosException>(() =>
            shop.Store.AddProduct(shop.Manager, barcode, name, decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture), VatClass.Standard, 0, 0));
        Assert.Contains(because, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Cashiers_cannot_change_the_catalogue()
    {
        Assert.Throws<PosException>(() => shop.Store.AddProduct(shop.Cashier, "101", "Soap", 100, VatClass.Standard, 0, 0));
        Assert.Throws<PosException>(() => shop.Store.ChangePrice(shop.Cashier, shop.OilId, 1));
        Assert.Throws<PosException>(() => shop.Store.ReceiveStock(shop.Cashier, shop.OilId, 5, null));
        Assert.Throws<PosException>(() => shop.Store.CountStock(shop.Cashier, shop.OilId, 50, "count"));
    }

    [Fact]
    public void Price_changes_are_audited()
    {
        shop.Store.ChangePrice(shop.Manager, shop.OilId, 395m);
        Assert.Equal(395m, shop.Store.FindProduct(shop.OilId)!.Price);
        Store.AuditEntry entry = shop.Store.AuditLog().First();
        Assert.Equal("product.price", entry.Action);
        Assert.Equal("Cooking oil 1L: KES 380.00 to KES 395.00", entry.Detail);
        Assert.Equal("Amani", entry.User);
    }

    [Fact]
    public void Deliveries_and_counts_move_stock_with_a_reason()
    {
        shop.Store.ReceiveStock(shop.Manager, shop.OilId, 12, "Bidco invoice 7781");
        shop.Store.CountStock(shop.Manager, shop.OilId, 20, "two bottles broken");
        Assert.Equal(20, shop.StockOf(shop.OilId));
        IReadOnlyList<Store.StockMove> history = shop.Store.StockHistory(shop.OilId);
        Assert.Equal([-2, 12, 10], history.Select(m => m.Change));
        Assert.Equal("count: two bottles broken", history[0].Reason);
        Assert.Equal("delivery: Bidco invoice 7781", history[1].Reason);
        Assert.Equal(history.Sum(m => m.Change), shop.StockOf(shop.OilId)); // The history always adds up.
        Assert.Throws<PosException>(() => shop.Store.CountStock(shop.Manager, shop.OilId, 5, " "));
        Assert.Throws<PosException>(() => shop.Store.ReceiveStock(shop.Manager, shop.OilId, 0, null));
    }

    [Fact]
    public void Low_stock_lists_items_at_or_below_their_reorder_level()
    {
        Assert.Equal(["Fresh milk 500ml"], shop.Store.LowStock().Select(p => p.Name));
        shop.Store.CountStock(shop.Manager, shop.OilId, 3, "stocktake");
        Assert.Equal(["Fresh milk 500ml", "Cooking oil 1L"], shop.Store.LowStock().Select(p => p.Name));
    }

    [Fact]
    public void Search_by_name_or_barcode_start()
    {
        Assert.Equal(["Cooking oil 1L"], shop.Store.Products("oil").Select(p => p.Name));
        Assert.Equal(3, shop.Store.Products("2000000").Count);
        Assert.Empty(shop.Store.Products("0017"));
    }
}
