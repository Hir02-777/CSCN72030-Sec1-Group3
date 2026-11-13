using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.App;

/// <summary>One device tile: name, large value, unit, and a status word plus colour (never colour alone).</summary>
public sealed class DeviceTile : Border
{
    private readonly TextBlock _value = new() { Text = "--", FontSize = 48, FontWeight = FontWeight.Bold };
    private readonly TextBlock _status = new() { Text = "WAITING", FontSize = 16, FontWeight = FontWeight.Bold };

    /// <summary>Creates an empty tile for <paramref name="device"/>.</summary>
    public DeviceTile(IDevice device)
    {
        Width = 240;
        Margin = new(0, 0, 16, 16);
        Padding = new(16);
        CornerRadius = new(8);
        BorderThickness = new(3);
        Child = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = device.Name, FontSize = 18, FontWeight = FontWeight.SemiBold },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        _value,
                        new TextBlock { Text = device.Unit, FontSize = 18, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 10) },
                    },
                },
                _status,
            },
        };
        ShowStatus(null);
    }

    /// <summary>Shows the latest reading's value.</summary>
    public void ShowValue(DeviceReading reading) => _value.Text = reading.DisplayValue;

    /// <summary>Shows the device's current alarm, or Normal when <paramref name="alarm"/> is null.</summary>
    public void ShowStatus(AlarmMessage? alarm)
    {
        var (word, fg, bg) = alarm?.Severity switch
        {
            AlarmSeverity.Alarm => ("ALARM", "#B71C1C", "#FDECEA"),
            AlarmSeverity.Warning => ("WARNING", "#8A5300", "#FFF4E5"),
            _ => ("NORMAL", "#1B5E20", "#E8F5E9"),
        };
        if (alarm?.State == AlarmState.Acknowledged) word += " (acknowledged)";

        _status.Text = word;
        _status.Foreground = BorderBrush = Brush.Parse(fg);
        Background = Brush.Parse(bg);
    }
}
