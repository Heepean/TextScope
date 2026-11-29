using System.IO;
using System.Windows;
using Microsoft.Win32;
using TextScope.App.Localization;
using TextScope.App.Views;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.App.Services;

/// <summary>WPF implementation of <see cref="IDialogService"/>: themed dialogs + system file dialogs.</summary>
public sealed class WpfDialogService : IDialogService
{
    public Task ShowErrorAsync(string message, string? technicalDetail = null)
    {
        var text = string.IsNullOrWhiteSpace(technicalDetail)
            ? message
            : message + Environment.NewLine + Environment.NewLine + technicalDetail;
        return ShowMessageAsync(Strings.DialogErrorTitle, text);
    }

    public Task ShowInfoAsync(string message) => ShowMessageAsync(Strings.DialogInfoTitle, message);

    public Task<bool> ConfirmAsync(string title, string message, string confirmText, string? cancelText = null,
        bool destructive = false)
    {
        var result = DialogWindow.Show(title, message, confirmText, null, cancelText ?? Strings.DialogCancel,
            destructive);
        return Task.FromResult(result == 0);
    }

    public Task<UnsavedChangesChoice> ConfirmUnsavedChangesAsync(string documentName)
    {
        var message = Strings.Format("DialogUnsavedMessage", documentName);
        var result = DialogWindow.Show(Strings.DialogUnsavedTitle, message, Strings.DialogUnsavedSave,
            Strings.DialogUnsavedDiscard, Strings.DialogCancel);

        return Task.FromResult(result switch
        {
            0 => UnsavedChangesChoice.Save,
            1 => UnsavedChangesChoice.Discard,
            _ => UnsavedChangesChoice.Cancel
        });
    }

    public Task<TextEncodingChoice?> AskEncodingAsync(string fileName, IReadOnlyList<EncodingFallback> fallbacks)
        => Task.FromResult(EncodingDialogWindow.Show(fileName, fallbacks));

    public string? ShowOpenFileDialog(string filter, string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Filter = filter,
            CheckFileExists = true,
            Multiselect = false,
            Title = Strings.CommandOpen,
            InitialDirectory = ResolveInitialDirectory(initialDirectory)
        };

        return dialog.ShowDialog(GetOwner()) == true ? dialog.FileName : null;
    }

    public string? ShowSaveFileDialog(string filter, string defaultFileName, string? initialDirectory = null)
    {
        var dialog = new SaveFileDialog
        {
            Filter = filter,
            FileName = defaultFileName,
            AddExtension = true,
            OverwritePrompt = true,
            Title = Strings.CommandSaveAs,
            InitialDirectory = ResolveInitialDirectory(initialDirectory)
        };

        return dialog.ShowDialog(GetOwner()) == true ? dialog.FileName : null;
    }

    private static Task ShowMessageAsync(string title, string message)
    {
        DialogWindow.ShowMessage(title, message);
        return Task.CompletedTask;
    }

    private static Window? GetOwner() => System.Windows.Application.Current?.MainWindow;

    private static string ResolveInitialDirectory(string? initialDirectory)
    {
        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
        {
            return initialDirectory;
        }

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Directory.Exists(documents) ? documents : string.Empty;
    }
}
