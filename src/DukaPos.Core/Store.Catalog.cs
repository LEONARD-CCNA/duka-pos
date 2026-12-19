using Microsoft.Data.Sqlite;

namespace DukaPos.Core;

public sealed partial class Store
{
    private const string ProductColumns = "id, barcode, name, price_cents, vat, stock, reorder_level";

    private static Product ReadProduct(SqliteDataReader r) => new(
        r.GetInt64(0), r.GetString(1), r.GetString(2), Money.FromCents(r.GetInt64(3)),
        Enum.Parse<VatClass>(r.GetString(4)), r.GetInt32(5), r.GetInt32(6));

    public Product AddProduct(User manager, string barcode, string name, decimal price, VatClass vat, int openingStock, int reorderLevel) =>
        Write((c, tx) =>
        {
            RequireManager(manager, "add products");
            string code = (barcode ?? "").Trim();
            string clean = (name ?? "").Trim();
            if (Barcodes.Problem(code) is { } problem)
            {
                throw new PosException(problem);
            }

            if (clean.Length is < 2 or > 60)
            {
                throw new PosException("A product name is 2 to 60 characters.");
            }

            CheckPrice(price);
            if (openingStock < 0 || reorderLevel < 0)
            {
                throw new PosException("Stock and reorder level can't be negative.");
            }

            if (Database.Scalar<long>(c, tx, "SELECT COUNT(*) FROM products WHERE barcode = $b", ("$b", code)) > 0)
            {
                throw new PosException($"Barcode {code} is already in use.");
            }

            long id = Database.Scalar<long>(c, tx,
                "INSERT INTO products (barcode, name, price_cents, vat, stock, reorder_level) VALUES ($b, $n, $p, $v, $s, $r) RETURNING id",
                ("$b", code), ("$n", clean), ("$p", Money.ToCents(price)), ("$v", vat.ToString()), ("$s", 0), ("$r", reorderLevel));
            if (openingStock > 0)
            {
                MoveStock(c, tx, id, openingStock, "opening stock", null, manager);
            }

            Audit(c, tx, manager, "product.add", $"{clean} ({code}) at {Money.Kes(price)}, {openingStock} in stock");
            return new Product(id, code, clean, price, vat, openingStock, reorderLevel);
        });

    public Product ChangePrice(User manager, long productId, decimal price) => Write((c, tx) =>
    {
        RequireManager(manager, "change prices");
        CheckPrice(price);
        Product before = GetProduct(c, tx, productId);
        Database.Execute(c, tx, "UPDATE products SET price_cents = $p WHERE id = $id", ("$p", Money.ToCents(price)), ("$id", productId));
        Audit(c, tx, manager, "product.price", $"{before.Name}: {Money.Kes(before.Price)} to {Money.Kes(price)}");
        return before with { Price = price };
    });

    /// <summary>Records a delivery from a supplier.</summary>
    public Product ReceiveStock(User manager, long productId, int quantity, string? note) => Write((c, tx) =>
    {
        RequireManager(manager, "receive stock");
        if (quantity is <= 0 or > 100_000)
        {
            throw new PosException("Enter how many arrived, from 1 to 100,000.");
        }

        Product p = GetProduct(c, tx, productId);
        string reason = string.IsNullOrWhiteSpace(note) ? "delivery" : "delivery: " + note.Trim();
        MoveStock(c, tx, productId, quantity, reason, null, manager);
        return p with { Stock = p.Stock + quantity };
    });

    /// <summary>Sets stock to what was counted on the shelf, recording the difference and why.</summary>
    public Product CountStock(User manager, long productId, int counted, string reason) => Write((c, tx) =>
    {
        RequireManager(manager, "correct stock");
        if (counted < 0)
        {
            throw new PosException("A count can't be negative.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new PosException("Say why the count is different, for example \"damaged\" or \"stocktake\".");
        }

        Product p = GetProduct(c, tx, productId);
        int change = counted - p.Stock;
        if (change != 0)
        {
            MoveStock(c, tx, productId, change, "count: " + reason.Trim(), null, manager);
            Audit(c, tx, manager, "stock.count", $"{p.Name}: {p.Stock} to {counted} ({reason.Trim()})");
        }

        return p with { Stock = counted };
    });

    public Product? FindByBarcode(string barcode) => ReadOnly(c =>
    {
        using SqliteCommand cmd = Database.Command(c, null, $"SELECT {ProductColumns} FROM products WHERE barcode = $b", ("$b", (barcode ?? "").Trim()));
        using SqliteDataReader r = cmd.ExecuteReader();
        return r.Read() ? ReadProduct(r) : null;
    });

    public Product? FindProduct(long id) => ReadOnly(c =>
    {
        using SqliteCommand cmd = Database.Command(c, null, $"SELECT {ProductColumns} FROM products WHERE id = $id", ("$id", id));
        using SqliteDataReader r = cmd.ExecuteReader();
        return r.Read() ? ReadProduct(r) : null;
    });

    /// <summary>Products whose name or barcode contains the search text, or all of them.</summary>
    public IReadOnlyList<Product> Products(string? search = null) => ReadOnly(c =>
    {
        string term = (search ?? "").Trim();
        using SqliteCommand cmd = Database.Command(c, null,
            $"SELECT {ProductColumns} FROM products WHERE $t = '' OR name LIKE '%' || $t || '%' OR barcode LIKE $t || '%' ORDER BY name",
            ("$t", term));
        using SqliteDataReader r = cmd.ExecuteReader();
        var list = new List<Product>();
        while (r.Read())
        {
            list.Add(ReadProduct(r));
        }

        return list;
    });

    /// <summary>Everything at or below its reorder level, emptiest first.</summary>
    public IReadOnlyList<Product> LowStock() =>
        Products().Where(p => p.IsLow).OrderBy(p => p.Stock).ThenBy(p => p.Name, StringComparer.Ordinal).ToList();

    public sealed record StockMove(DateTimeOffset At, int Change, string Reason, string? Sale, string? User);

    public IReadOnlyList<StockMove> StockHistory(long productId) => ReadOnly(c =>
    {
        using SqliteCommand cmd = Database.Command(c, null,
            """
            SELECT m.at, m.change, m.reason, s.number, u.name FROM stock_moves m
            LEFT JOIN sales s ON s.id = m.sale_id LEFT JOIN users u ON u.id = m.user_id
            WHERE m.product_id = $p ORDER BY m.id DESC
            """, ("$p", productId));
        using SqliteDataReader r = cmd.ExecuteReader();
        var list = new List<StockMove>();
        while (r.Read())
        {
            list.Add(new StockMove(Read(r.GetString(0)), r.GetInt32(1), r.GetString(2),
                r.IsDBNull(3) ? null : r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4)));
        }

        return list;
    });

    private static void CheckPrice(decimal price)
    {
        if (price <= 0 || price > 10_000_000 || Money.Round(price) != price)
        {
            throw new PosException("A price is more than 0, in shillings and cents, like 120 or 89.50.");
        }
    }

    private static Product GetProduct(SqliteConnection c, SqliteTransaction tx, long id)
    {
        using SqliteCommand cmd = Database.Command(c, tx, $"SELECT {ProductColumns} FROM products WHERE id = $id", ("$id", id));
        using SqliteDataReader r = cmd.ExecuteReader();
        return r.Read() ? ReadProduct(r) : throw new PosException("That product doesn't exist.");
    }

    /// <summary>Every change to stock goes through here, so the stock history always adds up to the stock level.</summary>
    private void MoveStock(SqliteConnection c, SqliteTransaction tx, long productId, int change, string reason, long? saleId, User? user)
    {
        Database.Execute(c, tx, "UPDATE products SET stock = stock + $c WHERE id = $id", ("$c", change), ("$id", productId));
        Database.Execute(c, tx,
            "INSERT INTO stock_moves (product_id, change, reason, sale_id, user_id, at) VALUES ($p, $c, $r, $s, $u, $at)",
            ("$p", productId), ("$c", change), ("$r", reason), ("$s", saleId), ("$u", user?.Id), ("$at", Stamp(Now)));
    }
}
