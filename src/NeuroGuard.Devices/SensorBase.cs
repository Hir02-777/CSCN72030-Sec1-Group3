using System.Globalization;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// Base class for simulated sensors that replay a CSV file in a loop and publish one
/// <see cref="DeviceReading"/> per line. The header row, blank lines and '#' comments are ignored.
/// A malformed line is skipped and reported via <c>onWarning</c>; the device keeps running.
/// Readings are always published with <see cref="DeviceStatus.Normal"/>: classification is the AlertManager's job.
/// </summary>
public abstract class SensorBase : IDevice
{
    private readonly (int LineNumber, string Text)[] _rows;
    private readonly IMessageBus _bus;
    private readonly IClock _clock;
    private readonly Action<string>? _onWarning;
    private readonly object _gate = new();
    private int _next;
    private Timer? _timer;

    /// <summary>Creates a sensor that replays <paramref name="csvLines"/> (including the header row).</summary>
    protected SensorBase(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(patientId);
        ArgumentNullException.ThrowIfNull(csvLines);
        Id = id;
        PatientId = patientId;
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _clock = clock ?? SystemClock.Instance;
        _onWarning = onWarning;
        _rows = csvLines
            .Select((text, i) => (LineNumber: i + 1, Text: text.Trim()))
            .Where(r => r.Text.Length > 0 && !r.Text.StartsWith('#'))
            .Skip(1) // header row
            .ToArray();
        if (_rows.Length == 0) throw new ArgumentException($"{id}: CSV has no data lines.", nameof(csvLines));
    }

    /// <summary>Creates a sensor that replays the CSV file at <paramref name="csvPath"/>.</summary>
    protected SensorBase(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : this(id, patientId, File.ReadAllLines(csvPath), bus, clock, onWarning)
    {
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string PatientId { get; }

    /// <inheritdoc />
    public abstract string Name { get; }

    /// <inheritdoc />
    public abstract string DeviceType { get; }

    /// <inheritdoc />
    public abstract string Unit { get; }

    /// <inheritdoc />
    public bool IsRunning => Volatile.Read(ref _timer) is not null;

    /// <summary>The bus this device publishes on.</summary>
    protected IMessageBus Bus => _bus;

    /// <summary>The data lines, for a device that does not replay them one per reading.</summary>
    protected IReadOnlyList<(int LineNumber, string Text)> Rows => _rows;

    /// <summary>The device's clock.</summary>
    protected IClock Clock => _clock;

    /// <summary>Current publish interval (zero until started).</summary>
    public TimeSpan Interval { get; private set; }

    /// <summary>
    /// Extracts the value(s) from the comma-separated <paramref name="fields"/> of one data line.
    /// Throw <see cref="FormatException"/> (e.g. via <see cref="Field"/>) for a malformed line.
    /// </summary>
    protected abstract (double Value, double? SecondaryValue) Parse(string[] fields);

    /// <summary>Parses a row into a message; devices with descriptive telemetry may add TextValue.</summary>
    protected virtual DeviceReading ParseReading(string[] fields)
    {
        var (value, secondary) = Parse(fields);
        return new DeviceReading(Id, DeviceType, PatientId, Clock.Now, value, Unit,
            DeviceStatus.Normal, secondary);
    }

    /// <summary>Parses column <paramref name="index"/> as an invariant-culture number.</summary>
    protected static double Field(string[] fields, int index) =>
        index < fields.Length && double.TryParse(fields[index], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? v
            : throw new FormatException($"column {index + 1} is missing or not a number");

    /// <inheritdoc />
    public virtual bool ReadNext()
    {
        (int LineNumber, string Text) row;
        lock (_gate)
        {
            row = _rows[_next];
            _next = (_next + 1) % _rows.Length; // loop back to the first data line at EOF
        }

        DeviceReading reading;
        try
        {
            reading = ParseReading(Fields(row.Text));
        }
        catch (FormatException ex)
        {
            WarnMalformed(row, ex);
            return false;
        }

        _bus.Publish(reading);
        OnPublished(reading);
        return true;
    }

    /// <summary>Splits a data line into trimmed columns.</summary>
    protected static string[] Fields(string line) => line.Split(',', StringSplitOptions.TrimEntries);

    /// <summary>Reports a data line that is skipped.</summary>
    protected void WarnMalformed((int LineNumber, string Text) row, FormatException ex) =>
        _onWarning?.Invoke($"{Id}: skipped malformed line {row.LineNumber} \"{row.Text}\" ({ex.Message})");

    /// <summary>Called after each reading is published; lets a device react to its own data (e.g. score drops).</summary>
    protected virtual void OnPublished(DeviceReading reading) { }

    /// <inheritdoc />
    public void Start(TimeSpan interval)
    {
        ValidateInterval(interval);
        lock (_gate)
        {
            Interval = interval;
            if (_timer is null) _timer = new Timer(_ => ReadNext(), null, TimeSpan.Zero, interval);
            else _timer.Change(interval, interval);
        }
    }

    /// <summary>Changes the publish rate of a running device (used by Sprint 2 monitoring modes).</summary>
    public void ChangeInterval(TimeSpan interval)
    {
        ValidateInterval(interval);
        lock (_gate)
        {
            Interval = interval;
            _timer?.Change(interval, interval);
        }
    }

    /// <inheritdoc />
    public void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    private static void ValidateInterval(TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval), "Interval must be positive.");
    }
}
