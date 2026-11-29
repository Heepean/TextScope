using System.IO;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TextScope.App.Services;
using TextScope.App.ViewModels;
using TextScope.App.Views;
using TextScope.Core.Models;

namespace TextScope.App;

/// <summary>
/// Shell window: navigation, command bar, status bar, drag and drop, the unsaved changes guard
/// and the responsive window placement (size, position and maximised state are persisted).
/// </summary>
public partial class MainWindow : Window
{
    private const double DefaultMaximumWidth = 1440;
    private const double DefaultMaximumHeight = 920;
    private const double WorkingAreaUsage = 0.92;

    private bool _allowClose;
    private bool _closingConfirmed;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeService.ApplyWindowChrome(this, ThemeService.CurrentTheme);
    }

    /// <summary>
    /// Sizes and positions the window so it always fits the current desktop: a saved placement
    /// is reused when it is still (mostly) on screen, otherwise the window is centred and sized
    /// relative to the working area. This keeps the application usable from 1024x768 up to 4K
    /// and at any DPI scaling.
    /// </summary>
    public void ApplyPlacement(AppSettings settings)
    {
        var workArea = SystemParameters.WorkArea;
        var width = settings.WindowWidth > 0
            ? settings.WindowWidth
            : Math.Min(DefaultMaximumWidth, workArea.Width * WorkingAreaUsage);
        var height = settings.WindowHeight > 0
            ? settings.WindowHeight
            : Math.Min(DefaultMaximumHeight, workArea.Height * WorkingAreaUsage);

        width = Math.Clamp(width, Math.Min(MinWidth, workArea.Width), workArea.Width);
        height = Math.Clamp(height, Math.Min(MinHeight, workArea.Height), workArea.Height);
        Width = width;
        Height = height;

        if (settings.WindowLeft != 0 || settings.WindowTop != 0)
        {
            var virtualScreen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            var candidate = new Rect(settings.WindowLeft, settings.WindowTop, width, height);
            var visible = Rect.Intersect(candidate, virtualScreen);
            if (!visible.IsEmpty && visible.Width >= 160 && visible.Height >= 120)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = settings.WindowLeft;
                Top = settings.WindowTop;
                return;
            }
        }

        CenterOnWorkArea(workArea, width, height);
        if (settings.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>Closes the window without the unsaved-changes prompt (used by the UI smoke test).</summary>
    internal void CloseForTesting()
    {
        _allowClose = true;
        Close();
    }

    private void CenterOnWorkArea(Rect workArea, double width, double height)
    {
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = workArea.Left + Math.Max(0, (workArea.Width - width) / 2);
        Top = workArea.Top + Math.Max(0, (workArea.Height - height) / 2);
    }

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: not null } button)
        {
            button.ContextMenu.PlacementTarget = button;
            button.ContextMenu.IsOpen = true;
        }
    }

    private void OnFileDragOver(object sender, DragEventArgs e)
    {
        e.Effects = TryGetDroppedFile(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnFileDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var file = TryGetDroppedFile(e);
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (file is null)
        {
            await viewModel.ReportDroppedFileProblemAsync().ConfigureAwait(true);
            return;
        }

        await viewModel.Analysis.OpenDroppedFileAsync(file).ConfigureAwait(true);
    }

    private static string? TryGetDroppedFile(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return null;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
        {
            return null;
        }

        var file = files[0];
        return string.Equals(Path.GetExtension(file), ".txt", StringComparison.OrdinalIgnoreCase) ? file : null;
    }

    private async void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose || _closingConfirmed || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        e.Cancel = true;
        if (!await viewModel.Analysis.ConfirmCloseAsync().ConfigureAwait(true))
        {
            return;
        }

        _closingConfirmed = true;
        await SavePlacementAsync(viewModel).ConfigureAwait(true);
        /* A window cannot be closed synchronously from inside its own cancelled Closing event,
           so the second close attempt is queued for the next dispatcher pass. */
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Close));
    }

    private async Task SavePlacementAsync(MainViewModel viewModel)
    {
        try
        {
            var bounds = WindowState == WindowState.Normal
                ? new Rect(Left, Top, Width, Height)
                : RestoreBounds;
            if (bounds.Width <= 0 || bounds.Height <= 0 || double.IsNaN(bounds.Width) ||
                double.IsInfinity(bounds.Width))
            {
                return;
            }

            await viewModel
                .SaveWindowPlacementAsync(bounds.Width, bounds.Height, bounds.Left, bounds.Top,
                    WindowState == WindowState.Maximized)
                .ConfigureAwait(true);
        }
        catch (Exception)
        {
            /* Never block closing because the placement could not be stored. */
        }
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (viewModel.SelectedPage.Page != viewModel.Analysis)
        {
            viewModel.SelectedPage = viewModel.Pages[0];
            _ = Dispatcher.BeginInvoke(new Action(FocusSearchBox), DispatcherPriority.Loaded);
        }
        else
        {
            FocusSearchBox();
        }

        e.Handled = true;
    }

    private void FocusSearchBox()
    {
        var view = FindVisualChild<AnalysisView>(this);
        view?.FocusSearch();
    }

    private static T? FindVisualChild<T>(DependencyObject root) where T : DependencyObject
    {
        var children = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < children; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                return match;
            }

            var nested = FindVisualChild<T>(child);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }
}
