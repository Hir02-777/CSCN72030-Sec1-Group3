using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// Reports where the patient is and the minutes since the stroke alert, from minutes_since_stroke_alert,location rows.
/// The alert time is fixed when the tag is created: the first row says how many minutes ago it was. From then on the
/// clock drives both values, so they do not depend on the read interval, and the patient stays at the last location.
/// </summary>
public sealed class LocationTag : SensorBase
{
    private readonly (double Minutes, string Location)[] _timeline;
    private readonly DateTime _strokeAlertUtc; // UTC: a daylight-saving change must not move the timer by an hour
    private readonly object _gate = new();
    private double _elapsed;

    /// <summary>Creates a tag using in-memory CSV lines.</summary>
    public LocationTag(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning)
    {
        var timeline = new List<(double Minutes, string Location)>();
        foreach (var row in Rows)
        {
            try
            {
                var fields = Fields(row.Text);
                timeline.Add((Parse(fields).Value, fields[1]));
            }
            catch (FormatException ex) { WarnMalformed(row, ex); }
        }
        if (timeline.Count == 0) throw new ArgumentException($"{id}: CSV has no valid location lines.", nameof(csvLines));
        _timeline = timeline.OrderBy(t => t.Minutes).ToArray();
        _elapsed = _timeline[0].Minutes;
        _strokeAlertUtc = Clock.Now.ToUniversalTime().AddMinutes(-_elapsed);
    }

    /// <summary>Creates a tag using a CSV file.</summary>
    public LocationTag(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : this(id, patientId, File.ReadAllLines(csvPath), bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "Patient Location";

    /// <inheritdoc />
    public override string DeviceType => "LocationTag";

    /// <inheritdoc />
    public override string Unit => "min";

    /// <summary>Publishes the location and elapsed time for the current time.</summary>
    public override bool ReadNext()
    {
        double elapsed;
        lock (_gate)
        {
            // Never lower than before: a clock correction must not look like a new stroke alert.
            elapsed = _elapsed = Math.Max(_elapsed, (Clock.Now.ToUniversalTime() - _strokeAlertUtc).TotalMinutes);
        }
        Bus.Publish(new DeviceReading(Id, DeviceType, PatientId, Clock.Now, elapsed, Unit)
        {
            TextValue = _timeline.Last(t => t.Minutes <= elapsed).Location,
        });
        return true;
    }

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields)
    {
        if (fields.Length != 2 || string.IsNullOrWhiteSpace(fields[1]))
            throw new FormatException("expected minutes since the stroke alert and a location name");
        var minutes = Field(fields, 0);
        if (!double.IsFinite(minutes) || minutes < 0)
            throw new FormatException("minutes must be a finite nonnegative number");
        return (minutes, null);
    }
}
