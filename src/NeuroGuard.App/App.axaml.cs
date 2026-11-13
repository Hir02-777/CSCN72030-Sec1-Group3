using Avalonia;
using Avalonia.Markup.Xaml;

namespace NeuroGuard.App;

/// <summary>Avalonia application; the composition root lives here.</summary>
public partial class App : Application
{
    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
}
