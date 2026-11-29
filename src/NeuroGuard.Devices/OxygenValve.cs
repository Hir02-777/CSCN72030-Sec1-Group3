using System.Globalization;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// Simulated oxygen valve. CSV columns: <c>seconds,flow_lpm</c> (the flow the valve reports on its own).
/// Setting <see cref="FlowSetting"/> (0–15 L/min) changes the flow: the new value is published at once as a
/// <see cref="DeviceReading"/>, and later readings report it instead of the CSV value.
/// </summary>
public sealed class OxygenValve : ControllableSensor
{
    /// <summary>Name of the flow setting (what the Controls page's O2 card sends).</summary>
    public const string FlowSetting = "FlowLitresPerMinute";

    /// <summary>Lowest allowed flow (closed).</summary>
    public const double MinFlow = 0;

    /// <summary>Highest allowed flow.</summary>
    public const double MaxFlow = 15;

    private readonly object _gate = new();
    private double? _setFlow;
    private double _lastFlow;

    /// <summary>Creates a valve that replays <paramref name="csvLines"/>.</summary>
    public OxygenValve(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) { }

    /// <summary>Creates a valve that replays the CSV file at <paramref name="csvPath"/>.</summary>
    public OxygenValve(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "Oxygen Valve";

    /// <inheritdoc />
    public override string DeviceType => "OxygenValve";

    /// <inheritdoc />
    public override string Unit => "L/min";

    /// <summary>Current flow: the nurse's setting, else the last reported flow.</summary>
    public double FlowRate
    {
        get { lock (_gate) return _setFlow ?? _lastFlow; }
    }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, string> GetSettings() =>
        new Dictionary<string, string> { [FlowSetting] = FlowRate.ToString(CultureInfo.InvariantCulture) };

    /// <inheritdoc />
    protected override string? TryApply(ControlCommand command)
    {
        if (!double.TryParse(command.NewValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var flow)
            || !IsValid(flow))
            return $"{FlowSetting} must be {MinFlow}–{MaxFlow} L/min (got \"{command.NewValue}\")";

        lock (_gate) _setFlow = flow;
        Bus.Publish(new DeviceReading(Id, DeviceType, PatientId, Clock.Now, flow, Unit));
        return null;
    }

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields)
    {
        var reported = Field(fields, 1);
        if (!IsValid(reported)) throw new FormatException($"flow must be {MinFlow}–{MaxFlow} L/min");
        lock (_gate)
        {
            _lastFlow = reported;
            return (_setFlow ?? reported, null);
        }
    }

    private static bool IsValid(double flow) => double.IsFinite(flow) && flow >= MinFlow && flow <= MaxFlow;
}
