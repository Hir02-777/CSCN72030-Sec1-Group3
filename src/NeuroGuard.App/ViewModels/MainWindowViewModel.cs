using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NeuroGuard.App.ViewModels;

/// <summary>Window shell: sidebar navigation and the page currently shown.</summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly object[] _pages;
    private readonly SettingsViewModel _settings;

    /// <summary>Creates the shell with the five sidebar pages, in sidebar order.</summary>
    public MainWindowViewModel(OverviewViewModel overview, AlarmsViewModel alarms, ControlsViewModel controls, LogsViewModel logs,
        SettingsViewModel settings, string nurseId)
    {
        _settings = settings;
        _pages = new object[] { overview, alarms, controls, logs, settings };
        _currentPage = overview;
        AccountName = $"Nurse {nurseId}";
    }

    /// <summary>Signed-in account shown at the bottom of the sidebar.</summary>
    public string AccountName { get; }

    /// <summary>Index of the selected sidebar item (Overview, Alarms, Controls, Logs, Settings); -1 for none.</summary>
    [ObservableProperty]
    private int _selectedIndex;

    /// <summary>Page shown in the content area.</summary>
    [ObservableProperty]
    private object _currentPage;

    partial void OnSelectedIndexChanged(int value)
    {
        if (value < 0 || value >= _pages.Length) return;
        if (_pages[value] == _settings) _settings.Refresh(); // device statuses and row counts change while the app runs
        CurrentPage = _pages[value];
    }

    /// <summary>Logout is not implemented yet: shows a placeholder.</summary>
    [RelayCommand]
    private void Logout()
    {
        SelectedIndex = -1;
        CurrentPage = new PlaceholderViewModel("Logout");
    }
}
