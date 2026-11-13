using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Core.Devices;

/// <summary>A device whose settings a nurse can change. Implementations arrive in Sprint 2.</summary>
public interface IControllable
{
    /// <summary>Current settings as name → value.</summary>
    IReadOnlyDictionary<string, string> GetSettings();

    /// <summary>Applies <paramref name="command"/>; returns false if the setting or value is invalid.</summary>
    bool ApplySetting(ControlCommand command);
}
