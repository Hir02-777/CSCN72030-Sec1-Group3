using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace NeuroGuard.App.Views;

/// <summary>View for <see cref="ViewModels.OverviewViewModel"/>.</summary>
public partial class OverviewView : UserControl
{
    /// <summary>Creates the view.</summary>
    public OverviewView() => InitializeComponent();

    // Click runs before the button's command, and hiding the flyout drops that command, so hide it afterwards.
    private void OnScoreSaved(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => EnterScoreButton.Flyout?.Hide());
}
