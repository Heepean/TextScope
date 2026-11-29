using System.IO;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using TextScope.App.Commands;
using TextScope.App.Localization;
using TextScope.App.Services;
using TextScope.Application.Localization;
using TextScope.Application.Services;
using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.App.ViewModels;

public sealed class MatchNavigationEventArgs : EventArgs
{
    public MatchNavigationEventArgs(int start, int length)
    {
        Start = start;
        Length = length;
    }

    public int Start { get; }

    public int Length { get; }
}

/// <summary>
/// The analysis page: editor state, document commands, analysis, statistics, the frequency
/// table and the in-document search. Every command is wired to a real service.
/// </summary>
public sealed class AnalysisViewModel : PageViewModel, IDisposable
{
    private const int LiveSearchCharacterLimit = 200_000;

    private readonly DocumentService _documents;
    private readonly TextAnalysisService _analysisService;
    private readonly ReportService _reportService;
    private readonly SettingsService _settingsService;
    private readonly ITextFileService _fileService;
    private readonly IDialogService _dialogs;
    private readonly IAppLogger _logger;
    private readonly IClock _clock;

    private string _text = string.Empty;
    private string? _analyzedTextSnapshot;
    private TextAnalysisResult? _result;
    private bool _isBusy;
    private string _statusMessage = Strings.StatusReady;
    private string _searchQuery = string.Empty;
    private bool _searchMatchCase;
    private SearchMatchMode _searchMode = SearchMatchMode.WholeWord;
    private WordSearchResult? _searchResult;
    private int _currentMatchIndex = -1;
    private CancellationTokenSource? _analysisCts;
    private string _searchStatus = Strings.SearchEmptyQuery;

    public AnalysisViewModel(DocumentService documents, TextAnalysisService analysisService,
        ReportService reportService, SettingsService settingsService, ITextFileService fileService,
        IDialogService dialogs, IAppLogger logger, IClock clock)
        : base(Strings.NavAnalysis, Strings.NavAnalysisDescription, "IconAnalyze")
    {
        _documents = documents;
        _analysisService = analysisService;
        _reportService = reportService;
        _settingsService = settingsService;
        _fileService = fileService;
        _dialogs = dialogs;
        _logger = logger;
        _clock = clock;

        _text = documents.Current.Text;
        if (!documents.Current.HasPath)
        {
            documents.Current.SetDisplayName(Strings.Format("UntitledDocumentName",
                documents.AllocateUntitledNumber()));
        }

        AnalyzeCommand = new AsyncRelayCommand(AnalyzeAsync,
            () => !IsBusy && !string.IsNullOrWhiteSpace(_text));
        CancelAnalysisCommand = new RelayCommand(CancelAnalysis, () => IsBusy && _analysisCts is not null);
        NewDocumentCommand = new AsyncRelayCommand(NewDocumentAsync, () => !IsBusy);
        OpenDocumentCommand = new AsyncRelayCommand(OpenDocumentAsync, () => !IsBusy);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !IsBusy);
        SaveAsCommand = new AsyncRelayCommand(SaveAsAsync, () => !IsBusy);
        ExportTxtCommand = new AsyncRelayCommand(() => ExportAsync(ExportFormat.Txt),
            () => HasResult && !IsBusy);
        ExportCsvCommand = new AsyncRelayCommand(() => ExportAsync(ExportFormat.Csv),
            () => HasResult && !IsBusy);
        ClearResultsCommand = new RelayCommand(() => _ = ClearResultsAsync(), () => HasResult && !IsBusy);
        ResetEditorCommand = new AsyncRelayCommand(ResetEditorAsync, () => !IsBusy && _text.Length > 0);
        SearchCommand = new RelayCommand(() => RunSearch(navigateToFirst: true, manual: true),
            () => !string.IsNullOrEmpty(SearchQuery));
        FindNextCommand = new RelayCommand(() => MoveMatch(1), () => MatchCount > 0);
        FindPreviousCommand = new RelayCommand(() => MoveMatch(-1), () => MatchCount > 0);

        _documents.DocumentReplaced += OnDocumentReplaced;
        _settingsService.Changed += (_, _) => OnPropertyChanged(nameof(IsAnalysisStale), nameof(FontSize));
    }

    public event EventHandler<MatchNavigationEventArgs>? MatchNavigationRequested;

    public ICommand AnalyzeCommand { get; }

    public ICommand CancelAnalysisCommand { get; }

    public ICommand NewDocumentCommand { get; }

    public ICommand OpenDocumentCommand { get; }

    public ICommand SaveCommand { get; }

    public ICommand SaveAsCommand { get; }

    public ICommand ExportTxtCommand { get; }

    public ICommand ExportCsvCommand { get; }

    public ICommand ClearResultsCommand { get; }

    public ICommand ResetEditorCommand { get; }

    public ICommand SearchCommand { get; }

    public ICommand FindNextCommand { get; }

    public ICommand FindPreviousCommand { get; }

    public ObservableCollection<StatisticCardViewModel> StatisticCards { get; } = new();

    public ObservableCollection<WordFrequency> TopWords { get; } = new();

    public TextAnalysisResult? Result
    {
        get => _result;
        private set
        {
            if (!SetProperty(ref _result, value))
            {
                return;
            }

            OnPropertyChanged(nameof(HasResult), nameof(IsAnalysisStale), nameof(ResultTimestamp),
                nameof(ResultEngine), nameof(FrequencyHint), nameof(AnalyzedAtDisplay));
            RefreshCommands();
        }
    }

    public string Text
    {
        get => _text;
        set
        {
            var newValue = value ?? string.Empty;
            if (!SetProperty(ref _text, newValue))
            {
                return;
            }

            _documents.Current.Text = newValue;
            OnTextChanged();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value))
            {
                return;
            }

            RefreshCommands();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string DocumentTitle => _documents.Current.Title;

    public bool HasUnsavedChanges => _documents.Current.IsModified;

    public string EncodingDisplay => Strings.Get("Encoding." + _documents.Current.Encoding);

    public string EditorCharacterCount =>
        Strings.Format("EditorCharCount", _text.Length.ToString("N0", CultureInfo.CurrentCulture));

    public bool HasResult => _result is not null;

    public bool IsEditorEmpty => _text.Length == 0;

    public bool IsSearchEmpty => string.IsNullOrEmpty(_searchQuery);

    public bool IsAnalysisStale
    {
        get
        {
            if (_result is null)
            {
                return false;
            }

            if (!ReferenceEquals(_analyzedTextSnapshot, _text))
            {
                return true;
            }

            var current = _settingsService.Current;
            return current.TopCount != _result.Options.TopCount
                   || current.MinimumFrequency != _result.Options.MinimumFrequency
                   || current.ExcludeStopWords != _result.Options.ExcludeStopWords
                   || current.StopWordLanguage != _result.Options.StopWordLanguage
                   || current.ReadingSpeedWordsPerMinute != _result.Options.ReadingSpeedWordsPerMinute
                   || !string.Equals(current.Locale, _result.Options.Locale, StringComparison.Ordinal);
        }
    }

    public bool HasTopWords => TopWords.Count > 0;

    public string ResultTimestamp => _result is null
        ? string.Empty
        : _result.AnalyzedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    public string AnalyzedAtDisplay => ResultTimestamp;

    public string ResultEngine => _result is null
        ? string.Empty
        : $"{_result.Engine.Name} {_result.Engine.Version} · {_result.Engine.UnicodeLibrary} {_result.Engine.UnicodeVersion}";

    public string FrequencyHint => _result is null
        ? string.Empty
        : Strings.Format("ResultsFrequencyHint", _result.Options.TopCount, _result.Options.MinimumFrequency,
            _result.FrequencyDenominator.ToString("N0", CultureInfo.CurrentCulture));

    public double FontSize => _settingsService.Current.FontSize;

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (!SetProperty(ref _searchQuery, value ?? string.Empty))
            {
                return;
            }

            OnPropertyChanged(nameof(IsSearchEmpty));

            if (_text.Length <= LiveSearchCharacterLimit || _searchQuery.Length == 0)
            {
                RunSearch(navigateToFirst: true, manual: false);
            }
            else
            {
                SearchStatus = Strings.SearchEmptyQuery;
            }

            (SearchCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    public bool SearchMatchCase
    {
        get => _searchMatchCase;
        set
        {
            if (SetProperty(ref _searchMatchCase, value))
            {
                RunSearch(navigateToFirst: true, manual: false);
            }
        }
    }

    public SearchMatchMode SearchMode
    {
        get => _searchMode;
        set
        {
            if (SetProperty(ref _searchMode, value))
            {
                OnPropertyChanged(nameof(IsWholeWordMode), nameof(IsSubstringMode));
                RunSearch(navigateToFirst: true, manual: false);
            }
        }
    }

    public bool IsWholeWordMode
    {
        get => _searchMode == SearchMatchMode.WholeWord;
        set
        {
            if (value)
            {
                SearchMode = SearchMatchMode.WholeWord;
            }
        }
    }

    public bool IsSubstringMode
    {
        get => _searchMode == SearchMatchMode.Substring;
        set
        {
            if (value)
            {
                SearchMode = SearchMatchMode.Substring;
            }
        }
    }

    public int MatchCount => _searchResult?.Matches.Count ?? 0;

    public string SearchStatus
    {
        get => _searchStatus;
        private set => SetProperty(ref _searchStatus, value);
    }

    public override Task OnActivatedAsync(CancellationToken cancellationToken = default)
    {
        OnPropertyChanged(nameof(DocumentTitle), nameof(HasUnsavedChanges), nameof(Text),
            nameof(EncodingDisplay), nameof(EditorCharacterCount), nameof(IsAnalysisStale), nameof(FontSize));
        return Task.CompletedTask;
    }

    public async Task OpenDroppedFileAsync(string path)
    {
        if (!await EnsureCanDiscardAsync().ConfigureAwait(true))
        {
            return;
        }

        await OpenPathAsync(path).ConfigureAwait(true);
    }

    /// <summary>Asks the user what to do with unsaved changes before closing the window.</summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        if (!_documents.HasUnsavedChanges)
        {
            return true;
        }

        var choice = await _dialogs.ConfirmUnsavedChangesAsync(_documents.Current.DisplayName)
            .ConfigureAwait(true);
        return choice switch
        {
            UnsavedChangesChoice.Save => await TrySaveAsync().ConfigureAwait(true),
            UnsavedChangesChoice.Discard => true,
            _ => false
        };
    }

    private async Task AnalyzeAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_text))
        {
            StatusMessage = ErrorMessages.For(AppErrorCode.DocumentEmpty);
            await _dialogs.ShowInfoAsync(StatusMessage).ConfigureAwait(true);
            return;
        }

        var textSnapshot = _text;
        var options = _settingsService.Current.ToAnalysisOptions();
        _analysisCts = new CancellationTokenSource();
        IsBusy = true;
        StatusMessage = Strings.StatusAnalyzing;

        try
        {
            var result = await _analysisService
                .AnalyzeAsync(textSnapshot, options, _documents.Current, _analysisCts.Token)
                .ConfigureAwait(true);

            ApplyResult(result, textSnapshot);
            StatusMessage = Strings.Format("StatusAnalysisDone",
                result.Duration.TotalMilliseconds.ToString("F0", CultureInfo.CurrentCulture));
        }
        catch (OperationCanceledException)
        {
            StatusMessage = Strings.StatusAnalysisCancelled;
        }
        catch (Exception exception)
        {
            await FailAsync(exception).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
            _analysisCts?.Dispose();
            _analysisCts = null;
            RefreshCommands();
        }
    }

    private void CancelAnalysis()
    {
        try
        {
            _analysisCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            /* The analysis already finished. */
        }

        StatusMessage = Strings.StatusAnalysisCancelled;
    }

    private void ApplyResult(TextAnalysisResult result, string textSnapshot)
    {
        _analyzedTextSnapshot = textSnapshot;
        Result = result;

        StatisticCards.Clear();
        var statistics = result.Statistics;
        StatisticCards.Add(StatisticCardViewModel.FromCount(Strings.StatCharacters, statistics.Characters));
        StatisticCards.Add(
            StatisticCardViewModel.FromCount(Strings.StatCharactersNoWhitespace, statistics.CharactersWithoutWhitespace));
        StatisticCards.Add(StatisticCardViewModel.FromCount(Strings.StatWords, statistics.Words));
        StatisticCards.Add(StatisticCardViewModel.FromCount(Strings.StatLines, statistics.Lines));
        StatisticCards.Add(StatisticCardViewModel.FromCount(Strings.StatParagraphs, statistics.Paragraphs));
        StatisticCards.Add(StatisticCardViewModel.FromCount(Strings.StatSentences, statistics.SentencesEstimate));
        StatisticCards.Add(StatisticCardViewModel.FromValue(Strings.StatAverageWordLength,
            statistics.AverageWordLength.ToString("F2", CultureInfo.CurrentCulture)));
        StatisticCards.Add(StatisticCardViewModel.FromCount(Strings.StatReadingTime, statistics.ReadingTimeMinutes));

        TopWords.Clear();
        foreach (var word in result.TopWords)
        {
            TopWords.Add(word);
        }

        OnPropertyChanged(nameof(HasTopWords));
        OnPropertyChanged(nameof(IsAnalysisStale));
    }

    private async Task NewDocumentAsync()
    {
        if (!await EnsureCanDiscardAsync().ConfigureAwait(true))
        {
            return;
        }

        var document = _documents.ReplaceWithNew(Strings.Format("UntitledDocumentName",
            _documents.AllocateUntitledNumber()));
        StatusMessage = Strings.StatusNoDocument;
        AdoptDocument(document);
    }

    private async Task OpenDocumentAsync()
    {
        if (!await EnsureCanDiscardAsync().ConfigureAwait(true))
        {
            return;
        }

        var path = _dialogs.ShowOpenFileDialog(Strings.OpenTxtFilter);
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        await OpenPathAsync(path).ConfigureAwait(true);
    }

    private async Task OpenPathAsync(string path, TextEncodingChoice? forcedEncoding = null)
    {
        try
        {
            IsBusy = true;
            StatusMessage = Strings.StatusOpening;
            var loaded = await _documents.ReplaceWithFileAsync(path, forcedEncoding).ConfigureAwait(true);
            AdoptDocument(_documents.Current);
            StatusMessage = Strings.Format("StatusOpened", loaded.DisplayName ?? path);
        }
        catch (TextScopeException exception) when (exception.Code == AppErrorCode.EncodingUndetectable)
        {
            IsBusy = false;
            var fallbacks = await _fileService.ProbeFallbacksAsync(path).ConfigureAwait(true);
            var choice = await _dialogs.AskEncodingAsync(Path.GetFileName(path), fallbacks).ConfigureAwait(true);
            if (choice is null)
            {
                StatusMessage = Strings.StatusReady;
                return;
            }

            await OpenPathAsync(path, choice).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            await FailAsync(exception).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void AdoptDocument(TextDocument document)
    {
        _text = document.Text;
        _analyzedTextSnapshot = null;
        Result = null;
        TopWords.Clear();
        StatisticCards.Clear();
        _searchResult = null;
        _currentMatchIndex = -1;
        SearchStatus = Strings.SearchEmptyQuery;
        OnPropertyChanged(nameof(Text), nameof(DocumentTitle), nameof(HasUnsavedChanges), nameof(EncodingDisplay),
            nameof(EditorCharacterCount), nameof(IsAnalysisStale), nameof(HasTopWords), nameof(MatchCount));
        RefreshCommands();
    }

    private void OnDocumentReplaced(object? sender, TextDocument document) => AdoptDocument(document);

    private async Task SaveAsync()
    {
        if (!_documents.Current.HasPath)
        {
            await SaveAsAsync().ConfigureAwait(true);
            return;
        }

        await SaveToPathAsync(_documents.Current.FilePath!).ConfigureAwait(true);
    }

    private async Task SaveAsAsync()
    {
        var suggested = _documents.Current.HasPath
            ? _documents.Current.DisplayName
            : (_documents.Current.DisplayName + ".txt");
        var path = _dialogs.ShowSaveFileDialog(
            _documents.Current.HasPath ? Strings.SaveTxtFilter : Strings.SaveTxtFilter, suggested);
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        await SaveToPathAsync(path).ConfigureAwait(true);
    }

    private async Task SaveToPathAsync(string path)
    {
        try
        {
            IsBusy = true;
            StatusMessage = Strings.StatusSaving;
            await _documents.SaveAsAsync(path).ConfigureAwait(true);
            StatusMessage = Strings.Format("StatusSaved", Path.GetFileName(path));
            OnPropertyChanged(nameof(DocumentTitle), nameof(HasUnsavedChanges), nameof(EncodingDisplay));
        }
        catch (Exception exception)
        {
            await FailAsync(exception).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<bool> TrySaveAsync()
    {
        try
        {
            if (_documents.Current.HasPath)
            {
                await _documents.SaveAsync().ConfigureAwait(true);
                StatusMessage = Strings.Format("StatusSaved", _documents.Current.DisplayName);
                OnPropertyChanged(nameof(DocumentTitle), nameof(HasUnsavedChanges));
            }
            else
            {
                var suggested = _documents.Current.DisplayName + ".txt";
                var path = _dialogs.ShowSaveFileDialog(Strings.SaveTxtFilter, suggested);
                if (string.IsNullOrEmpty(path))
                {
                    return false;
                }

                await _documents.SaveAsAsync(path).ConfigureAwait(true);
                StatusMessage = Strings.Format("StatusSaved", Path.GetFileName(path));
                OnPropertyChanged(nameof(DocumentTitle), nameof(HasUnsavedChanges));
            }

            return true;
        }
        catch (Exception exception)
        {
            await FailAsync(exception).ConfigureAwait(true);
            return false;
        }
    }

    private async Task ExportAsync(ExportFormat format)
    {
        if (_result is null)
        {
            return;
        }

        var exporter = _reportService.GetExporter(format);
        var extension = exporter.FileExtension;
        var baseName = Path.GetFileNameWithoutExtension(_result.DocumentName ?? "TextScope") + "-analysis";
        var filter = format == ExportFormat.Csv ? Strings.ExportCsvFilter : Strings.ExportTxtFilter;
        var path = _dialogs.ShowSaveFileDialog(filter, baseName + extension);
        if (string.IsNullOrEmpty(path))
        {
            StatusMessage = Strings.StatusExportCancelled;
            return;
        }

        try
        {
            IsBusy = true;
            await _reportService
                .ExportAsync(_result, format, path, _settingsService.Current.CsvDelimiter)
                .ConfigureAwait(true);
            StatusMessage = Strings.Format("StatusExported", Path.GetFileName(path));
        }
        catch (Exception exception)
        {
            await FailAsync(exception).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ClearResultsAsync()
    {
        if (_result is null)
        {
            return;
        }

        var confirmed = await _dialogs
            .ConfirmAsync(Strings.DialogClearResultsTitle, Strings.DialogClearResultsMessage,
                Strings.CommandClearResults, Strings.DialogCancel)
            .ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        Result = null;
        TopWords.Clear();
        StatisticCards.Clear();
        _analyzedTextSnapshot = null;
        OnPropertyChanged(nameof(HasTopWords), nameof(IsAnalysisStale));
        StatusMessage = Strings.StatusResultsCleared;
    }

    private async Task ResetEditorAsync()
    {
        var confirmed = await _dialogs
            .ConfirmAsync(Strings.DialogResetEditorTitle, Strings.DialogResetEditorMessage,
                Strings.CommandResetEditor, Strings.DialogCancel, destructive: true)
            .ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        _documents.ResetEditorContent();
        _text = _documents.Current.Text;
        OnPropertyChanged(nameof(Text));
        OnTextChanged();
        StatusMessage = Strings.StatusEditorReset;
    }

    private async Task<bool> EnsureCanDiscardAsync()
    {
        if (!_documents.HasUnsavedChanges)
        {
            return true;
        }

        var choice = await _dialogs.ConfirmUnsavedChangesAsync(_documents.Current.DisplayName)
            .ConfigureAwait(true);
        return choice switch
        {
            UnsavedChangesChoice.Save => await TrySaveAsync().ConfigureAwait(true),
            UnsavedChangesChoice.Discard => true,
            _ => false
        };
    }

    private void OnTextChanged()
    {
        OnPropertyChanged(nameof(DocumentTitle), nameof(HasUnsavedChanges), nameof(EditorCharacterCount),
            nameof(IsAnalysisStale), nameof(IsEditorEmpty));
        RefreshCommands();

        if (!string.IsNullOrEmpty(_searchQuery))
        {
            if (_text.Length <= LiveSearchCharacterLimit)
            {
                RunSearch(navigateToFirst: false, manual: false);
            }
            else
            {
                _searchResult = null;
                SearchStatus = Strings.SearchEmptyQuery;
                OnPropertyChanged(nameof(MatchCount));
            }
        }
    }

    private void RunSearch(bool navigateToFirst, bool manual)
    {
        var request = new WordSearchRequest
        {
            Query = _searchQuery,
            MatchCase = _searchMatchCase,
            MatchMode = _searchMode
        };

        if (request.IsEmpty)
        {
            _searchResult = null;
            _currentMatchIndex = -1;
            SearchStatus = Strings.SearchEmptyQuery;
            OnPropertyChanged(nameof(MatchCount));
            RefreshCommands();
            return;
        }

        if (!manual && _text.Length > LiveSearchCharacterLimit)
        {
            SearchStatus = Strings.SearchEmptyQuery;
            return;
        }

        _searchResult = WordSearchService.Search(_text, request);
        var count = _searchResult.Matches.Count;
        OnPropertyChanged(nameof(MatchCount));

        if (count == 0)
        {
            _currentMatchIndex = -1;
            SearchStatus = Strings.SearchNoMatches;
        }
        else
        {
            _currentMatchIndex = navigateToFirst ? 0 : Math.Clamp(_currentMatchIndex, 0, count - 1);
            RequestNavigation(raiseStatus: navigateToFirst);
        }

        RefreshCommands();
    }

    private void MoveMatch(int direction)
    {
        if (_searchResult is null || _searchResult.Matches.Count == 0)
        {
            return;
        }

        var count = _searchResult.Matches.Count;
        _currentMatchIndex = ((_currentMatchIndex + direction) % count + count) % count;
        RequestNavigation(raiseStatus: true);
    }

    private void RequestNavigation(bool raiseStatus)
    {
        if (_searchResult is null || _currentMatchIndex < 0 || _currentMatchIndex >= _searchResult.Matches.Count)
        {
            return;
        }

        var match = _searchResult.Matches[_currentMatchIndex];
        if (raiseStatus)
        {
            SearchStatus = Strings.Format("SearchCurrentMatch", _currentMatchIndex + 1,
                _searchResult.Matches.Count);
        }
        else
        {
            SearchStatus = Strings.Format("SearchMatches", _searchResult.Matches.Count);
        }

        MatchNavigationRequested?.Invoke(this, new MatchNavigationEventArgs(match.Start, match.Length));
    }

    public void Dispose()
    {
        _analysisCts?.Dispose();
        _analysisCts = null;
        _documents.DocumentReplaced -= OnDocumentReplaced;
    }

    private async Task FailAsync(Exception exception)
    {
        if (exception is OperationCanceledException)
        {
            StatusMessage = Strings.StatusAnalysisCancelled;
            return;
        }

        _logger.LogError("A UI command failed.", exception);
        var message = ErrorMessages.ForException(exception);
        StatusMessage = message;
        await _dialogs.ShowErrorAsync(message).ConfigureAwait(true);
    }

    private void RefreshCommands()
    {
        foreach (var command in new[]
                 {
                     AnalyzeCommand, CancelAnalysisCommand, NewDocumentCommand, OpenDocumentCommand, SaveCommand,
                     SaveAsCommand, ExportTxtCommand, ExportCsvCommand, ClearResultsCommand, ResetEditorCommand,
                     SearchCommand, FindNextCommand, FindPreviousCommand
                 })
        {
            switch (command)
            {
                case AsyncRelayCommand asyncCommand:
                    asyncCommand.RaiseCanExecuteChanged();
                    break;
                case RelayCommand relayCommand:
                    relayCommand.RaiseCanExecuteChanged();
                    break;
            }
        }
    }
}
