using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace DeoTis;

// Transitional SQLite store: preserves the existing domain snapshot and atomic
// Write API. Relational order/entitlement tables will be a later migration.
public sealed class Store<T> where T : class, new()
{
    private readonly string connectionString;
    private readonly object gate = new();
    public Action? Changed { get; set; }
    // Hold a process-wide file lease for the lifetime of this server. A second
    // process using the same data directory must fail instead of racing updates.
    private readonly FileStream owner;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Store(string legacyPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(legacyPath))!;
        Directory.CreateDirectory(directory);
        var database = Path.ChangeExtension(legacyPath, ".sqlite3");
        owner = new FileStream(database + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = database, Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false, DefaultTimeout = 5
        }.ToString();
        try
        {
            using var db = Open();
            using (var wal = db.CreateCommand())
            {
                wal.CommandText = "PRAGMA journal_mode=WAL";
                if (!string.Equals(Convert.ToString(wal.ExecuteScalar()), "wal", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("SQLite WAL unavailable; use a local disk");
            }
            using var tx = db.BeginTransaction();
            using var schema = db.CreateCommand();
            schema.Transaction = tx;
            schema.CommandText = "PRAGMA user_version";
            int version = Convert.ToInt32(schema.ExecuteScalar());
            if (version == 0)
            {
                // Import legacy JSON once. A corrupt source is a startup error,
                // never an excuse to silently reset paid sessions.
                T initial = File.Exists(legacyPath)
                    ? Decode(File.ReadAllText(legacyPath))
                    : new T();
                schema.CommandText = "CREATE TABLE app_state (id INTEGER PRIMARY KEY CHECK(id=1), payload TEXT NOT NULL)";
                schema.ExecuteNonQuery();
                schema.CommandText = "INSERT INTO app_state(id,payload) VALUES(1,$payload)";
                schema.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(initial, Json));
                schema.ExecuteNonQuery();
                schema.Parameters.Clear();
                schema.CommandText = "PRAGMA user_version=1";
                schema.ExecuteNonQuery();
            }
            else if (version != 1)
            {
                throw new InvalidDataException("Unsupported database schema: " + version);
            }
            // Fail closed if a known database is missing or has invalid state.
            _ = Load(db, tx);
            tx.Commit();
        }
        catch
        {
            owner.Dispose();
            throw;
        }
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        try
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "PRAGMA synchronous=FULL; PRAGMA busy_timeout=5000; PRAGMA foreign_keys=ON";
            cmd.ExecuteNonQuery();
            return db;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    private static T Decode(string value) =>
        JsonSerializer.Deserialize<T>(value, Json)
        ?? throw new InvalidDataException("Invalid application state");

    private static T Load(SqliteConnection db, SqliteTransaction? tx = null)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT payload FROM app_state WHERE id=1";
        return cmd.ExecuteScalar() is string payload
            ? Decode(payload)
            : throw new InvalidDataException("Missing application state");
    }

    // SQLite online backup API: consistent snapshot including committed WAL.
    public byte[] ExportSnapshot()
    {
        lock (gate)
        {
            var temp = Path.Combine(Path.GetTempPath(), "deotis-" + Guid.NewGuid().ToString("N") + ".sqlite3");
            try
            {
                using (var source = Open())
                using (var target = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = temp, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString()))
                {
                    target.Open();
                    source.BackupDatabase(target);
                    using var cmd = target.CreateCommand();
                    cmd.CommandText = "PRAGMA journal_mode=DELETE";
                    cmd.ExecuteScalar();
                }
                if(new FileInfo(temp).Length > BackupEnvelope.MaxBytes)throw new InvalidDataException("Database too large for preview backup");
                return File.ReadAllBytes(temp);
            }
            finally
            {
                foreach(var file in new[]{temp,temp+"-wal",temp+"-shm",temp+"-journal"})
                    try{File.Delete(file);}catch{}
            }
        }
    }

    public R Read<R>(Func<T, R> action)
    {
        lock (gate)
        {
            using var db = Open();
            return action(Load(db));
        }
    }

    public R Write<R>(Func<T, R> action)
    {
        lock (gate)
        {
            using var db = Open();
            using var tx = db.BeginTransaction();
            var state = Load(db, tx);
            var before = JsonSerializer.Serialize(state, Json);
            var result = action(state);
            var after = JsonSerializer.Serialize(state, Json);
            if (before == after) { tx.Commit(); return result; }
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE app_state SET payload=$payload WHERE id=1";
            cmd.Parameters.AddWithValue("$payload", after);
            if (cmd.ExecuteNonQuery() != 1)
                throw new InvalidDataException("Missing application state");
            tx.Commit();
            // Subscribers receive invalidation only after durable commit.
            Changed?.Invoke();
            return result;
        }
    }
}
