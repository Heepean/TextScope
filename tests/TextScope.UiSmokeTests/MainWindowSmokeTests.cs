using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using TextScope.App;
using TextScope.App.Services;
using TextScope.App.ViewModels;
using TextScope.App.Views;
using TextScope.Core.Enums;
using TextScope.Infrastructure;
using TextScope.Infrastructure.Logging;
using Xunit;

namespace TextScope.UiSmokeTests;

/// <summary>
/// UI smoke test: loads the production composition root and the XAML of every page, drives the
/// view models exactly like the window does (commands, navigation, analysis through the real
/// native engine) and checks the resulting state and the persisted files.
/// <para>
/// A real <see cref="Window"/> is intentionally not shown here: creating and closing windows
/// inside a test host triggers WPF lifetime rules that are already covered by the automated
/// UI Automation run of the published application (tools\capture-screenshots.ps1) and by the
/// manual checklist in docs/TEST_PLAN.md. All XAML is still parsed, so missing resources,
/// broken templates or binding errors surface as exceptions.
/// </para>
/// </summary>
public sealed class MainWindowSmokeTests
{
    [Fact]
    public void Shell_Loads_Pages_Analyzes_AndPersistsState()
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

        /* The assertions below are written against the Russian resources, so the culture is
           pinned instead of depending on the display language of the build machine. */
        TextScope.App.Localization.UiCulture.Apply(UiLanguage.Russian);

        using var workspace = new TempDirectory();
        var paths = new AppDataPaths(workspace.Root);
        var logger = new FileLogger(paths);

        var application = new TextScope.App.App();
        application.InitializeComponent();

        var services = TextScope.App.App.BuildServices(paths, logger);
        try
        {
            var viewModel = services.GetRequiredService<MainViewModel>();

            /* --- shell and navigation ---------------------------------------------- */
            Assert.Equal(4, viewModel.Pages.Count);
            Assert.All(viewModel.Pages, page => Assert.False(string.IsNullOrWhiteSpace(page.Title)));
            Assert.All(viewModel.Pages, page => Assert.False(string.IsNullOrWhiteSpace(page.Description)));
            Assert.Contains("TextScope", viewModel.WindowTitle, StringComparison.Ordinal);

            WaitForTask(viewModel.InitializeAsync(), "MainViewModel.InitializeAsync");
            Assert.True(File.Exists(paths.SettingsFile), "settings.json was not created on the first run");

            /* Every page must load its XAML with the production resources. */
            foreach (var pageViewModel in new object[] { viewModel.Analysis, viewModel.History, viewModel.Settings, viewModel.About })
            {
                var view = CreateView(pageViewModel);
                Assert.NotNull(view);
            }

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
            /* The status text is localised, so only its presence is asserted here; the exact
               wording per language is covered by the UI Automation screenshots. */
            Assert.False(string.IsNullOrWhiteSpace(viewModel.StatusMessage));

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

            /* --- settings, theme and language --------------------------------------- */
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
            Assert.Contains("\"uiLanguage\"", settingsJson, StringComparison.Ordinal);

            viewModel.ToggleTheme();
            Pump();
            Assert.Equal(AppTheme.Light, ThemeService.CurrentTheme);

            /* --- about page ----------------------------------------------------------- */
            viewModel.SelectedPage = viewModel.Pages[3];
            Pump();
            Assert.Equal("TextScope", viewModel.About.AppName);
            Assert.Contains("TextScope.Native", viewModel.About.EngineDisplay, StringComparison.Ordinal);
            Assert.NotEmpty(viewModel.About.ThirdParty);
            Assert.NotEmpty(viewModel.About.Technologies);

            /* --- window placement is persisted through the same view model ----------- */
            WaitForTask(viewModel.SaveWindowPlacementAsync(1200, 800, 40, 30, false), "SaveWindowPlacementAsync");
            var afterPlacement = File.ReadAllText(paths.SettingsFile);
            Assert.Contains("\"windowWidth\": 1200", afterPlacement, StringComparison.Ordinal);
            Assert.Contains("\"windowHeight\": 800", afterPlacement, StringComparison.Ordinal);

            /* --- the document is still marked as modified ---------------------------- */
            viewModel.SelectedPage = viewModel.Pages[0];
            Pump();
            Assert.True(viewModel.Analysis.HasUnsavedChanges);
        }
        finally
        {
            services.Dispose();
        }
    }

    private static UserControl? CreateView(object viewModel)
    {
        return viewModel switch
        {
            AnalysisViewModel analysis => new AnalysisView { DataContext = analysis },
            HistoryViewModel history => new HistoryView { DataContext = history },
            SettingsViewModel settings => new SettingsView { DataContext = settings },
            AboutViewModel about => new AboutView { DataContext = about },
            _ => null
        };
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
