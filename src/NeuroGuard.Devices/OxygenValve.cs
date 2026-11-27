
using System;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Devices;

public sealed class OxygenValve : IDisposable
{
    private readonly IMessageBus _bus;
    private readonly IDisposable _subscription;
    private readonly object _gate = new();

    private double _flowRate;

    public string Id { get; }
    public string PatientId { get; }

    public string DeviceType => "OxygenValve";
    public string Unit => "L/min";

    public double FlowRate
    {
        get
        {
            lock (_gate)
                return _flowRate;
        }
    }

    public OxygenValve(
        string id,
        string patientId,
        IMessageBus bus,
        double initialFlow = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(patientId);
        ArgumentNullException.ThrowIfNull(bus);

        if (!IsValid(initialFlow))
            throw new ArgumentOutOfRangeException(nameof(initialFlow));

        Id = id;
        PatientId = patientId;
        _bus = bus;
        _flowRate = initialFlow;

        _subscription = bus.Subscribe<ControlCommand>(OnCommand);
    }

    private void OnCommand(ControlCommand command)
    {
        if (command.DeviceId != Id ||
            command.Setting != "FlowRate")
            return;

        if (!double.TryParse(
            command.NewValue,
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out double requested))
            return;

        if (!IsValid(requested))
            return;

        lock (_gate)
        {
            _flowRate = requested;
        }

        _bus.Publish(new DeviceReading(
            Id,
            DeviceType,
            PatientId,
            command.Timestamp,
            requested,
            Unit,
            DeviceStatus.Normal));
    }

    private static bool IsValid(double value) =>
        double.IsFinite(value) && value >= 0 && value <= 15;

    public void Dispose()
    {
        _subscription.Dispose();
    }
}
