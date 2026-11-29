using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using TextScope.App.Commands;
using TextScope.App.Localization;
using TextScope.App.Services;
using TextScope.Application.Localization;
using TextScope.Application.Services;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.App.ViewModels;

/// <summary>One read-only row of the history list.</summary>
public sealed class HistoryEntryViewModel
{
    public HistoryEntryViewModel(AnalysisHistoryEntry entry)
    {
        Entry = entry;
    }

    public AnalysisHistoryEntry Entry { get; }

    public Guid Id => Entry.Id;

    public string DocumentName => Entry.DisplayDocumentName;

    public string AnalyzedAt => Entry.AnalyzedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    public string Words => Entry.Statistics.Words.ToString("N0", CultureInfo.CurrentCulture);

    public string Characters => Entry.Statistics.Characters.ToString("N0", CultureInfo.CurrentCulture);

    public string PathDisplay => string.IsNullOrWhiteSpace(Entry.DocumentPath)
        ? Strings.HistoryPathNotStored
        : Entry.DocumentPath!;

    public string DurationDisplay =>
        Entry.DurationMilliseconds.ToString("N0", CultureInfo.CurrentCulture) + " " +
        Strings.MillisecondsSuffix;

    public string OptionsDisplay =>
        Strings.Format("OptionsSummaryFormat", Entry.Options.TopCount, Entry.Options.MinimumFrequency,
            Entry.Options.ExcludeStopWords
                ? StopWordLanguages.ToCode(Entry.Options.StopWordLanguage)
                : "—");

    public IReadOnlyList<WordFrequency> TopWords => Entry.TopWords;

    public bool HasTopWords => Entry.TopWords.Count > 0;
}

/// <summary>History page: list, details, delete and clear.</summary>
public sealed class HistoryViewModel : PageViewModel
{
    private readonly HistoryService _historyService;
    private readonly IDialogService _dialogs;
    private readonly IAppLogger _logger;
    private readonly System.Windows.Threading.Dispatcher _dispatcher;
    private HistoryEntryViewModel? _selectedEntry;

    public HistoryViewModel(HistoryService historyService, IDialogService dialogs, IAppLogger logger)
        : base(Strings.NavHistory, Strings.NavHistoryDescription, "IconHistory")
    {
        _historyService = historyService;
        _dialogs = dialogs;
        _logger = logger;
        /* Captured on the constructing (UI) thread: HistoryService raises Changed from the
           background thread that saved the entry. */
        _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;

        RefreshCommand = new AsyncRelayCommand(ReloadAsync);
        DeleteCommand = new AsyncRelayCommand(DeleteAsync, () => SelectedEntry is not null);
        ClearCommand = new AsyncRelayCommand(ClearAsync, () => Entries.Count > 0);

        _historyService.Changed += (_, _) => ReloadFromService();
    }

    public ObservableCollection<HistoryEntryViewModel> Entries { get; } = new();

    public ICommand RefreshCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand ClearCommand { get; }

    public bool HasEntries => Entries.Count > 0;

    public string CountDisplay =>
        Strings.Format("HistoryCount", Entries.Count.ToString("N0", CultureInfo.CurrentCulture));

    public HistoryEntryViewModel? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (SetProperty(ref _selectedEntry, value))
            {
                OnPropertyChanged(nameof(HasSelection));
                (DeleteCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasSelection => _selectedEntry is not null;

    public override async Task OnActivatedAsync(CancellationToken cancellationToken = default)
    {
        await ReloadAsync().ConfigureAwait(true);
    }

    private Task ReloadAsync()
    {
        ReloadFromService();
        return Task.CompletedTask;
    }

    private void ReloadFromService()
    {
        /* HistoryService raises Changed from whichever thread saved the entry (the analysis runs
           off the UI thread), so the observable collection must be touched on the dispatcher. */
        if (!_dispatcher.CheckAccess())
        {
            _ = _dispatcher.BeginInvoke(new Action(ReloadFromService));
            return;
        }

        var selectedId = _selectedEntry?.Id;
        Entries.Clear();
        foreach (var entry in _historyService.Entries)
        {
            Entries.Add(new HistoryEntryViewModel(entry));
        }

        SelectedEntry = selectedId is null
            ? Entries.FirstOrDefault()
            : Entries.FirstOrDefault(entry => entry.Id == selectedId) ?? Entries.FirstOrDefault();

        OnPropertyChanged(nameof(HasEntries), nameof(CountDisplay));
        (ClearCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (DeleteCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }

    private async Task DeleteAsync()
    {
        if (_selectedEntry is null)
        {
            return;
        }

        var confirmed = await _dialogs.ConfirmAsync(Strings.HistoryDeleteConfirmTitle,
            Strings.HistoryDeleteConfirmMessage, Strings.CommandDelete, Strings.DialogCancel, destructive: true)
            .ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        try
        {
            await _historyService.RemoveAsync(_selectedEntry.Id).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger.LogError("Could not delete a history entry.", exception);
            await _dialogs.ShowErrorAsync(ErrorMessages.ForException(exception))
                .ConfigureAwait(true);
        }
    }

    private async Task ClearAsync()
    {
        var confirmed = await _dialogs.ConfirmAsync(Strings.HistoryClearConfirmTitle,
            Strings.HistoryClearConfirmMessage, Strings.CommandClearHistory, Strings.DialogCancel,
            destructive: true).ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        try
        {
            await _historyService.ClearAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger.LogError("Could not clear the history.", exception);
            await _dialogs.ShowErrorAsync(ErrorMessages.ForException(exception))
                .ConfigureAwait(true);
        }
    }
}
