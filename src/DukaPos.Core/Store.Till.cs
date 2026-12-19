using Microsoft.Data.Sqlite;

namespace DukaPos.Core;

public sealed partial class Store
{
    public const int MaxQuantity = 999;

    /// <summary>How the customer paid. Cash is what they handed over; change comes out of it.</summary>
    public sealed record Tender(decimal Cash, decimal Mpesa, string? MpesaCode);

    /// <summary>The cashier's open sale, started if they don't have one. A sale survives a page refresh or a crash.</summary>
    public Sale OpenSale(User cashier) => Write((c, tx) =>
    {
        return LoadSale(c, tx, OpenSaleId(c, tx, cashier))!;
    });

    /// <summary>Adds a scanned item, or one more of it if it's already in the sale.</summary>
    public Sale Scan(User cashier, string barcode, int quantity = 1) => Write((c, tx) =>
    {
        long saleId = OpenSaleId(c, tx, cashier);
        string code = (barcode ?? "").Trim();
        using SqliteCommand find = Database.Command(c, tx, $"SELECT {ProductColumns} FROM products WHERE barcode = $b", ("$b", code));
        Product p;
        using (SqliteDataReader r = find.ExecuteReader())
        {
            p = r.Read() ? ReadProduct(r) : throw new PosException($"No product has barcode {code}.");
        }

        int already = Database.Scalar<int>(c, tx, "SELECT COALESCE(SUM(quantity), 0) FROM sale_lines WHERE sale_id = $s AND product_id = $p",
            ("$s", saleId), ("$p", p.Id));
        SetLine(c, tx, saleId, p, already + quantity);
        return LoadSale(c, tx, saleId)!;
    });

    /// <summary>Changes how many of an item are in the sale; 0 takes it out.</summary>
    public Sale SetQuantity(User cashier, long productId, int quantity) => Write((c, tx) =>
    {
        long saleId = OpenSaleId(c, tx, cashier);
        if (quantity == 0)
        {
            Database.Execute(c, tx, "DELETE FROM sale_lines WHERE sale_id = $s AND product_id = $p", ("$s", saleId), ("$p", productId));
        }
        else
        {
            SetLine(c, tx, saleId, GetProduct(c, tx, productId), quantity);
        }

        return LoadSale(c, tx, saleId)!;
    });

    /// <summary>Empties the open sale, for when a customer walks away. Recorded in the audit log.</summary>
    public Sale VoidSale(User cashier) => Write((c, tx) =>
    {
        long saleId = OpenSaleId(c, tx, cashier);
        Sale sale = LoadSale(c, tx, saleId)!;
        if (sale.Lines.Count > 0)
        {
            Database.Execute(c, tx, "DELETE FROM sale_lines WHERE sale_id = $s", ("$s", saleId));
            Audit(c, tx, cashier, "sale.void", $"{sale.ItemCount} item(s) worth {Money.Kes(sale.Total)} cleared");
        }

        return LoadSale(c, tx, saleId)!;
    });

    /// <summary>
    /// Takes payment and completes the sale: checks the money and the stock again, takes the items off stock and gives
    /// the sale its number. Change is only ever given in cash, so M-Pesa can't be more than the total.
    /// </summary>
    public Sale Pay(User cashier, Tender tender) => Write((c, tx) =>
    {
        ArgumentNullException.ThrowIfNull(tender);
        long saleId = OpenSaleId(c, tx, cashier);
        Sale sale = LoadSale(c, tx, saleId)!;
        if (sale.Lines.Count == 0)
        {
            throw new PosException("There's nothing in this sale yet.");
        }

        decimal total = sale.Total;
        decimal cash = tender.Cash, mpesa = tender.Mpesa;
        if (cash < 0 || mpesa < 0 || Money.Round(cash) != cash || Money.Round(mpesa) != mpesa)
        {
            throw new PosException("Enter amounts in shillings and cents, like 500 or 99.50.");
        }

        string? code = null;
        if (mpesa > 0)
        {
            code = Mpesa.Normalise(tender.MpesaCode);
            if (!Mpesa.IsValidCode(code))
            {
                throw new PosException("Enter the 10-character M-Pesa code from the customer's confirmation message.");
            }

            if (Database.Scalar<long>(c, tx, "SELECT COUNT(*) FROM payments WHERE reference = $r", ("$r", code)) > 0)
            {
                throw new PosException($"M-Pesa code {code} has already paid for another sale.");
            }

            if (mpesa > total)
            {
                throw new PosException($"M-Pesa is {Money.Kes(mpesa)} but the total is {Money.Kes(total)}. Change can only be given in cash.");
            }
        }

        if (cash + mpesa < total)
        {
            throw new PosException($"That's {Money.Kes(total - cash - mpesa)} short of the total.");
        }

        decimal change = cash + mpesa - total;
        foreach (SaleLine line in sale.Lines)
        {
            int stock = Database.Scalar<int>(c, tx, "SELECT stock FROM products WHERE id = $p", ("$p", line.ProductId));
            if (line.Quantity > stock)
            {
                throw new PosException($"Only {stock} {line.Name} left in stock now. Change the quantity before taking payment.");
            }
        }

        foreach (SaleLine line in sale.Lines)
        {
            MoveStock(c, tx, line.ProductId, -line.Quantity, "sale", saleId, cashier);
        }

        if (cash - change > 0)
        {
            Database.Execute(c, tx, "INSERT INTO payments (sale_id, method, amount_cents) VALUES ($s, 'Cash', $a)",
                ("$s", saleId), ("$a", Money.ToCents(cash - change)));
        }

        if (mpesa > 0)
        {
            Database.Execute(c, tx, "INSERT INTO payments (sale_id, method, amount_cents, reference) VALUES ($s, 'Mpesa', $a, $r)",
                ("$s", saleId), ("$a", Money.ToCents(mpesa)), ("$r", code));
        }

        string number = NextSaleNumber(c, tx);
        Database.Execute(c, tx,
            """
            UPDATE sales SET status = 'Completed', number = $n, completed_at = $at, total_cents = $t,
                cash_tendered_cents = $cash, change_cents = $ch WHERE id = $id
            """,
            ("$n", number), ("$at", Stamp(Now)), ("$t", Money.ToCents(total)), ("$cash", Money.ToCents(cash)),
            ("$ch", Money.ToCents(change)), ("$id", saleId));
        return LoadSale(c, tx, saleId)!;
    });

    /// <summary>A full refund of a completed sale, by a manager, with a reason. The items go back into stock.</summary>
    public Sale Refund(User manager, string saleNumber, string reason) => Write((c, tx) =>
    {
        RequireManager(manager, "give refunds");
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new PosException("Say why the sale is being refunded.");
        }

        long? id = Database.Scalar<long?>(c, tx, "SELECT id FROM sales WHERE number = $n", ("$n", (saleNumber ?? "").Trim()));
        Sale sale = (id is null ? null : LoadSale(c, tx, id.Value)) ?? throw new PosException($"There's no sale {saleNumber}.");
        if (sale.Status == SaleStatus.Refunded)
        {
            throw new PosException($"Sale {sale.Number} was already refunded.");
        }

        foreach (SaleLine line in sale.Lines)
        {
            MoveStock(c, tx, line.ProductId, line.Quantity, "refund", sale.Id, manager);
        }

        Database.Execute(c, tx,
            "UPDATE sales SET status = 'Refunded', refunded_at = $at, refunded_by = $u, refund_reason = $r WHERE id = $id",
            ("$at", Stamp(Now)), ("$u", manager.Id), ("$r", reason.Trim()), ("$id", sale.Id));
        Audit(c, tx, manager, "sale.refund", $"{sale.Number}, {Money.Kes(sale.Total)}: {reason.Trim()}");
        return LoadSale(c, tx, sale.Id)!;
    });

    public Sale? FindSale(string number) => ReadOnly(c =>
    {
        long? id = Database.Scalar<long?>(c, null, "SELECT id FROM sales WHERE number = $n", ("$n", (number ?? "").Trim()));
        return id is null ? null : LoadSale(c, null, id.Value);
    });

    /// <summary>Completed and refunded sales finished on a day, newest first.</summary>
    public IReadOnlyList<Sale> SalesOn(DateOnly day) => ReadOnly(c =>
    {
        (string from, string to) = DayRange(day);
        using SqliteCommand cmd = Database.Command(c, null,
            "SELECT id FROM sales WHERE completed_at >= $f AND completed_at < $t ORDER BY completed_at DESC", ("$f", from), ("$t", to));
        var ids = new List<long>();
        using (SqliteDataReader r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                ids.Add(r.GetInt64(0));
            }
        }

        return ids.Select(id => LoadSale(c, null, id)!).ToList();
    });

    private (string From, string To) DayRange(DateOnly day)
    {
        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), UtcOffset);
        return (Stamp(start), Stamp(start.AddDays(1)));
    }

    private long OpenSaleId(SqliteConnection c, SqliteTransaction tx, User cashier)
    {
        ArgumentNullException.ThrowIfNull(cashier);
        long? id = Database.Scalar<long?>(c, tx, "SELECT id FROM sales WHERE cashier_id = $u AND status = 'Open'", ("$u", cashier.Id));
        if (id is not null)
        {
            return id.Value;
        }

        return Database.Scalar<long>(c, tx,
            "INSERT INTO sales (cashier_id, status, opened_at) VALUES ($u, 'Open', $at) RETURNING id",
            ("$u", cashier.Id), ("$at", Stamp(Now)));
    }

    private static void SetLine(SqliteConnection c, SqliteTransaction tx, long saleId, Product p, int quantity)
    {
        if (quantity is < 1 or > MaxQuantity)
        {
            throw new PosException($"Quantity is from 1 to {MaxQuantity}.");
        }

        if (quantity > p.Stock)
        {
            throw new PosException(p.Stock == 0 ? $"{p.Name} is out of stock." : $"Only {p.Stock} {p.Name} left in stock.");
        }

        // The price is fixed when the item goes into the sale, so a price change mid-sale doesn't surprise the customer.
        Database.Execute(c, tx,
            """
            INSERT INTO sale_lines (sale_id, product_id, barcode, name, quantity, unit_cents, vat)
            VALUES ($s, $p, $b, $n, $q, $u, $v)
            ON CONFLICT (sale_id, product_id) DO UPDATE SET quantity = excluded.quantity
            """,
            ("$s", saleId), ("$p", p.Id), ("$b", p.Barcode), ("$n", p.Name), ("$q", quantity),
            ("$u", Money.ToCents(p.Price)), ("$v", p.Vat.ToString()));
    }

    /// <summary>Sale numbers run 2026-000001, 2026-000002... and start again each year, with no gaps.</summary>
    private string NextSaleNumber(SqliteConnection c, SqliteTransaction tx)
    {
        string key = "sale-" + Now.Year;
        long next = Database.Scalar<long>(c, tx,
            "INSERT INTO counters (name, value) VALUES ($k, 1) ON CONFLICT (name) DO UPDATE SET value = value + 1 RETURNING value",
            ("$k", key));
        return $"{Now.Year}-{next:000000}";
    }

    private Sale? LoadSale(SqliteConnection c, SqliteTransaction? tx, long id)
    {
        using SqliteCommand head = Database.Command(c, tx,
            """
            SELECT s.number, s.cashier_id, u.name, s.status, s.opened_at, s.completed_at, s.cash_tendered_cents,
                   s.change_cents, s.refunded_at, s.refund_reason
            FROM sales s JOIN users u ON u.id = s.cashier_id WHERE s.id = $id
            """, ("$id", id));
        string? number;
        long cashierId;
        string cashierName;
        SaleStatus status;
        DateTimeOffset opened;
        DateTimeOffset? completed, refunded;
        long tendered, change;
        string? reason;
        using (SqliteDataReader r = head.ExecuteReader())
        {
            if (!r.Read())
            {
                return null;
            }

            number = r.IsDBNull(0) ? null : r.GetString(0);
            cashierId = r.GetInt64(1);
            cashierName = r.GetString(2);
            status = Enum.Parse<SaleStatus>(r.GetString(3));
            opened = Read(r.GetString(4));
            completed = r.IsDBNull(5) ? null : Read(r.GetString(5));
            tendered = r.GetInt64(6);
            change = r.GetInt64(7);
            refunded = r.IsDBNull(8) ? null : Read(r.GetString(8));
            reason = r.IsDBNull(9) ? null : r.GetString(9);
        }

        var lines = new List<SaleLine>();
        using (SqliteCommand cmd = Database.Command(c, tx,
                   "SELECT product_id, barcode, name, quantity, unit_cents, vat FROM sale_lines WHERE sale_id = $id ORDER BY id", ("$id", id)))
        using (SqliteDataReader r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                lines.Add(new SaleLine(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetInt32(3),
                    Money.FromCents(r.GetInt64(4)), Enum.Parse<VatClass>(r.GetString(5))));
            }
        }

        var payments = new List<Payment>();
        using (SqliteCommand cmd = Database.Command(c, tx,
                   "SELECT method, amount_cents, reference FROM payments WHERE sale_id = $id ORDER BY id", ("$id", id)))
        using (SqliteDataReader r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                payments.Add(new Payment(Enum.Parse<PaymentMethod>(r.GetString(0)), Money.FromCents(r.GetInt64(1)),
                    r.IsDBNull(2) ? null : r.GetString(2)));
            }
        }

        return new Sale(id, number, cashierId, cashierName, status, opened, completed, lines, payments,
            Money.FromCents(tendered), Money.FromCents(change), refunded, reason);
    }
}
