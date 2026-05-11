using System.Windows;
using Microsoft.Win32;

namespace WinOpt.App.Services;

/// <summary>WPF-bound implementation of <see cref="IDialogService"/>. Registered as a singleton in DI.</summary>
public sealed class WpfDialogService : IDialogService
{
    public bool ConfirmYesNo(string title, string message, DialogSeverity severity = DialogSeverity.Warning)
    {
        var image = Map(severity);
        return MessageBox.Show(message, title, MessageBoxButton.YesNo, image) == MessageBoxResult.Yes;
    }

    public void ShowMessage(string title, string message, DialogSeverity severity = DialogSeverity.Information)
    {
        MessageBox.Show(message, title, MessageBoxButton.OK, Map(severity));
    }

    public string? PickFileToOpen(string filter, string? title = null)
    {
        var dlg = new OpenFileDialog { Filter = filter };
        if (title is not null) dlg.Title = title;
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? PickFileToSave(string filter, string suggestedFileName, string? title = null)
    {
        var dlg = new SaveFileDialog { Filter = filter, FileName = suggestedFileName };
        if (title is not null) dlg.Title = title;
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    private static MessageBoxImage Map(DialogSeverity s) => s switch
    {
        DialogSeverity.Information => MessageBoxImage.Information,
        DialogSeverity.Warning => MessageBoxImage.Warning,
        DialogSeverity.Error => MessageBoxImage.Error,
        DialogSeverity.Question => MessageBoxImage.Question,
        _ => MessageBoxImage.None,
    };
}
