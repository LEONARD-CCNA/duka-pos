using DukaPos.Core;
using Microsoft.Data.Sqlite;

namespace DukaPos.Tests;

/// <summary>A clock tests move by hand.</summary>
public sealed class ManualTime(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => UtcNow;

    public void Advance(TimeSpan by) => UtcNow += by;
}

/// <summary>A fresh shop in a temporary database, with a manager, a cashier and three products.</summary>
public sealed class TestShop : IDisposable
{
    public const string Flour = "2000000000015";
    public const string Oil = "2000000000022";
    public const string Milk = "2000000000039";

    private readonly string path = Path.Combine(Path.GetTempPath(), $"duka-test-{Guid.NewGuid():N}.db");

    public TestShop()
    {
        // 19 December 2026, 09:00 in Nairobi.
        Time = new ManualTime(new DateTimeOffset(2026, 12, 19, 6, 0, 0, TimeSpan.Zero));
        Store = new Store(new Database(path), Time, TimeSpan.FromHours(3));
        Manager = Store.CreateFirstManager("Amani", "2468");
        Cashier = Store.AddUser(Manager, "Brian", Role.Cashier, "1357");
        FlourId = Store.AddProduct(Manager, Flour, "Maize flour 2kg", 210m, VatClass.ZeroRated, 20, 5).Id;
        OilId = Store.AddProduct(Manager, Oil, "Cooking oil 1L", 380m, VatClass.Standard, 10, 3).Id;
        MilkId = Store.AddProduct(Manager, Milk, "Fresh milk 500ml", 65m, VatClass.Exempt, 2, 4).Id;
    }

    public ManualTime Time { get; }

    public Store Store { get; }

    public User Manager { get; }

    public User Cashier { get; }

    public long FlourId { get; }

    public long OilId { get; }

    public long MilkId { get; }

    public int StockOf(long id) => Store.FindProduct(id)!.Stock;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (string file in new[] { path, path + "-wal", path + "-shm" })
        {
            File.Delete(file);
        }
    }
}
