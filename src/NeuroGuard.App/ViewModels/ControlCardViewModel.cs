using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NeuroGuard.App.ViewModels;

/// <summary>One card on the Controls page: a single numeric setting of one device.</summary>
public sealed partial class ControlCardViewModel : ObservableObject
{
    private readonly Action<ControlCardViewModel> _apply;

    /// <summary>Creates a card. A change of at least <paramref name="riskyDelta"/> needs confirmation (0 = always).</summary>
    public ControlCardViewModel(string title, string description, string deviceId, string setting, string unit,
        double minimum, double maximum, double step, double current, double riskyDelta, bool useSlider,
        string? placeholderNote, Action<ControlCardViewModel> apply)
    {
        Title = title;
        Description = description;
        DeviceId = deviceId;
        Setting = setting;
        Unit = unit;
        Minimum = minimum;
        Maximum = maximum;
        Step = step;
        RiskyDelta = riskyDelta;
        UseSlider = useSlider;
        PlaceholderNote = placeholderNote;
        _apply = apply;
        _value = current;
        _appliedValue = current;
    }

    /// <summary>Card title, e.g. "Smart Bed – head angle".</summary>
    public string Title { get; }

    /// <summary>One line under the title.</summary>
    public string Description { get; }

    /// <summary>Device the command is sent to.</summary>
    public string DeviceId { get; }

    /// <summary>Setting name sent in the command.</summary>
    public string Setting { get; }

    /// <summary>Unit shown next to values.</summary>
    public string Unit { get; }

    /// <summary>Lowest value the input offers.</summary>
    public double Minimum { get; }

    /// <summary>Highest value the input offers.</summary>
    public double Maximum { get; }

    /// <summary>Input step.</summary>
    public double Step { get; }

    /// <summary>A change at least this big asks for confirmation.</summary>
    public double RiskyDelta { get; }

    /// <summary>Slider (true) or number box (false).</summary>
    public bool UseSlider { get; }

    /// <summary>True for a number box.</summary>
    public bool UseNumberBox => !UseSlider;

    /// <summary>Set for controls a teammate owns that are not merged yet.</summary>
    public string? PlaceholderNote { get; }

    /// <summary>True for a teammate's placeholder control.</summary>
    public bool IsPlaceholder => PlaceholderNote is not null;

    /// <summary>Value being edited.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValueText), nameof(NumberValue), nameof(HasChange))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private double _value;

    /// <summary>Last value the device accepted (or that was sent).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AppliedText), nameof(HasChange))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private double _appliedValue;

    /// <summary>Why the last command was rejected, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    /// <summary>True while a rejection is shown.</summary>
    public bool HasError => Error is not null;

    /// <summary><see cref="Value"/> for the number box (which works in decimals).</summary>
    public decimal? NumberValue
    {
        get => (decimal)Value;
        set => Value = (double)(value ?? 0);
    }

    /// <summary>E.g. "30 °".</summary>
    public string ValueText => Format(Value);

    /// <summary>E.g. "Current: 30 °".</summary>
    public string AppliedText => $"Current: {Format(AppliedValue)}";

    /// <summary>True when the edited value differs from the applied one.</summary>
    public bool HasChange => Value != AppliedValue;

    /// <summary>Old value kept while a command is in flight, to revert on rejection.</summary>
    internal double? Sent { get; set; }

    /// <summary>True if going from <paramref name="from"/> to <paramref name="to"/> needs confirmation.</summary>
    public bool IsRisky(double from, double to) => Math.Abs(to - from) >= RiskyDelta;

    /// <summary>Value with its unit, e.g. "30 °".</summary>
    public string Format(double v) => $"{Number(v)} {Unit}";

    /// <summary>Invariant number text, as sent in commands.</summary>
    public static string Number(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    [RelayCommand(CanExecute = nameof(HasChange))]
    private void Apply() => _apply(this);
}
