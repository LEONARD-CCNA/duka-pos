using Microsoft.Data.Sqlite;

namespace DukaPos.Core;

/// <summary>The shop's SQLite database. For a backup use <see cref="Store.BackUp"/>, not a copy of the file: see there.</summary>
public sealed class Database
{
    private const int SchemaVersion = 1;

    private static readonly string[] Schema =
    [
        """
        CREATE TABLE users (
            id INTEGER PRIMARY KEY,
            name TEXT NOT NULL UNIQUE COLLATE NOCASE,
            role TEXT NOT NULL,
            pin_hash TEXT NOT NULL,
            failed_attempts INTEGER NOT NULL DEFAULT 0,
            locked_until TEXT
        )
        """,
        """
        CREATE TABLE products (
            id INTEGER PRIMARY KEY,
            barcode TEXT NOT NULL UNIQUE,
            name TEXT NOT NULL,
            price_cents INTEGER NOT NULL CHECK (price_cents > 0),
            vat TEXT NOT NULL,
            stock INTEGER NOT NULL CHECK (stock >= 0),
            reorder_level INTEGER NOT NULL DEFAULT 0
        )
        """,
        """
        CREATE TABLE sales (
            id INTEGER PRIMARY KEY,
            number TEXT UNIQUE,
            cashier_id INTEGER NOT NULL REFERENCES users(id),
            status TEXT NOT NULL,
            opened_at TEXT NOT NULL,
            completed_at TEXT,
            total_cents INTEGER,
            cash_tendered_cents INTEGER NOT NULL DEFAULT 0,
            change_cents INTEGER NOT NULL DEFAULT 0,
            refunded_at TEXT,
            refunded_by INTEGER REFERENCES users(id),
            refund_reason TEXT
        )
        """,
        """
        CREATE TABLE sale_lines (
            id INTEGER PRIMARY KEY,
            sale_id INTEGER NOT NULL REFERENCES sales(id) ON DELETE CASCADE,
            product_id INTEGER NOT NULL REFERENCES products(id),
            barcode TEXT NOT NULL,
            name TEXT NOT NULL,
            quantity INTEGER NOT NULL CHECK (quantity > 0),
            unit_cents INTEGER NOT NULL,
            vat TEXT NOT NULL,
            UNIQUE (sale_id, product_id)
        )
        """,
        """
        CREATE TABLE payments (
            id INTEGER PRIMARY KEY,
            sale_id INTEGER NOT NULL REFERENCES sales(id),
            method TEXT NOT NULL,
            amount_cents INTEGER NOT NULL CHECK (amount_cents > 0),
            reference TEXT UNIQUE
        )
        """,
        """
        CREATE TABLE stock_moves (
            id INTEGER PRIMARY KEY,
            product_id INTEGER NOT NULL REFERENCES products(id),
            change INTEGER NOT NULL,
            reason TEXT NOT NULL,
            sale_id INTEGER REFERENCES sales(id),
            user_id INTEGER REFERENCES users(id),
            at TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE audit (
            id INTEGER PRIMARY KEY,
            at TEXT NOT NULL,
            user_id INTEGER REFERENCES users(id),
            action TEXT NOT NULL,
            detail TEXT NOT NULL
        )
        """,
        "CREATE TABLE counters (name TEXT PRIMARY KEY, value INTEGER NOT NULL)",
        "CREATE INDEX sales_completed ON sales (completed_at)",
        "CREATE INDEX sales_refunded ON sales (refunded_at)",
        "CREATE INDEX stock_moves_product ON stock_moves (product_id)",
    ];

    private readonly string connectionString;

    public Database(string path)
    {
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true,
            DefaultTimeout = 10,
        }.ToString();
        Migrate();
    }

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    private void Migrate()
    {
        using SqliteConnection c = Open();
        using (SqliteCommand wal = c.CreateCommand())
        {
            // Write-ahead logging: the till keeps selling while a report reads the database.
            wal.CommandText = "PRAGMA journal_mode = WAL";
            wal.ExecuteNonQuery();
        }

        long version = Scalar<long>(c, null, "PRAGMA user_version");
        if (version == SchemaVersion)
        {
            return;
        }

        if (version > SchemaVersion)
        {
            throw new InvalidOperationException("This database was made by a newer version of Duka POS.");
        }

        using SqliteTransaction tx = c.BeginTransaction();
        foreach (string sql in Schema)
        {
            Execute(c, tx, sql);
        }

        Execute(c, tx, $"PRAGMA user_version = {SchemaVersion}");
        tx.Commit();
    }

    internal static int Execute(SqliteConnection c, SqliteTransaction? tx, string sql, params (string Name, object? Value)[] args)
    {
        using SqliteCommand cmd = Command(c, tx, sql, args);
        return cmd.ExecuteNonQuery();
    }

    internal static T Scalar<T>(SqliteConnection c, SqliteTransaction? tx, string sql, params (string Name, object? Value)[] args)
    {
        using SqliteCommand cmd = Command(c, tx, sql, args);
        object? value = cmd.ExecuteScalar();
        Type target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return value is null or DBNull ? default! : (T)Convert.ChangeType(value, target, System.Globalization.CultureInfo.InvariantCulture);
    }

    internal static SqliteCommand Command(SqliteConnection c, SqliteTransaction? tx, string sql, params (string Name, object? Value)[] args)
    {
        SqliteCommand cmd = c.CreateCommand();
        cmd.Transaction = tx;
#pragma warning disable CA2100 // Every value is passed as a parameter; the SQL text is a constant.
        cmd.CommandText = sql;
#pragma warning restore CA2100
        foreach ((string name, object? value) in args)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return cmd;
    }
}
