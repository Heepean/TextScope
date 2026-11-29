using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.App.Services;

public enum UnsavedChangesChoice
{
    Save = 0,
    Discard = 1,
    Cancel = 2
}

/// <summary>
/// Everything the view models need from the UI: message dialogs, confirmations and the
/// system file dialogs. Implemented by <see cref="WpfDialogService"/>; tests use a fake.
/// </summary>
public interface IDialogService
{
    Task ShowErrorAsync(string message, string? technicalDetail = null);

    Task ShowInfoAsync(string message);

    Task<bool> ConfirmAsync(string title, string message, string confirmText, string? cancelText = null,
        bool destructive = false);

    Task<UnsavedChangesChoice> ConfirmUnsavedChangesAsync(string documentName);

    Task<TextEncodingChoice?> AskEncodingAsync(string fileName, IReadOnlyList<EncodingFallback> fallbacks);

    string? ShowOpenFileDialog(string filter, string? initialDirectory = null);

    string? ShowSaveFileDialog(string filter, string defaultFileName, string? initialDirectory = null);
}
