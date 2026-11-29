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
using TextScope.Infrastructure;

namespace TextScope.App.ViewModels;

/// <summary>A choice in a settings combo box: stable value plus localised label.</summary>
public sealed class SettingOption<T>
{
    public SettingOption(T value, string label)
    {
        Value = value;
        Label = label;
    }

    public T Value { get; }

    public string Label { get; }

    public override string ToString() => Label;
}

/// <summary>Settings page. Values are applied immediately and persisted with the save command.</summary>
public sealed class SettingsViewModel : PageViewModel
{
    private readonly SettingsService _settingsService;
    private readonly IDialogService _dialogs;
    private readonly IAppLogger _logger;
    private readonly AppDataPaths _paths;

    private SettingOption<AppTheme> _selectedTheme;
    private SettingOption<StopWordLanguage> _selectedLanguage;
    private SettingOption<CsvDelimiter> _selectedDelimiter;
    private SettingOption<UiLanguage> _selectedUiLanguage;
    private double _fontSize;
    private double _topCount;
    private double _minimumFrequency;
    private double _readingSpeed;
    private bool _excludeStopWords;
    private bool _storePath;
    private bool _isSaving;
    private string _status = Strings.SettingsIntro;

    public SettingsViewModel(SettingsService settingsService,
        IDialogService dialogs, IAppLogger logger, AppDataPaths paths)
        : base(Strings.NavSettings, Strings.NavSettingsDescription, "IconSettings")
    {
        _settingsService = settingsService;
        _dialogs = dialogs;
        _logger = logger;
        _paths = paths;

        Themes = new ObservableCollection<SettingOption<AppTheme>>
        {
            new(AppTheme.Light, Strings.ThemeLight),
            new(AppTheme.Dark, Strings.ThemeDark)
        };
        Languages = new ObservableCollection<SettingOption<StopWordLanguage>>(
            StopWordLanguages.All.Select(language => new SettingOption<StopWordLanguage>(language,
                LanguageLabel(language))));
        Delimiters = new ObservableCollection<SettingOption<CsvDelimiter>>
        {
            new(CsvDelimiter.Comma, Strings.CsvComma),
            new(CsvDelimiter.Semicolon, Strings.CsvSemicolon)
        };
        UiLanguages = new ObservableCollection<SettingOption<UiLanguage>>
        {
            new(UiLanguage.System, Strings.LanguageSystem),
            new(UiLanguage.Russian, Strings.LanguageRussian),
            new(UiLanguage.Ukrainian, Strings.LanguageUkrainian)
        };

        _selectedTheme = Themes[0];
        _selectedLanguage = Languages[0];
        _selectedDelimiter = Delimiters[0];
        _selectedUiLanguage = UiLanguages[0];
        LoadFromSettings();

        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !_isSaving);
        ResetCommand = new AsyncRelayCommand(ResetAsync, () => !_isSaving);
        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);
    }

    public ObservableCollection<SettingOption<AppTheme>> Themes { get; }

    public ObservableCollection<SettingOption<StopWordLanguage>> Languages { get; }

    public ObservableCollection<SettingOption<CsvDelimiter>> Delimiters { get; }

    public ObservableCollection<SettingOption<UiLanguage>> UiLanguages { get; }

    public ICommand SaveCommand { get; }

    public ICommand ResetCommand { get; }

    public ICommand OpenDataFolderCommand { get; }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public SettingOption<AppTheme> SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (!SetProperty(ref _selectedTheme, value) || value is null)
            {
                return;
            }

            ThemeService.Apply(value.Value);
        }
    }

    public SettingOption<StopWordLanguage> SelectedLanguage
    {
        get => _selectedLanguage;
        set => SetProperty(ref _selectedLanguage, value);
    }

    public SettingOption<CsvDelimiter> SelectedDelimiter
    {
        get => _selectedDelimiter;
        set => SetProperty(ref _selectedDelimiter, value);
    }

    public SettingOption<UiLanguage> SelectedUiLanguage
    {
        get => _selectedUiLanguage;
        set => SetProperty(ref _selectedUiLanguage, value);
    }

    /// <summary>True when the saved language differs from the one the window was built with.</summary>
    public bool IsRestartRequired => _settingsService.Current.UiLanguage != UiCulture.Language;

    public double FontSize
    {
        get => _fontSize;
        set
        {
            if (!SetProperty(ref _fontSize, Math.Clamp(value, AnalysisRules.MinFontSize,
                    AnalysisRules.MaxFontSize)))
            {
                return;
            }

            ThemeService.ApplyFontSize((int)Math.Round(_fontSize));
            OnPropertyChanged(nameof(FontSizeDisplay));
        }
    }

    public string FontSizeDisplay => ((int)Math.Round(_fontSize)).ToString(CultureInfo.CurrentCulture);

    public double TopCount
    {
        get => _topCount;
        set
        {
            if (SetProperty(ref _topCount, Math.Clamp(value, AnalysisRules.MinTopCount, AnalysisRules.MaxTopCount)))
            {
                OnPropertyChanged(nameof(TopCountDisplay));
            }
        }
    }

    public string TopCountDisplay => ((int)Math.Round(_topCount)).ToString(CultureInfo.CurrentCulture);

    public double MinimumFrequency
    {
        get => _minimumFrequency;
        set
        {
            if (SetProperty(ref _minimumFrequency,
                    Math.Clamp(value, AnalysisRules.MinMinimumFrequency, AnalysisRules.MaxMinimumFrequency)))
            {
                OnPropertyChanged(nameof(MinimumFrequencyDisplay));
            }
        }
    }

    public string MinimumFrequencyDisplay =>
        ((int)Math.Round(_minimumFrequency)).ToString(CultureInfo.CurrentCulture);

    public double ReadingSpeed
    {
        get => _readingSpeed;
        set
        {
            if (SetProperty(ref _readingSpeed,
                    Math.Clamp(value, AnalysisRules.MinReadingSpeed, AnalysisRules.MaxReadingSpeed)))
            {
                OnPropertyChanged(nameof(ReadingSpeedDisplay));
            }
        }
    }

    public string ReadingSpeedDisplay => ((int)Math.Round(_readingSpeed)).ToString(CultureInfo.CurrentCulture);

    public bool ExcludeStopWords
    {
        get => _excludeStopWords;
        set => SetProperty(ref _excludeStopWords, value);
    }

    public bool StoreDocumentPathInHistory
    {
        get => _storePath;
        set => SetProperty(ref _storePath, value);
    }

    public string DataFolder => _paths.RootDirectory;

    public override Task OnActivatedAsync(CancellationToken cancellationToken = default)
    {
        LoadFromSettings();
        return Task.CompletedTask;
    }

    private void LoadFromSettings()
    {
        var settings = _settingsService.Current;
        _selectedTheme = Themes.FirstOrDefault(option => option.Value == settings.Theme) ?? Themes[0];
        _selectedLanguage = Languages.FirstOrDefault(option => option.Value == settings.StopWordLanguage)
                            ?? Languages[0];
        _selectedDelimiter = Delimiters.FirstOrDefault(option => option.Value == settings.CsvDelimiter)
                             ?? Delimiters[0];
        _fontSize = settings.FontSize;
        _topCount = settings.TopCount;
        _minimumFrequency = settings.MinimumFrequency;
        _readingSpeed = settings.ReadingSpeedWordsPerMinute;
        _excludeStopWords = settings.ExcludeStopWords;
        _selectedUiLanguage = UiLanguages.FirstOrDefault(option => option.Value == settings.UiLanguage)
                              ?? UiLanguages[0];
        _storePath = settings.StoreDocumentPathInHistory;
        Status = Strings.SettingsIntro;

        OnPropertyChanged(nameof(SelectedTheme), nameof(SelectedLanguage), nameof(SelectedDelimiter),
            nameof(FontSize), nameof(FontSizeDisplay), nameof(TopCount), nameof(TopCountDisplay),
            nameof(MinimumFrequency), nameof(MinimumFrequencyDisplay), nameof(ReadingSpeed),
            nameof(ReadingSpeedDisplay), nameof(ExcludeStopWords), nameof(StoreDocumentPathInHistory),
            nameof(SelectedUiLanguage), nameof(IsRestartRequired));
    }

    private AppSettings BuildDraft() => _settingsService.Current with
    {
        Theme = SelectedTheme.Value,
        FontSize = (int)Math.Round(_fontSize),
        TopCount = (int)Math.Round(_topCount),
        MinimumFrequency = (int)Math.Round(_minimumFrequency),
        ReadingSpeedWordsPerMinute = (int)Math.Round(_readingSpeed),
        StopWordLanguage = SelectedLanguage.Value,
        ExcludeStopWords = _excludeStopWords,
        CsvDelimiter = SelectedDelimiter.Value,
        StoreDocumentPathInHistory = _storePath,
        UiLanguage = SelectedUiLanguage.Value
    };


    private async Task SaveAsync()
    {
        _isSaving = true;
        (SaveCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (ResetCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        try
        {
            await _settingsService.SaveAsync(BuildDraft()).ConfigureAwait(true);
            Status = Strings.StatusSettingsSaved;
            OnPropertyChanged(nameof(IsRestartRequired));

            if (IsRestartRequired)
            {
                var restart = await _dialogs
                    .ConfirmAsync(Strings.DialogRestartTitle, Strings.DialogRestartMessage,
                        Strings.CommandRestartNow, Strings.DialogCancel)
                    .ConfigureAwait(true);
                if (restart)
                {
                    RestartApplication();
                    return;
                }
            }
        }
        catch (Exception exception)
        {
            _logger.LogError("Could not save the settings.", exception);
            Status = ErrorMessages.ForException(exception);
            await _dialogs.ShowErrorAsync(Status).ConfigureAwait(true);
        }
        finally
        {
            _isSaving = false;
            (SaveCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            (ResetCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    private async Task ResetAsync()
    {
        var confirmed = await _dialogs.ConfirmAsync(Strings.DialogResetSettingsTitle,
            Strings.DialogResetSettingsMessage, Strings.CommandResetSettings, Strings.DialogCancel,
            destructive: true).ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        await _settingsService.SaveAsync(AppSettings.Default).ConfigureAwait(true);
        LoadFromSettings();
        ThemeService.Apply(_settingsService.Current.Theme);
        ThemeService.ApplyFontSize(_settingsService.Current.FontSize);
        Status = Strings.StatusSettingsSaved;
    }

    private void RestartApplication()
    {
        try
        {
            var executable = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(executable))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(executable)
                {
                    UseShellExecute = true
                });
            }

            System.Windows.Application.Current?.Shutdown();
        }
        catch (Exception exception)
        {
            _logger.LogError("Could not restart the application.", exception);
            _ = _dialogs.ShowErrorAsync(ErrorMessages.ForException(exception));
        }
    }

    private void OpenDataFolder()
    {
        try
        {
            _paths.EnsureCreated();
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = _paths.RootDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            _logger.LogError("Could not open the data folder.", exception);
            _ = _dialogs.ShowErrorAsync(ErrorMessages.ForException(exception));
        }
    }

    private static string LanguageLabel(StopWordLanguage language) => language switch
    {
        StopWordLanguage.English => Strings.LanguageEnglish,
        StopWordLanguage.Ukrainian => Strings.LanguageUkrainian,
        StopWordLanguage.Russian => Strings.LanguageRussian,
        StopWordLanguage.German => Strings.LanguageGerman,
        StopWordLanguage.French => Strings.LanguageFrench,
        StopWordLanguage.Spanish => Strings.LanguageSpanish,
        _ => Strings.LanguageNone
    };
}
