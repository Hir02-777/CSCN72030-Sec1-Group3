using CommunityToolkit.Mvvm.ComponentModel;

namespace NeuroGuard.App.ViewModels;

/// <summary>The Overview page for one bed.</summary>
public sealed partial class OverviewViewModel : ObservableObject
{
    /// <summary>Page title.</summary>
    public string Title => "Overview";

    /// <summary>Bed and patient line under the title.</summary>
    public string Subtitle => "Bed 3 · Patient P-003";

    /// <summary>Current monitoring mode (fixed until Sprint 2 modes).</summary>
    public string Mode => "Critical";
}
