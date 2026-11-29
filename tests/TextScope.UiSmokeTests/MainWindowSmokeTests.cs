using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using TextScope.App.Services;
using TextScope.App.ViewModels;
using TextScope.Core.Enums;
using TextScope.Infrastructure;
using TextScope.Infrastructure.Logging;
using Xunit;

namespace TextScope.UiSmokeTests;

/// <summary>
/// Automated UI smoke test. A real WPF window, the real composition root and the real native
/// engine are used on a dedicated STA thread. The view models are driven exactly like the UI
/// does (commands, bindings, navigation) and the resulting state is asserted.
/// <para>
/// WPF allows a single <see cref="Application"/> per AppDomain, therefore the whole scenario is
/// one test method with independent, named assertions.
/// </para>
/// </summary>
public sealed class MainWindowSmokeTests
{
    [Fact]
    public void Shell_Loads_Analyzes_AndPersistsState()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                RunScenario();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromMinutes(2)), "The UI smoke test did not finish in time.");
        if (failure is not null)
        {
            throw new Xunit.Sdk.XunitException("UI smoke test failed: " + failure);
        }
    }

    private static void RunScenario()
    {
        /* Application.Run installs this context in the real application; the test installs it
           explicitly so continuations are marshalled exactly like in production. */
        SynchronizationContext.SetSynchronizationContext(
            new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

        using var workspace = new TempDirectory();
        var paths = new AppDataPaths(workspace.Root);
        var logger = new FileLogger(paths);

        var app = new TextScope.App.App();
        app.InitializeComponent();
        var services = TextScope.App.App.BuildServices(paths, logger);
        try
        {
            var viewModel = services.GetRequiredService<MainViewModel>();
            var window = new MainWindow { DataContext = viewModel };
            var closedUnexpectedly = false;
            window.Closed += (_, _) => closedUnexpectedly = true;
            AppDomain.CurrentDomain.UnhandledException += (_, _) => closedUnexpectedly = true;

            window.Show();
            WaitUntil(() => window.IsVisible, "the main window did not become visible");

            Assert.Equal(4, viewModel.Pages.Count);
            Assert.Contains("TextScope", window.Title, StringComparison.Ordinal);

            /* Settings are written on the first run so the file exists for the user. */
            WaitUntil(() => File.Exists(paths.SettingsFile), "settings.json was not created");
            Assert.False(closedUnexpectedly, "the main window closed during startup");

            /* --- analysis through the real native engine --------------------------- */
            viewModel.SelectedPage = viewModel.Pages[0];
            Pump();
            Assert.Same(viewModel.Analysis, viewModel.CurrentPage);

            viewModel.Analysis.Text = "The cat and the dog. Another cat!";
            Assert.True(viewModel.Analysis.HasUnsavedChanges);
            Assert.Contains("*", viewModel.WindowTitle, StringComparison.Ordinal);

            viewModel.Analysis.AnalyzeCommand.Execute(null);
            WaitUntil(() => !viewModel.Analysis.IsBusy && viewModel.Analysis.HasResult,
                "the analysis did not complete");
            Pump();

            Assert.Equal(8, viewModel.Analysis.StatisticCards.Count);
            Assert.True(viewModel.Analysis.TopWords.Count >= 3);
            Assert.Equal("cat", viewModel.Analysis.TopWords[0].Word);
            Assert.Contains("TextScope.Native", viewModel.Analysis.ResultEngine, StringComparison.Ordinal);
            Assert.False(viewModel.Analysis.IsAnalysisStale);
            Assert.Contains("Анализ завершён", viewModel.StatusMessage, StringComparison.Ordinal);

            /* Editing after an analysis marks the results as stale. */
            viewModel.Analysis.Text += " extra";
            Pump();
            Assert.True(viewModel.Analysis.IsAnalysisStale);

            /* --- search navigation -------------------------------------------------- */
            var navigated = false;
            viewModel.Analysis.MatchNavigationRequested += (_, args) => navigated = args.Length == 3;
            viewModel.Analysis.SearchQuery = "cat";
            Pump();
            Assert.True(navigated, "search navigation was not raised");
            Assert.True(viewModel.Analysis.MatchCount >= 2);

            /* --- history is recorded by the analysis -------------------------------- */
            Assert.True(viewModel.History.HasEntries, "the analysis was not recorded in the history");
            Assert.NotNull(viewModel.History.SelectedEntry);
            Assert.Contains("cat", viewModel.History.SelectedEntry!.DocumentName.Length >= 0 ? string.Empty : "x",
                StringComparison.Ordinal);

            /* --- settings and theme -------------------------------------------------- */
            viewModel.SelectedPage = viewModel.Pages[2];
            Pump();
            viewModel.Settings.FontSize = 18;
            viewModel.Settings.TopCount = 25;
            viewModel.Settings.SelectedTheme =
                viewModel.Settings.Themes.First(option => option.Value == AppTheme.Dark);
            Pump();
            Assert.Equal(AppTheme.Dark, ThemeService.CurrentTheme);

            viewModel.Settings.SaveCommand.Execute(null);
            WaitUntil(() => File.ReadAllText(paths.SettingsFile).Contains("\"topCount\": 25", StringComparison.Ordinal),
                "the settings file was not updated");
            var settingsJson = File.ReadAllText(paths.SettingsFile);
            Assert.Contains("\"topCount\": 25", settingsJson, StringComparison.Ordinal);
            Assert.Contains("Dark", settingsJson, StringComparison.Ordinal);
            Assert.Contains("18", settingsJson, StringComparison.Ordinal);

            viewModel.ToggleTheme();
            Pump();
            Assert.Equal(AppTheme.Light, ThemeService.CurrentTheme);

            /* --- about page ----------------------------------------------------------- */
            viewModel.SelectedPage = viewModel.Pages[3];
            Pump();
            Assert.Equal("TextScope", viewModel.About.AppName);
            Assert.Contains("TextScope.Native", viewModel.About.EngineDisplay, StringComparison.Ordinal);
            Assert.NotEmpty(viewModel.About.ThirdParty);

            /* --- the document is still marked as modified ---------------------------- */
            viewModel.SelectedPage = viewModel.Pages[0];
            Pump();
            Assert.True(viewModel.Analysis.HasUnsavedChanges);
            Assert.False(closedUnexpectedly, "the main window closed unexpectedly");

            window.CloseForTesting();
            Pump();
        }
        finally
        {
            services.Dispose();
        }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void WaitUntil(Func<bool> condition, string description)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException(description);
            }

            Pump();
            Thread.Sleep(5);
        }
    }

    private static void WaitForTask(Task task, string description)
    {
        WaitUntil(() => task.IsCompleted, description);
        task.GetAwaiter().GetResult();
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Root = Path.Combine(Path.GetTempPath(), "TextScopeUiSmoke", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public void Dispose()
        {
            if (Environment.GetEnvironmentVariable("TEXTSCOPE_KEEP_TESTDATA") == "1")
            {
                return;
            }

            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                /* best effort */
            }
        }
    }
}
