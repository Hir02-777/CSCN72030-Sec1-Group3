using System.Globalization;
using Microsoft.Data.Sqlite;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Data;

/// <summary>
/// Read-only queries over the database written by <see cref="DatabaseLogger"/>. Rows come back as the same message
/// records the bus carries, oldest first, so a page can replay history through its live handlers. Each call opens
/// its own read-only connection; WAL mode lets it read while the logger writes. A missing file reads as empty.
/// </summary>
public sealed class DatabaseHistory
{
    /// <summary>Most rows a query returns by default (the newest ones).</summary>
    public const int DefaultLimit = 500;

    /// <summary>Tables counted by <see cref="RowCounts"/>, in display order.</summary>
    public static readonly IReadOnlyList<string> Tables = new[] { "Devices", "Readings", "Alarms", "ControlActions", "ModeChanges", "LocationChanges" };

    /// <summary>Reads the database at <paramref name="databasePath"/>.</summary>
    public DatabaseHistory(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        DatabasePath = Path.GetFullPath(databasePath);
    }

    /// <summary>Full path of the database file.</summary>
    public string DatabasePath { get; }

    /// <summary>The newest <paramref name="limit"/> rows of the Alarms table (one per state change), oldest first.</summary>
    public IReadOnlyList<AlarmMessage> Alarms(int limit = DefaultLimit) => Query("""
        SELECT AlarmId, DeviceId, PatientId, Value, LimitText, Severity, State, NurseId, Timestamp, Reason, Source
        FROM Alarms ORDER BY Id DESC LIMIT $limit;
        """, limit, r => new AlarmMessage(Guid.Parse(r.GetString(0)), r.GetString(1), r.GetString(2), r.GetDouble(3),
            r.GetString(4), Enum.Parse<AlarmSeverity>(r.GetString(5)), Enum.Parse<AlarmState>(r.GetString(6)),
            r.IsDBNull(7) ? null : r.GetString(7), Time(r.GetString(8)), r.GetString(9), r.GetString(10)));

    /// <summary>The newest <paramref name="limit"/> nurse control commands, oldest first.</summary>
    public IReadOnlyList<ControlCommand> ControlActions(int limit = DefaultLimit) => Query("""
        SELECT DeviceId, Setting, OldValue, NewValue, NurseId, Timestamp
        FROM ControlActions ORDER BY Id DESC LIMIT $limit;
        """, limit, r => new ControlCommand(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
            Time(r.GetString(5))));

    /// <summary>The newest <paramref name="limit"/> monitoring-mode changes, oldest first.</summary>
    public IReadOnlyList<ModeChangeMessage> ModeChanges(int limit = DefaultLimit) => Query("""
        SELECT PatientId, OldMode, NewMode, NurseId, Timestamp
        FROM ModeChanges ORDER BY Id DESC LIMIT $limit;
        """, limit, r => new ModeChangeMessage(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
            Time(r.GetString(4))));

    /// <summary>The newest <paramref name="limit"/> patient location changes, oldest first.</summary>
    public IReadOnlyList<LocationChangeMessage> LocationChanges(int limit = DefaultLimit) => Query("""
        SELECT DeviceId, PatientId, OldLocation, NewLocation, Timestamp
        FROM LocationChanges ORDER BY Id DESC LIMIT $limit;
        """, limit, r => new LocationChangeMessage(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
            Time(r.GetString(4))));

    /// <summary>Number of rows in each of <see cref="Tables"/>; all zero when the file does not exist yet.</summary>
    public IReadOnlyDictionary<string, long> RowCounts()
    {
        var counts = Tables.ToDictionary(t => t, _ => 0L);
        if (!File.Exists(DatabasePath)) return counts;
        using var connection = Open();
        foreach (var table in Tables)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM {table};"; // table names come from the fixed list above, never from input
            counts[table] = (long)command.ExecuteScalar()!;
        }
        return counts;
    }

    private IReadOnlyList<T> Query<T>(string sql, int limit, Func<SqliteDataReader, T> map)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        if (!File.Exists(DatabasePath)) return Array.Empty<T>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        rows.Reverse(); // newest N were selected; callers replay oldest first
        return rows;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        connection.Open();
        return connection;
    }

    private static DateTime Time(string iso) => DateTime.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
