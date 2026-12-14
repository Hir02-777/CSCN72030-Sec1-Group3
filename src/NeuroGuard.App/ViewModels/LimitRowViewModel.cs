using System.Globalization;
using NeuroGuard.Monitoring;

namespace NeuroGuard.App.ViewModels;

/// <summary>One read-only row of the "Limits in this mode" card, e.g. SpO2 · Warn "&lt; 94" · Alarm "&lt; 90" · %.</summary>
public sealed record LimitRowViewModel(string Name, string Unit, string WarnText, string AlarmText)
{
    /// <summary>
    /// Rows for SpO2, systolic BP, temperature and brain blood flow of <paramref name="limits"/>, shown on the Overview and Settings pages.
    /// </summary>
    public static IReadOnlyList<LimitRowViewModel> For(IReadOnlyDictionary<string, AlarmLimits> limits) =>
        new[] { "SpO2", "BloodPressure", "Thermometer", "CerebralBloodFlow" }.Select(type => From(limits[type])).ToArray();

    /// <summary>The same rows with the default limits.</summary>
    public static IReadOnlyList<LimitRowViewModel> ForDraftLimits() => For(DraftLimits.Table);

    /// <summary>Builds the row from the limits the AlertManager uses; texts say when the level triggers.</summary>
    public static LimitRowViewModel From(AlarmLimits limits) =>
        new(limits.Label, limits.Unit, Trigger(limits.WarnLow, limits.WarnHigh), Trigger(limits.AlarmLow, limits.AlarmHigh));

    // "< 100 / > 160", "< 94" or "> 1.5"; "–" when the level has no limits.
    private static string Trigger(double? low, double? high) =>
        string.Join(" / ", new[] { low is { } l ? $"< {Num(l)}" : null, high is { } h ? $"> {Num(h)}" : null }
            .Where(s => s is not null)) is { Length: > 0 } text ? text : "–";

    private static string Num(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
