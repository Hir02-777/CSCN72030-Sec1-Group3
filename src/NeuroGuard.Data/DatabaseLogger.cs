using Microsoft.Data.Sqlite;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Data;

/// <summary>
/// The Logger: subscribes to every <see cref="IMessage"/> on the bus and writes it to SQLite.
/// This is the only class that touches the database. All queries are parameterised and
/// timestamps are stored as ISO 8601 text.
/// </summary>
public sealed class DatabaseLogger : IDisposable
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS Devices (
            DeviceId   TEXT PRIMARY KEY,
            DeviceType TEXT NOT NULL,
            Unit       TEXT NOT NULL,
            PatientId  TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS Readings (
            Id             INTEGER PRIMARY KEY AUTOINCREMENT,
            DeviceId       TEXT NOT NULL,
            PatientId      TEXT NOT NULL,
            Timestamp      TEXT NOT NULL,
            Value          REAL NOT NULL,
            SecondaryValue REAL,
            Unit           TEXT NOT NULL,
            Status         TEXT NOT NULL,
            TextValue      TEXT);
        CREATE TABLE IF NOT EXISTS Alarms (
            Id         INTEGER PRIMARY KEY AUTOINCREMENT,
            AlarmId    TEXT NOT NULL,
            DeviceId   TEXT NOT NULL,
            PatientId  TEXT NOT NULL,
            Value      REAL NOT NULL,
            LimitText  TEXT NOT NULL,
            Severity   TEXT NOT NULL,
            State      TEXT NOT NULL,
            NurseId    TEXT,
            Timestamp  TEXT NOT NULL,
            Reason     TEXT NOT NULL,
            Source     TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS ControlActions (
            Id        INTEGER PRIMARY KEY AUTOINCREMENT,
            DeviceId  TEXT NOT NULL,
            Setting   TEXT NOT NULL,
            OldValue  TEXT NOT NULL,
            NewValue  TEXT NOT NULL,
            NurseId   TEXT NOT NULL,
            Timestamp TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS ModeChanges (
            Id        INTEGER PRIMARY KEY AUTOINCREMENT,
            PatientId TEXT NOT NULL,
            OldMode   TEXT NOT NULL,
            NewMode   TEXT NOT NULL,
            NurseId   TEXT NOT NULL,
            Timestamp TEXT NOT NULL);
        """;

    private readonly SqliteConnection _connection;
    private readonly object _gate = new(); // one connection, messages arrive from several timer threads
    private readonly IDisposable _subscription;

    /// <summary>Opens (or creates) the database at <paramref name="databasePath"/> and starts logging.</summary>
    public DatabaseLogger(IMessageBus bus, string databasePath)
    {
        ArgumentNullException.ThrowIfNull(bus);
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        // Pooling off so Dispose really releases the file.
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Pooling = false,
        }.ToString());
        _connection.Open();
        Execute("PRAGMA journal_mode=WAL;");
        Execute(Schema);
        EnsureTextValueColumn();

        _subscription = bus.Subscribe<IMessage>(Log);
    }

    /// <summary>Writes one message to its table. Unknown message types are ignored.</summary>
    public void Log(IMessage message)
    {
        switch (message)
        {
            case DeviceReading r:
                Execute("INSERT OR IGNORE INTO Devices (DeviceId, DeviceType, Unit, PatientId) VALUES ($d, $t, $u, $p);",
                    ("$d", r.DeviceId), ("$t", r.DeviceType), ("$u", r.Unit), ("$p", r.PatientId));
                Execute("""
                    INSERT INTO Readings (DeviceId, PatientId, Timestamp, Value, SecondaryValue, Unit, Status, TextValue)
                    VALUES ($d, $p, $ts, $v, $v2, $u, $s, $text);
                    """,
                    ("$d", r.DeviceId), ("$p", r.PatientId), ("$ts", Iso(r.Timestamp)), ("$v", r.Value),
                    ("$v2", r.SecondaryValue), ("$u", r.Unit), ("$s", r.Status.ToString()), ("$text", r.TextValue));
                break;
            case AlarmMessage a:
                Execute("""
                    INSERT INTO Alarms (AlarmId, DeviceId, PatientId, Value, LimitText, Severity, State, NurseId, Timestamp, Reason, Source)
                    VALUES ($id, $d, $p, $v, $l, $sev, $st, $n, $ts, $r, $src);
                    """,
                    ("$id", a.AlarmId.ToString()), ("$d", a.DeviceId), ("$p", a.PatientId), ("$v", a.Value),
                    ("$l", a.Limit), ("$sev", a.Severity.ToString()), ("$st", a.State.ToString()), ("$n", a.NurseId),
                    ("$ts", Iso(a.Timestamp)), ("$r", a.Reason), ("$src", a.Source));
                break;
            case ControlCommand c:
                Execute("""
                    INSERT INTO ControlActions (DeviceId, Setting, OldValue, NewValue, NurseId, Timestamp)
                    VALUES ($d, $s, $o, $n, $nurse, $ts);
                    """,
                    ("$d", c.DeviceId), ("$s", c.Setting), ("$o", c.OldValue), ("$n", c.NewValue),
                    ("$nurse", c.NurseId), ("$ts", Iso(c.Timestamp)));
                break;
            case ModeChangeMessage m:
                Execute("""
                    INSERT INTO ModeChanges (PatientId, OldMode, NewMode, NurseId, Timestamp)
                    VALUES ($p, $o, $n, $nurse, $ts);
                    """,
                    ("$p", m.PatientId), ("$o", m.OldMode), ("$n", m.NewMode), ("$nurse", m.NurseId), ("$ts", Iso(m.Timestamp)));
                break;
        }
    }

    private static string Iso(DateTime t) => t.ToString("O");

    // Upgrade existing Sprint 1 databases without deleting their recorded readings.
    private void EnsureTextValueColumn()
    {
        bool found = false;
        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info(Readings);";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                if (string.Equals(reader.GetString(1), "TextValue", StringComparison.OrdinalIgnoreCase)) found = true;
        }
        if (!found) Execute("ALTER TABLE Readings ADD COLUMN TextValue TEXT;");
    }

    private void Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        lock (_gate)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = sql;
            foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>Unsubscribes from the bus and closes the database.</summary>
    public void Dispose()
    {
        _subscription.Dispose();
        lock (_gate) _connection.Dispose();
    }
}
