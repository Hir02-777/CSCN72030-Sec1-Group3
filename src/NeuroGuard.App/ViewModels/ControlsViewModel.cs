using CommunityToolkit.Mvvm.ComponentModel;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;
using NeuroGuard.Devices;
using Bed = NeuroGuard.Devices.SmartBed;

namespace NeuroGuard.App.ViewModels;

/// <summary>
/// The Controls page. Each card edits one device setting; Apply publishes a <see cref="ControlCommand"/>,
/// after a confirmation dialog ("old → new") when the change is risky. A "command rejected:" alarm from the
/// device reverts the card and shows the reason inline.
/// </summary>
public sealed partial class ControlsViewModel : ObservableObject, IDisposable
{
    /// <summary>Prefix devices put on the reason of a rejected command.</summary>
    public const string RejectedPrefix = "command rejected: ";

    // Fallback ids mirror data/devices.json when a device is absent from the supplied list.
    private const string InfusionPumpId = "IV-01";
    private const string OxygenValveId = "O2-01";
    private const string RoomLightId = "LIGHT-01";

    private readonly IMessageBus _bus;
    private readonly IClock _clock;
    private readonly Action<Action> _post;
    private readonly string _nurseId;
    private readonly IDisposable[] _subscriptions;

    /// <summary>Creates the page; settings start from the devices' current values where they exist.</summary>
    public ControlsViewModel(IMessageBus bus, IEnumerable<IDevice> devices, IClock clock, Action<Action> post, string nurseId)
    {
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _clock = clock;
        _post = post;
        _nurseId = nurseId;
        var list = devices.ToList();
        var bed = list.FirstOrDefault(d => d.DeviceType == "SmartBed");
        var hand = list.FirstOrDefault(d => d.DeviceType == "HandFunction");
        var pump = list.FirstOrDefault(d => d.DeviceType == "InfusionPump");
        var light = list.FirstOrDefault(d => d.DeviceType == "RoomLight");
        var valve = list.FirstOrDefault(d => d.DeviceType == "OxygenValve");

        SmartBed = new ControlCardViewModel("Smart Bed – head angle", "Head of bed elevation, 0–45°.",
            bed?.Id ?? "BED-01", Bed.HeadAngleSetting, "°", Bed.MinAngle, Bed.MaxAngle, 5,
            Current(bed, Bed.HeadAngleSetting, 30), riskyDelta: 10, useSlider: true, null, Request);
        HandSchedule = new ControlCardViewModel("Hand-test schedule", "Box and Blocks test every 60–480 minutes.",
            hand?.Id ?? "HFA-01", HandFunctionAssessor.ScheduleSetting, "min", 0, 1440, 30,
            Current(hand, HandFunctionAssessor.ScheduleSetting, HandFunctionAssessor.DefaultScheduleMinutes),
            riskyDelta: 120, useSlider: false, null, Request);

        // A card shows this note only when its device is missing from devices.json.
        const string notMerged = "Placeholder – the device is not merged yet; the command is only sent on the bus.";
        InfusionRate = new ControlCardViewModel("IV rate", "Requested infusion pump rate.", pump?.Id ?? InfusionPumpId,
            InfusionPump.RateSetting, "mL/h", InfusionPump.MinRate, InfusionPump.MaxRate, 5,
            Current(pump, InfusionPump.RateSetting, 50), riskyDelta: 0, useSlider: true,
            pump is null ? notMerged : null, Request);
        OxygenFlow = new ControlCardViewModel("O2 flow", "Oxygen valve flow, 0–15 L/min.", valve?.Id ?? OxygenValveId,
            OxygenValve.FlowSetting, "L/min", OxygenValve.MinFlow, OxygenValve.MaxFlow, 0.5,
            Current(valve, OxygenValve.FlowSetting, 2), riskyDelta: 0, useSlider: true,
            valve is null ? notMerged : null, Request);
        RoomLights = new ControlCardViewModel("Room lights", "Room light brightness.", light?.Id ?? RoomLightId,
            RoomLight.BrightnessSetting, "%", RoomLight.MinBrightness, RoomLight.MaxBrightness, 10,
            Current(light, RoomLight.BrightnessSetting, 60), riskyDelta: double.PositiveInfinity, useSlider: true,
            light is null ? notMerged : null, Request);
        Cards = new[] { SmartBed, HandSchedule, InfusionRate, OxygenFlow, RoomLights };

        _subscriptions = new[]
        {
            bus.Subscribe<ModeChangeMessage>(m =>
            {
                if (hand is null || m.PatientId != hand.PatientId) return;
                _post(() =>
                {
                    var minutes = Current(hand, HandFunctionAssessor.ScheduleSetting, HandSchedule.AppliedValue);
                    if (!HandSchedule.HasChange) HandSchedule.Value = minutes;
                    HandSchedule.AppliedValue = minutes;
                });
            }),
            bus.Subscribe<DeviceReading>(r => _post(() => OnReading(r))),
            bus.Subscribe<AlarmMessage>(a => _post(() => OnAlarm(a))),
        };
    }

    /// <summary>Page title.</summary>
    public string Title => "Controls";

    /// <summary>Line under the title.</summary>
    public string Subtitle => $"Bed 3 · Patient P-003 · changes are sent as Nurse {_nurseId}";

    /// <summary>Smart bed head angle.</summary>
    public ControlCardViewModel SmartBed { get; }

    /// <summary>Hand-function test schedule.</summary>
    public ControlCardViewModel HandSchedule { get; }

    /// <summary>Requested IV rate; changes require confirmation.</summary>
    public ControlCardViewModel InfusionRate { get; }

    /// <summary>Oxygen valve flow; changes require confirmation.</summary>
    public ControlCardViewModel OxygenFlow { get; }

    /// <summary>Room light brightness.</summary>
    public ControlCardViewModel RoomLights { get; }

    /// <summary>All cards.</summary>
    public IReadOnlyList<ControlCardViewModel> Cards { get; }

    /// <summary>Open confirmation dialog, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPending))]
    private ConfirmationViewModel? _pending;

    /// <summary>True while the confirmation dialog is open.</summary>
    public bool HasPending => Pending is not null;

    private void Request(ControlCardViewModel card)
    {
        if (!card.HasChange) return;
        double from = card.AppliedValue, to = card.Value;
        if (!card.IsRisky(from, to))
        {
            Send(card, from, to);
            return;
        }

        Pending = new ConfirmationViewModel("Confirm change", $"{card.Title} ({card.DeviceId})",
            card.Format(from), card.Format(to), $"Sent as Nurse {_nurseId}",
            onConfirm: () => { Pending = null; Send(card, from, to); },
            onCancel: () => { Pending = null; card.Value = card.AppliedValue; });
    }

    private void Send(ControlCardViewModel card, double from, double to)
    {
        card.Error = null;
        card.Sent = from;
        card.AppliedValue = to;
        _bus.Publish(new ControlCommand(card.DeviceId, card.Setting, ControlCardViewModel.Number(from),
            ControlCardViewModel.Number(to), _nurseId, _clock.Now));
    }

    private void OnReading(DeviceReading reading)
    {
        var card = reading.DeviceId == SmartBed.DeviceId ? SmartBed
            : reading.DeviceId == RoomLights.DeviceId ? RoomLights
            : reading.DeviceId == InfusionRate.DeviceId ? InfusionRate
            : reading.DeviceId == OxygenFlow.DeviceId ? OxygenFlow : null;
        if (card is null) return;
        // A blocked/empty pump reports actual zero flow, not a change to the requested rate.
        if (card == InfusionRate && (reading.TextValue == "Blocked" || reading.SecondaryValue == 0)) return;
        if (!card.HasChange) card.Value = reading.Value; // don't move a slider while the nurse edits it
        card.AppliedValue = reading.Value;
    }

    private void OnAlarm(AlarmMessage alarm)
    {
        if (!alarm.Reason.StartsWith(RejectedPrefix, StringComparison.Ordinal)) return;
        var card = Cards.FirstOrDefault(c => c.DeviceId == alarm.DeviceId && c.Setting == alarm.Limit);
        if (card is null) return;

        card.Error = "Command rejected – " + alarm.Reason[RejectedPrefix.Length..];
        if (card.Sent is { } old) card.AppliedValue = old;
        card.Value = card.AppliedValue;
        card.Sent = null;
    }

    private static double Current(IDevice? device, string setting, double fallback) =>
        device is IControllable c && c.GetSettings().TryGetValue(setting, out var text)
            && double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? v : fallback;

    /// <summary>Unsubscribes from the bus.</summary>
    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
    }
}
