using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NeuroGuard.App.ViewModels;

/// <summary>Window shell: sidebar navigation and the page currently shown.</summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly object[] _pages;

    /// <summary>Creates the shell. Overview and Controls are real pages; the others are placeholders.</summary>
    public MainWindowViewModel(OverviewViewModel overview, ControlsViewModel controls, string nurseId)
    {
        _pages = new object[]
        {
            overview,
            new PlaceholderViewModel("Alarms"),
            controls,
            new PlaceholderViewModel("Logs"),
            new PlaceholderViewModel("Settings"),
        };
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
        if (value >= 0 && value < _pages.Length) CurrentPage = _pages[value];
    }

    /// <summary>Logout is not implemented yet: shows a placeholder.</summary>
    [RelayCommand]
    private void Logout()
    {
        SelectedIndex = -1;
        CurrentPage = new PlaceholderViewModel("Logout");
    }
}
