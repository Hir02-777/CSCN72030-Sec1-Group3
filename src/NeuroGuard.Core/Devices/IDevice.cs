namespace NeuroGuard.Core.Devices;

/// <summary>A bedside device that publishes readings to the message bus.</summary>
public interface IDevice
{
    /// <summary>Unique device id, e.g. "HR-01".</summary>
    string Id { get; }

    /// <summary>Display name, e.g. "Heart Rate".</summary>
    string Name { get; }

    /// <summary>Kind of device, e.g. "HeartRate".</summary>
    string DeviceType { get; }

    /// <summary>Unit of the published value, e.g. "bpm".</summary>
    string Unit { get; }

    /// <summary>Patient the device is attached to.</summary>
    string PatientId { get; }

    /// <summary>True while the device is publishing on a timer.</summary>
    bool IsRunning { get; }

    /// <summary>Starts publishing one reading every <paramref name="interval"/>.</summary>
    void Start(TimeSpan interval);

    /// <summary>Stops the timer.</summary>
    void Stop();

    /// <summary>Reads and publishes the next reading. Returns false if the line could not be parsed.</summary>
    bool ReadNext();
}
