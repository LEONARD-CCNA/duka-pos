using DukaPos.Core;
using Microsoft.Data.Sqlite;

namespace DukaPos.Tests;

public sealed class BackupTests : IDisposable
{
    private readonly TestShop shop = new();
    private readonly string copy = Path.Combine(Path.GetTempPath(), $"duka-copy-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        shop.Dispose();
        SqliteConnection.ClearAllPools();
        foreach (string file in new[] { copy, copy + "-wal", copy + "-shm" })
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void A_backup_is_one_file_with_the_latest_sale_in_it()
    {
        shop.Store.Scan(shop.Cashier, TestShop.Flour, 2);
        Sale sale = shop.Store.Pay(shop.Cashier, new Store.Tender(500, 0, null));
        shop.Store.BackUp(shop.Manager, copy);
        Assert.False(File.Exists(copy + "-wal"));

        var restored = new Store(new Database(copy), shop.Time, TimeSpan.FromHours(3));
        Assert.Equal(420m, restored.FindSale(sale.Number!)!.Total);
        Assert.Equal(18, restored.FindByBarcode(TestShop.Flour)!.Stock);
        Assert.Equal("Brian", restored.SignIn("Brian", "1357").Name);
        Assert.Equal("backup", restored.AuditLog(1).Single().Action);
    }

    [Fact]
    public void The_shop_carries_on_after_a_backup()
    {
        shop.Store.BackUp(shop.Manager, copy);
        shop.Store.Scan(shop.Cashier, TestShop.Oil, 1);
        Assert.Equal("2026-000001", shop.Store.Pay(shop.Cashier, new Store.Tender(380, 0, null)).Number);
    }

    [Fact]
    public void Only_a_manager_can_take_one()
    {
        var e = Assert.Throws<PosException>(() => shop.Store.BackUp(shop.Cashier, copy));
        Assert.Contains("Only a manager", e.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(copy));
    }
}
