using System.Text.Json;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>One entry of <c>data/devices.json</c>. <see cref="Csv"/> is relative to the JSON file and may be null for devices without data.</summary>
public sealed record DeviceConfig(string Id, string Type, string PatientId, string? Csv);

/// <summary>
/// Creates every device listed in <c>devices.json</c> on the injected bus. An unknown type throws.
/// Types that teammates have not merged yet are registered as pending: they are skipped with a warning so the app still runs.
/// </summary>
public sealed class DeviceFactory
{
    private delegate IDevice Creator(DeviceConfig config, string? csvPath, IMessageBus bus, IClock clock, Action<string>? warn);

    private static readonly Dictionary<string, Creator> Creators = new()
    {
        ["HeartRate"] = (c, csv, bus, clock, warn) => new HeartRateMonitor(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["BloodPressure"] = (c, csv, bus, clock, warn) => new BloodPressureMonitor(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["SpO2"] = (c, csv, bus, clock, warn) => new PulseOximeter(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["CerebralBloodFlow"] = (c, csv, bus, clock, warn) => new CerebralBloodFlowSensor(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["Motion"] = (c, csv, bus, clock, warn) => new MotionSensor(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["HandFunction"] = (c, csv, bus, clock, warn) => new HandFunctionAssessor(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["SmartBed"] = (c, csv, bus, clock, warn) => new SmartBed(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["InfusionPump"] = (c, csv, bus, clock, warn) => new InfusionPump(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["LocationTag"] = (c, csv, bus, clock, warn) => new LocationTag(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["RoomLight"] = (c, csv, bus, clock, warn) => new RoomLight(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["AlarmSystem"] = (c, _, bus, clock, _) => new AlarmSystem(c.Id, c.PatientId, bus, clock),
        ["Thermometer"] = (c, csv, bus, clock, warn) => new Thermometer(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
        ["OxygenValve"] = (c, csv, bus, clock, warn) => new OxygenValve(c.Id, c.PatientId, Required(c, csv), bus, clock, warn),
    };

    // TODO: move each type into Creators when its class is merged.
    private static readonly Dictionary<string, string> Pending = new()
    {
    };

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly IMessageBus _bus;
    private readonly IClock _clock;
    private readonly Action<string>? _onWarning;

    /// <summary>Creates a factory whose devices publish on <paramref name="bus"/>.</summary>
    public DeviceFactory(IMessageBus bus, IClock? clock = null, Action<string>? onWarning = null)
    {
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _clock = clock ?? SystemClock.Instance;
        _onWarning = onWarning;
    }

    /// <summary>Every device type the factory knows, built or pending.</summary>
    public static IReadOnlyCollection<string> KnownTypes => Creators.Keys.Concat(Pending.Keys).ToArray();

    /// <summary>Types registered but not built yet (skipped at runtime).</summary>
    public static IReadOnlyCollection<string> PendingTypes => Pending.Keys;

    /// <summary>Reads the entries of <paramref name="configPath"/> without creating any device.</summary>
    /// <exception cref="InvalidDataException">The file is not a JSON list of devices.</exception>
    public static IReadOnlyList<DeviceConfig> ReadConfig(string configPath)
    {
        try
        {
            return JsonSerializer.Deserialize<DeviceConfig[]>(File.ReadAllText(configPath), Json)
                ?? throw new InvalidDataException($"{configPath}: expected a list of devices.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{configPath}: not valid device JSON ({ex.Message})", ex);
        }
    }

    /// <summary>Reads <paramref name="configPath"/> and creates every device it lists, skipping pending types.</summary>
    /// <exception cref="InvalidDataException">The file is malformed, an entry is incomplete, an id repeats or a type is unknown.</exception>
    public IReadOnlyList<IDevice> CreateAll(string configPath)
    {
        var configs = ReadConfig(configPath);

        var dir = Path.GetDirectoryName(Path.GetFullPath(configPath))!;
        var devices = new List<IDevice>();
        var ids = new HashSet<string>();
        foreach (var c in configs)
        {
            if (string.IsNullOrWhiteSpace(c?.Id) || string.IsNullOrWhiteSpace(c.Type) || string.IsNullOrWhiteSpace(c.PatientId))
                throw new InvalidDataException($"{configPath}: every device needs id, type and patientId.");
            if (!ids.Add(c.Id)) throw new InvalidDataException($"{configPath}: device id \"{c.Id}\" is used twice.");

            if (Creators.TryGetValue(c.Type, out var create))
                devices.Add(create(c, c.Csv is null ? null : Path.Combine(dir, c.Csv), _bus, _clock, _onWarning));
            else if (Pending.TryGetValue(c.Type, out var owner))
                _onWarning?.Invoke($"devices.json: skipped {c.Id} – type \"{c.Type}\" is not merged yet (TODO {owner}).");
            else
                throw new InvalidDataException(
                    $"{configPath}: device \"{c.Id}\" has unknown type \"{c.Type}\". Known types: {string.Join(", ", KnownTypes)}.");
        }
        return devices;
    }

    private static string Required(DeviceConfig c, string? csvPath) =>
        csvPath ?? throw new InvalidDataException($"devices.json: device \"{c.Id}\" ({c.Type}) needs a csv file.");
}
