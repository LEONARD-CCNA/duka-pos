using Microsoft.Data.Sqlite;

namespace DukaPos.Core;

public sealed partial class Store
{
    public const int MaxPinAttempts = 5;
    public static readonly TimeSpan LockoutTime = TimeSpan.FromMinutes(5);

    private static readonly Lazy<string> DummyHash = new(() => Pins.Hash("2580"));

    public bool HasUsers() => ReadOnly(c => Database.Scalar<long>(c, null, "SELECT COUNT(*) FROM users") > 0);

    /// <summary>Sets up the first manager on a new install. Refused once anyone exists.</summary>
    public User CreateFirstManager(string name, string pin) => Write((c, tx) =>
    {
        if (Database.Scalar<long>(c, tx, "SELECT COUNT(*) FROM users") > 0)
        {
            throw new PosException("This shop is already set up. Ask a manager to add you.");
        }

        User user = InsertUser(c, tx, name, Role.Manager, pin);
        Audit(c, tx, user, "setup", $"First manager {user.Name} created");
        return user;
    });

    public User AddUser(User manager, string name, Role role, string pin) => Write((c, tx) =>
    {
        RequireManager(manager, "add staff");
        User user = InsertUser(c, tx, name, role, pin);
        Audit(c, tx, manager, "user.add", $"Added {role.ToString().ToLowerInvariant()} {user.Name}");
        return user;
    });

    public IReadOnlyList<User> Users() => ReadOnly(c =>
    {
        using SqliteCommand cmd = Database.Command(c, null, "SELECT id, name, role FROM users ORDER BY name");
        using SqliteDataReader r = cmd.ExecuteReader();
        var users = new List<User>();
        while (r.Read())
        {
            users.Add(new User(r.GetInt64(0), r.GetString(1), Enum.Parse<Role>(r.GetString(2))));
        }

        return users;
    });

    public User? FindUser(long id) => ReadOnly(c =>
    {
        using SqliteCommand cmd = Database.Command(c, null, "SELECT id, name, role FROM users WHERE id = $id", ("$id", id));
        using SqliteDataReader r = cmd.ExecuteReader();
        return r.Read() ? new User(r.GetInt64(0), r.GetString(1), Enum.Parse<Role>(r.GetString(2))) : null;
    });

    /// <summary>
    /// Checks a name and PIN. After five wrong PINs the account is locked for five minutes, so nobody can try all
    /// 10,000 four-digit PINs at the till. The message never says whether the name exists.
    /// </summary>
    public User SignIn(string name, string pin) => Write((c, tx) =>
    {
        using SqliteCommand cmd = Database.Command(c, tx,
            "SELECT id, name, role, pin_hash, failed_attempts, locked_until FROM users WHERE name = $n", ("$n", (name ?? "").Trim()));
        using SqliteDataReader r = cmd.ExecuteReader();
        if (!r.Read())
        {
            Pins.Verify(pin ?? "", DummyHash.Value); // Same work as a real check, so timing doesn't reveal names.
            throw new PosException("That name and PIN don't match.");
        }

        var user = new User(r.GetInt64(0), r.GetString(1), Enum.Parse<Role>(r.GetString(2)));
        string hash = r.GetString(3);
        int failed = r.GetInt32(4);
        DateTimeOffset? lockedUntil = r.IsDBNull(5) ? null : Read(r.GetString(5));
        r.Close();

        if (lockedUntil is { } until && until > Now)
        {
            int minutes = (int)Math.Ceiling((until - Now).TotalMinutes);
            throw new PosException($"Too many wrong PINs. Try again in {minutes} minute{(minutes == 1 ? "" : "s")}, or ask a manager.");
        }

        if (!Pins.Verify(pin ?? "", hash))
        {
            failed++;
            bool lockNow = failed >= MaxPinAttempts;
            Database.Execute(c, tx, "UPDATE users SET failed_attempts = $f, locked_until = $l WHERE id = $id",
                ("$f", lockNow ? 0 : failed), ("$l", lockNow ? Stamp(Now + LockoutTime) : null), ("$id", user.Id));
            if (lockNow)
            {
                Audit(c, tx, user, "user.locked", $"{user.Name} locked out after {MaxPinAttempts} wrong PINs");
            }

            tx.Commit();
            throw new PosException("That name and PIN don't match.");
        }

        Database.Execute(c, tx, "UPDATE users SET failed_attempts = 0, locked_until = NULL WHERE id = $id", ("$id", user.Id));
        return user;
    });

    private static User InsertUser(SqliteConnection c, SqliteTransaction tx, string name, Role role, string pin)
    {
        string clean = (name ?? "").Trim();
        if (clean.Length is < 2 or > 30)
        {
            throw new PosException("A name is 2 to 30 characters.");
        }

        if (Pins.Problem(pin) is { } problem)
        {
            throw new PosException(problem);
        }

        if (Database.Scalar<long>(c, tx, "SELECT COUNT(*) FROM users WHERE name = $n", ("$n", clean)) > 0)
        {
            throw new PosException($"There's already someone called {clean}.");
        }

        long id = Database.Scalar<long>(c, tx,
            "INSERT INTO users (name, role, pin_hash) VALUES ($n, $r, $h) RETURNING id",
            ("$n", clean), ("$r", role.ToString()), ("$h", Pins.Hash(pin)));
        return new User(id, clean, role);
    }
}
