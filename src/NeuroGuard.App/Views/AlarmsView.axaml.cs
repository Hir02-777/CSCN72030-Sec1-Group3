using Avalonia.Controls;

namespace NeuroGuard.App.Views;

/// <summary>View for <see cref="ViewModels.AlarmsViewModel"/>.</summary>
public partial class AlarmsView : UserControl
{
    /// <summary>Card width the table needs to show all three action buttons inline (about 975 with Reason at its minimum, measured by AlarmsViewLayoutTests, plus a margin for longer dates and nurse IDs).</summary>
    public const double InlineActionsMinWidth = 1000;

    /// <summary>Creates the view.</summary>
    public AlarmsView()
    {
        InitializeComponent();
        // Layout only: below this width the row actions collapse into one "Actions" menu.
        AlarmTable.SizeChanged += (_, e) => AlarmTable.Classes.Set("narrow", e.NewSize.Width < InlineActionsMinWidth);
    }
}
