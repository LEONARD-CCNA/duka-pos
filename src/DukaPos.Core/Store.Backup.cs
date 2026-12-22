using Microsoft.Data.Sqlite;

namespace DukaPos.Core;

public sealed partial class Store
{
    /// <summary>
    /// Writes a complete copy of the shop's data to one file, while the tills keep selling. Copying the database file
    /// by hand isn't enough: recent sales can still be in the write-ahead log beside it, and would be missing.
    /// </summary>
    public void BackUp(User manager, string path)
    {
        RequireManager(manager, "take a backup");
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        // Noted first, so the copy says when it was taken.
        Write((c, tx) =>
        {
            Audit(c, tx, manager, "backup", "Took a backup of the shop's data");
            return 0;
        });

        using SqliteConnection source = db.Open();
        using var copy = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        copy.Open();
        source.BackupDatabase(copy);
        // One file on its own, with no log beside it to lose.
        _ = Database.Scalar<string>(copy, null, "PRAGMA journal_mode = DELETE");
        if (Database.Scalar<string>(copy, null, "PRAGMA integrity_check") != "ok")
        {
            throw new PosException("The backup didn't pass its check. Try again, and check the disk has space.");
        }
    }
}
