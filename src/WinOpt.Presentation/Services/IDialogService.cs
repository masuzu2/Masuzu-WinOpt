namespace WinOpt.App.Services;

/// <summary>
/// Abstraction over WPF MessageBox / OpenFileDialog / SaveFileDialog so that view models can stay
/// WPF-free (and unit-testable). The WPF implementation lives in <c>WinOpt.App</c>.
/// </summary>
public interface IDialogService
{
    /// <summary>Yes/No confirmation. Returns true if the user clicked Yes.</summary>
    bool ConfirmYesNo(string title, string message, DialogSeverity severity = DialogSeverity.Warning);

    /// <summary>Modal info/warning/error message with an OK button.</summary>
    void ShowMessage(string title, string message, DialogSeverity severity = DialogSeverity.Information);

    /// <summary>Open-file dialog. Returns null if canceled.</summary>
    string? PickFileToOpen(string filter, string? title = null);

    /// <summary>Save-file dialog. Returns null if canceled.</summary>
    string? PickFileToSave(string filter, string suggestedFileName, string? title = null);
}

public enum DialogSeverity { Information, Warning, Error, Question }
