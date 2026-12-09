using System.Globalization;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// Simulated hand-function assessor. Publishes the latest Box and Blocks score (CSV columns: <c>seconds,score</c>, blocks/min).
/// A drop of more than <see cref="DropThreshold"/> from the previous score raises a Warning showing both scores.
/// Setting <see cref="ScheduleSetting"/> (60–480 min) sets how often a test is due; when one is due, a reminder Warning is published.
/// </summary>
public sealed class HandFunctionAssessor : ControllableSensor
{
    /// <summary>Name of the schedule setting.</summary>
    public const string ScheduleSetting = "TestScheduleMinutes";

    /// <summary>Shortest allowed schedule.</summary>
    public const int MinScheduleMinutes = 60;

    /// <summary>Longest allowed schedule.</summary>
    public const int MaxScheduleMinutes = 480;

    /// <summary>Schedule until a nurse changes it (draft – team to confirm).</summary>
    public const int DefaultScheduleMinutes = 120;

    /// <summary>A drop of more than this many blocks/min raises a Warning.</summary>
    public const double DropThreshold = 10;

    private readonly object _gate = new();
    private double? _previous;
    private int _scheduleMinutes = DefaultScheduleMinutes;
    private DateTime _nextTestDue;

    /// <summary>Creates an assessor that replays <paramref name="csvLines"/>.</summary>
    public HandFunctionAssessor(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) => _nextTestDue = Clock.Now.AddMinutes(_scheduleMinutes);

    /// <summary>Creates an assessor that replays the CSV file at <paramref name="csvPath"/>.</summary>
    public HandFunctionAssessor(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) => _nextTestDue = Clock.Now.AddMinutes(_scheduleMinutes);

    /// <inheritdoc />
    public override string Name => "Hand Function";

    /// <inheritdoc />
    public override string DeviceType => "HandFunction";

    /// <inheritdoc />
    public override string Unit => "blocks/min";

    /// <summary>When the next test is due.</summary>
    public DateTime NextTestDue
    {
        get { lock (_gate) return _nextTestDue; }
    }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, string> GetSettings()
    {
        lock (_gate) return new Dictionary<string, string> { [ScheduleSetting] = _scheduleMinutes.ToString(CultureInfo.InvariantCulture) };
    }

    /// <inheritdoc />
    protected override string? TryApply(ControlCommand command)
    {
        if (!int.TryParse(command.NewValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes)
            || !ApplyReminderSchedule(minutes))
            return $"{ScheduleSetting} must be {MinScheduleMinutes}–{MaxScheduleMinutes} minutes (got \"{command.NewValue}\")";

        return null;
    }

    /// <summary>Sets the next reminder from now, preserving the current test and CSV position.</summary>
    public bool ApplyReminderSchedule(int minutes)
    {
        if (minutes < MinScheduleMinutes || minutes > MaxScheduleMinutes) return false;
        lock (_gate)
        {
            _scheduleMinutes = minutes;
            _nextTestDue = Clock.Now.AddMinutes(minutes);
            return true;
        }
    }

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields) => (Field(fields, 1), null);

    /// <inheritdoc />
    protected override void OnPublished(DeviceReading reading)
    {
        double? previous;
        int schedule;
        bool due;
        lock (_gate)
        {
            previous = _previous;
            _previous = reading.Value;
            schedule = _scheduleMinutes;
            due = reading.Timestamp >= _nextTestDue;
            if (due) _nextTestDue = reading.Timestamp.AddMinutes(schedule);
        }

        if (previous is { } before && before - reading.Value > DropThreshold)
            RaiseWarning(reading.Value, $"drop > {Num(DropThreshold)}",
                $"Hand score dropped from {Num(before)} to {Num(reading.Value)} blocks/min");
        if (due)
            RaiseWarning(reading.Value, $"every {schedule} min", $"Box and Blocks test due (every {schedule} min)");
    }

    private static string Num(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}
