using CommunityToolkit.Mvvm.Input;

namespace NeuroGuard.App.ViewModels;

/// <summary>A confirmation dialog for a risky change, showing "old → new" with Cancel / Confirm.</summary>
public sealed partial class ConfirmationViewModel
{
    private readonly Action _onConfirm;
    private readonly Action _onCancel;

    /// <summary>Creates the dialog; exactly one of the callbacks runs.</summary>
    public ConfirmationViewModel(string title, string subject, string oldText, string newText, string note,
        Action onConfirm, Action onCancel)
    {
        Title = title;
        Subject = subject;
        OldText = oldText;
        NewText = newText;
        Note = note;
        _onConfirm = onConfirm;
        _onCancel = onCancel;
    }

    /// <summary>Dialog title, e.g. "Confirm change".</summary>
    public string Title { get; }

    /// <summary>What is changing, e.g. "Smart Bed – head angle (BED-01)".</summary>
    public string Subject { get; }

    /// <summary>Current value, e.g. "30 °".</summary>
    public string OldText { get; }

    /// <summary>Requested value, e.g. "15 °".</summary>
    public string NewText { get; }

    /// <summary>"30 ° → 15 °".</summary>
    public string ChangeText => $"{OldText} → {NewText}";

    /// <summary>Small print, e.g. who the change is sent as.</summary>
    public string Note { get; }

    [RelayCommand]
    private void Confirm() => _onConfirm();

    [RelayCommand]
    private void Cancel() => _onCancel();
}
