using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using TextScope.App.Commands;
using TextScope.App.Localization;
using TextScope.App.Services;
using TextScope.Application.Services;
using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;

namespace TextScope.App.ViewModels;

/// <summary>
/// Window level view model: navigation, the shared command bar and the status bar.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly SettingsService _settingsService;
    private readonly IAppLogger _logger;
    private readonly IDialogService _dialogs;
    private readonly HistoryService _historyService;
    private NavigationItemViewModel _selectedPage;
    private string _statusMessage = Strings.StatusReady;
    private bool _isBusy;

    public MainViewModel(AnalysisViewModel analysis, HistoryViewModel history, SettingsViewModel settings,
        AboutViewModel about, SettingsService settingsService, HistoryService historyService, IAppLogger logger,
        IDialogService dialogs)
    {
        Analysis = analysis;
        History = history;
        Settings = settings;
        About = about;
        _settingsService = settingsService;
        _logger = logger;
        _dialogs = dialogs;
        _historyService = historyService;

        Pages = new ObservableCollection<NavigationItemViewModel>
        {
            new(analysis, ResolveIcon("IconAnalyze")),
            new(history, ResolveIcon("IconHistory")),
            new(settings, ResolveIcon("IconSettings")),
            new(about, ResolveIcon("IconAbout"))
        };

        _selectedPage = Pages[0];
        _selectedPage.Page.OnActivatedAsync();

        ToggleThemeCommand = new RelayCommand(ToggleTheme);
        Analysis.PropertyChanged += OnAnalysisPropertyChanged;
        _settingsService.Changed += (_, _) => OnPropertyChanged(nameof(ThemeLabel));
    }

    public ObservableCollection<NavigationItemViewModel> Pages { get; }

    public AnalysisViewModel Analysis { get; }

    public HistoryViewModel History { get; }

    public SettingsViewModel Settings { get; }

    public AboutViewModel About { get; }

    public ICommand ToggleThemeCommand { get; }

    public NavigationItemViewModel SelectedPage
    {
        get => _selectedPage;
        set
        {
            if (value is null || !SetProperty(ref _selectedPage, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CurrentPage), nameof(CurrentPageTitle), nameof(CurrentPageDescription),
                nameof(WindowTitle));
            _ = value.Page.OnActivatedAsync();
        }
    }

    public PageViewModel CurrentPage => _selectedPage.Page;

    public string CurrentPageTitle => _selectedPage.Title;

    public string CurrentPageDescription => _selectedPage.Description;

    public string WindowTitle
    {
        get
        {
            var documentTitle = Analysis.DocumentTitle;
            return string.IsNullOrWhiteSpace(documentTitle)
                ? $"{AnalysisRules.ApplicationName} {AnalysisRules.ApplicationVersion}"
                : $"{documentTitle} — {AnalysisRules.ApplicationName} {AnalysisRules.ApplicationVersion}";
        }
    }

#pragma warning disable CA1822 // bound by XAML: must stay an instance member
    public string ThemeLabel => ThemeService.CurrentTheme == AppTheme.Dark ? Strings.ThemeDark : Strings.ThemeLight;
#pragma warning restore CA1822

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public bool HasUnsavedChanges => Analysis.HasUnsavedChanges;

    public string EncodingDisplay => Analysis.EncodingDisplay;

    public string WordCountDisplay => Analysis.Result is null
        ? Strings.StatusNoDocument
        : string.Format(System.Globalization.CultureInfo.CurrentCulture, "{0}: {1:N0}", Strings.StatWords, Analysis.Result.Statistics.Words);

    public void ReportStatus(string message) => StatusMessage = message;

    /// <summary>Called when the user drops something that is not a TXT file.</summary>
    public async Task ReportDroppedFileProblemAsync()
    {
        StatusMessage = Strings.EditorDropHint;
        await _dialogs.ShowInfoAsync(Strings.ErrorOnlyTxt).ConfigureAwait(true);
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var outcome = await _settingsService.LoadAsync(cancellationToken).ConfigureAwait(true);
            if (outcome.CreatedDefaults)
            {
                /* First run: persist the defaults so the file exists for inspection and editing. */
                await _settingsService.SaveAsync(_settingsService.Current, cancellationToken).ConfigureAwait(true);
            }
        }
        catch (Exception exception)
        {
            _logger.LogError("Could not load settings.", exception);
        }

        ThemeService.Apply(_settingsService.Current.Theme);
        ThemeService.ApplyFontSize(_settingsService.Current.FontSize);
        _logger.LogInformation(
            $"Settings applied: theme={_settingsService.Current.Theme}, font={_settingsService.Current.FontSize}, topCount={_settingsService.Current.TopCount}");
        OnPropertyChanged(nameof(ThemeLabel));

        try
        {
            await _historyService.LoadAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger.LogError("Could not load the analysis history.", exception);
        }

        _logger.LogInformation("History loaded for the window.");
        await Analysis.OnActivatedAsync(cancellationToken).ConfigureAwait(true);
        StatusMessage = Strings.StatusReady;
        _logger.LogInformation("Main window initialisation completed.");
    }

    public void ToggleTheme()
    {
        var next = ThemeService.CurrentTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        ThemeService.Apply(next);
        OnPropertyChanged(nameof(ThemeLabel));
        _ = PersistThemeAsync(next);
    }

    /// <summary>Stores the window geometry so the next start restores the same place.</summary>
    public async Task SaveWindowPlacementAsync(double width, double height, double left, double top,
        bool maximized)
    {
        try
        {
            await _settingsService.UpdateAsync(current => current with
            {
                WindowWidth = width,
                WindowHeight = height,
                WindowLeft = left,
                WindowTop = top,
                WindowMaximized = maximized
            }).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger.LogError("Could not save the window placement.", exception);
        }
    }

    private async Task PersistThemeAsync(AppTheme theme)
    {
        try
        {
            await _settingsService.UpdateAsync(current => current with { Theme = theme }).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger.LogError("Could not persist the theme.", exception);
        }
    }

    private void OnAnalysisPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        switch (args.PropertyName)
        {
            case nameof(AnalysisViewModel.DocumentTitle):
                OnPropertyChanged(nameof(WindowTitle), nameof(HasUnsavedChanges));
                break;
            case nameof(AnalysisViewModel.HasUnsavedChanges):
                OnPropertyChanged(nameof(HasUnsavedChanges));
                break;
            case nameof(AnalysisViewModel.StatusMessage):
                StatusMessage = Analysis.StatusMessage;
                break;
            case nameof(AnalysisViewModel.IsBusy):
                IsBusy = Analysis.IsBusy;
                break;
            case nameof(AnalysisViewModel.EncodingDisplay):
                OnPropertyChanged(nameof(EncodingDisplay));
                break;
            case nameof(AnalysisViewModel.Result):
                OnPropertyChanged(nameof(WordCountDisplay));
                break;
        }
    }

    private static Geometry ResolveIcon(string key)
    {
        try
        {
            return System.Windows.Application.Current?.TryFindResource(key) as Geometry ?? Geometry.Empty;
        }
        catch (Exception)
        {
            return Geometry.Empty;
        }
    }
}
