/* These read-only properties are bound by XAML, so they must stay instance members even
   though they do not touch instance state (CA1822). */
#pragma warning disable CA1822

using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using TextScope.App.Commands;
using TextScope.App.Localization;
using TextScope.App.Services;
using TextScope.Application.Localization;
using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Models;
using TextScope.Infrastructure;

namespace TextScope.App.ViewModels;

/// <summary>A third party component shown on the About page.</summary>
public sealed record ThirdPartyComponent(string Name, string Version, string License, string Usage);

/// <summary>About page: identity, technologies, licences and local data locations.</summary>
public sealed class AboutViewModel : PageViewModel
{
    private readonly IAppLogger _logger;
    private readonly AppDataPaths _paths;
    private readonly IDialogService _dialogs;
    private readonly ITextAnalyzer _analyzer;

    public AboutViewModel(IAppLogger logger, AppDataPaths paths, IDialogService dialogs, ITextAnalyzer analyzer)
        : base(Strings.NavAbout, Strings.NavAboutDescription, "IconAbout")
    {
        _logger = logger;
        _paths = paths;
        _dialogs = dialogs;
        _analyzer = analyzer;

        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);

        Technologies = new ObservableCollection<string>
        {
            Strings.TechWpf,
            Strings.TechNative,
            Strings.TechInterop,
            Strings.TechIcu,
            Strings.TechJson,
            Strings.TechMvvm,
            Strings.TechStorage
        };

        ThirdParty = new ObservableCollection<ThirdPartyComponent>
        {
            new("ICU4C (International Components for Unicode)", "79.1", "Unicode License v3",
                "Сегментация слов и предложений, свойства Unicode, NFC, case folding"),
            new("nlohmann/json", "3.12.0", "MIT", "Разбор и сериализация JSON в нативном движке"),
            new("Microsoft.Extensions.DependencyInjection", "10.0.0", "MIT", "Контейнер зависимостей в приложении"),
            new("xUnit", "2.9.3", "Apache-2.0", "Модульные и интеграционные тесты C#"),
            new("Microsoft.NET.Test.Sdk", "17.14.1", "MIT", "Инфраструктура запуска тестов"),
            new("vcpkg", "2026-10-29", "MIT", "Менеджер зависимостей для ICU и nlohmann/json"),
            new("Inno Setup", "6.x", "Inno Setup License", "Сборка установщика Windows (только на этапе сборки)")
        };
    }

    public ObservableCollection<string> Technologies { get; }

    public ObservableCollection<ThirdPartyComponent> ThirdParty { get; }

    public ICommand OpenDataFolderCommand { get; }

    public string AppName => AnalysisRules.ApplicationName;

    public string VersionDisplay =>
        $"{AnalysisRules.ApplicationVersion} ({(Environment.Is64BitProcess ? "x64" : "x86")})";

    public string AboutDescription => Strings.AboutDescription;

    public string DataFolder => _paths.RootDirectory;

    public string LogFile => _paths.LogFile;

    public string EngineDisplay
    {
        get
        {
            try
            {
                var info = _analyzer.EngineInfo;
                return $"{info.Name} {info.Version} · API {info.ApiVersion}";
            }
            catch (TextScopeException exception)
            {
                return ErrorMessages.ForException(exception);
            }
            catch (Exception exception) when (exception is DllNotFoundException or BadImageFormatException
                                                   or EntryPointNotFoundException)
            {
                return ErrorMessages.For(Core.Enums.AppErrorCode.NativeLibraryMissing);
            }
        }
    }

    public string UnicodeDisplay
    {
        get
        {
            try
            {
                var info = _analyzer.EngineInfo;
                return $"{info.UnicodeLibrary} {info.UnicodeVersion}".Trim();
            }
            catch (Exception)
            {
                return Strings.Unavailable;
            }
        }
    }

    public string RuntimeDisplay =>
        string.Format(CultureInfo.InvariantCulture, ".NET {0}", Environment.Version);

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
}
