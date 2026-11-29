using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using TextScope.App.Cli;
using TextScope.App.Localization;
using TextScope.App.Services;
using TextScope.App.ViewModels;
using TextScope.Application.Localization;
using TextScope.Application.Services;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Infrastructure;
using TextScope.Infrastructure.Export;
using TextScope.Infrastructure.Files;
using TextScope.Infrastructure.Logging;
using TextScope.Infrastructure.Native;
using TextScope.Infrastructure.Persistence;
using TextScope.Infrastructure.Resources;

namespace TextScope.App;

/// <summary>
/// Application entry point and composition root. Every service is registered explicitly so
/// the dependency direction (Presentation -> Application/Infrastructure -> Core) stays visible.
/// </summary>
public partial class App : System.Windows.Application
{
    private ServiceProvider? _services;
    private FileLogger? _logger;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        var paths = new AppDataPaths();
        var logger = new FileLogger(paths);
        _logger = logger;
        logger.LogInformation($"TextScope {Core.AnalysisRules.ApplicationVersion} starting ({Environment.OSVersion}, .NET {Environment.Version})");

        if (CliRunner.IsCliInvocation(e.Args))
        {
            /* Non-interactive mode: same services, no window, exit code carries the result. */
            ServiceProvider? cliServices = null;
            try
            {
                cliServices = BuildServices(paths, logger);
                var cliSettings = cliServices.GetRequiredService<SettingsService>();
                PumpUntilCompleted(cliSettings.LoadAsync(), TimeSpan.FromSeconds(5));
                UiCulture.Apply(cliSettings.Current.UiLanguage);
                var exitCode = await CliRunner.RunAsync(e.Args, cliServices, logger).ConfigureAwait(true);
                Shutdown(exitCode);
            }
            catch (Exception exception)
            {
                logger.LogError("CLI invocation failed.", exception);
                Shutdown(CliRunner.ExitOperationFailed);
            }
            finally
            {
                cliServices?.Dispose();
            }

            return;
        }

        try
        {
            _services = BuildServices(paths, logger);

            /*
             * Settings are loaded before the window is created so the first frame already uses
             * the saved theme, font size and window placement (no flash, no size jump).
             */
            var settingsService = _services.GetRequiredService<SettingsService>();
            var loadTask = settingsService.LoadAsync();
            PumpUntilCompleted(loadTask, TimeSpan.FromSeconds(5));
            var settings = settingsService.Current;

            /* The culture must be set before the first view model reads a resource string. */
            UiCulture.Apply(settings.UiLanguage);

            ThemeService.Apply(settings.Theme);
            ThemeService.ApplyFontSize(settings.FontSize);

            var mainViewModel = _services.GetRequiredService<MainViewModel>();
            var window = new MainWindow { DataContext = mainViewModel };
            MainWindow = window;
            window.ApplyPlacement(settings);
            window.Show();

            await mainViewModel.InitializeAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            logger.LogError("Fatal startup failure.", exception);
            MessageBox.Show(ErrorMessages.ForException(exception), "TextScope", MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>
    /// Pumps the dispatcher until the task completes. Used for the short settings read that must
    /// be finished before the first frame is rendered.
    /// </summary>
    private static void PumpUntilCompleted(Task task, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            Thread.Sleep(5);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logger?.LogInformation("TextScope shutting down.");
        _services?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Composition root; internal so the UI smoke test uses the production wiring.</summary>
    internal static ServiceProvider BuildServices(AppDataPaths paths, IAppLogger logger)
    {
        var services = new ServiceCollection();

        /* Infrastructure */
        services.AddSingleton(paths);
        services.AddSingleton(logger);
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ITextAnalyzer, NativeTextAnalyzer>();
        services.AddSingleton<IStopWordProvider, StopWordProvider>();
        services.AddSingleton<ITextFileService, TextFileService>();
        services.AddSingleton<ISettingsRepository, JsonSettingsRepository>();
        services.AddSingleton<IHistoryRepository, JsonHistoryRepository>();
        services.AddSingleton<IReportExporter, TxtReportExporter>();
        services.AddSingleton<IReportExporter, CsvReportExporter>();

        /* Application services */
        services.AddSingleton<SettingsService>();
        services.AddSingleton<HistoryService>();
        services.AddSingleton<DocumentService>();
        services.AddSingleton<TextAnalysisService>();
        services.AddSingleton<ReportService>();

        /* Presentation */
        services.AddSingleton<IDialogService, WpfDialogService>();
        services.AddSingleton<AnalysisViewModel>();
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<AboutViewModel>();
        services.AddSingleton<MainViewModel>();

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.LogError("Unhandled dispatcher exception.", e.Exception);
        try
        {
            var dialogs = _services?.GetService<IDialogService>();
            var message = ErrorMessages.ForException(e.Exception);
            if (dialogs is not null)
            {
                dialogs.ShowErrorAsync(message).GetAwaiter().GetResult();
            }
            else
            {
                MessageBox.Show(message, "TextScope", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception handlerFailure)
        {
            _logger?.LogError("The exception handler itself failed.", handlerFailure);
        }

        /* A handled user-facing failure must not kill the window. */
        e.Handled = true;
    }

    private void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        _logger?.LogError("Unhandled domain exception.", e.ExceptionObject as Exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger?.LogError("Unobserved task exception.", e.Exception);
        e.SetObserved();
    }
}
