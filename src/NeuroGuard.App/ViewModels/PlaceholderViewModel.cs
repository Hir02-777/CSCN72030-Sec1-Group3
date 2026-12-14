namespace NeuroGuard.App.ViewModels;

/// <summary>A page that is not built yet (Logout, and beds without devices).</summary>
/// <param name="Title">Page title shown above the message.</param>
public sealed record PlaceholderViewModel(string Title)
{
    /// <summary>Message shown on the page.</summary>
    public string Message => "Not available yet";
}
