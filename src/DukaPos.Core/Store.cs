using System.Globalization;
using Microsoft.Data.Sqlite;

namespace DukaPos.Core;

/// <summary>
/// Everything the shop does, each operation in its own database transaction. Callers pass the signed-in user, and
/// the store checks that user may do what they ask, so a mistake in the web pages can't let a cashier refund a sale.
/// </summary>
public sealed partial class Store
{
    private readonly Database db;
    private readonly TimeProvider clock;

    /// <param name="utcOffset">The shop's time zone, for "today" in reports. Kenya is UTC+3 all year.</param>
    public Store(Database db, TimeProvider clock, TimeSpan utcOffset)
    {
        this.db = db;
        this.clock = clock;
        UtcOffset = utcOffset;
    }

    public TimeSpan UtcOffset { get; }

    public DateTimeOffset Now => clock.GetUtcNow().ToOffset(UtcOffset);

    public DateOnly Today => DateOnly.FromDateTime(Now.DateTime);

    private static string Stamp(DateTimeOffset at) => at.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private DateTimeOffset Read(string stamp) =>
        DateTimeOffset.Parse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToOffset(UtcOffset);

    private T Write<T>(Func<SqliteConnection, SqliteTransaction, T> work)
    {
        using SqliteConnection c = db.Open();
        using SqliteTransaction tx = c.BeginTransaction(deferred: false);
        T result = work(c, tx);
        tx.Commit();
        return result;
    }

    private T ReadOnly<T>(Func<SqliteConnection, T> work)
    {
        using SqliteConnection c = db.Open();
        return work(c);
    }

    private void Audit(SqliteConnection c, SqliteTransaction tx, User? user, string action, string detail) =>
        Database.Execute(c, tx, "INSERT INTO audit (at, user_id, action, detail) VALUES ($at, $u, $a, $d)",
            ("$at", Stamp(Now)), ("$u", user?.Id), ("$a", action), ("$d", detail));

    private static void RequireManager(User user, string what)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.Role != Role.Manager)
        {
            throw new PosException($"Only a manager can {what}.");
        }
    }

    public sealed record AuditEntry(DateTimeOffset At, string? User, string Action, string Detail);

    public IReadOnlyList<AuditEntry> AuditLog(int limit = 100) => ReadOnly(c =>
    {
        using SqliteCommand cmd = Database.Command(c, null,
            "SELECT a.at, u.name, a.action, a.detail FROM audit a LEFT JOIN users u ON u.id = a.user_id ORDER BY a.id DESC LIMIT $n",
            ("$n", limit));
        using SqliteDataReader r = cmd.ExecuteReader();
        var list = new List<AuditEntry>();
        while (r.Read())
        {
            list.Add(new AuditEntry(Read(r.GetString(0)), r.IsDBNull(1) ? null : r.GetString(1), r.GetString(2), r.GetString(3)));
        }

        return list;
    });
}
