using System.Windows;
using System.Windows.Controls;
using TextScope.App.ViewModels;

namespace TextScope.App.Views;

/// <summary>
/// Analysis page view. Besides the bindings it owns three pieces of view-only behaviour:
/// selecting a search match in the editor, focusing the search box with Ctrl+F, and the
/// responsive layout that stacks the editor above the results when the page is narrow.
/// </summary>
public partial class AnalysisView : UserControl
{
    /// <summary>Below this width the two panes are stacked instead of placed side by side.</summary>
    private const double StackedLayoutThreshold = 980;

    private AnalysisViewModel? _viewModel;
    private bool _isStacked;

    public AnalysisView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Unloaded += (_, _) => Detach();
    }

    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Detach();
        _viewModel = e.NewValue as AnalysisViewModel;
        if (_viewModel is not null)
        {
            _viewModel.MatchNavigationRequested += OnMatchNavigationRequested;
        }
    }

    private void Detach()
    {
        if (_viewModel is not null)
        {
            _viewModel.MatchNavigationRequested -= OnMatchNavigationRequested;
            _viewModel = null;
        }
    }

    private void OnMatchNavigationRequested(object? sender, MatchNavigationEventArgs e)
    {
        if (Editor.Text.Length < e.Start + e.Length)
        {
            return;
        }

        Editor.Focus();
        Editor.Select(e.Start, e.Length);
        var line = Editor.GetLineIndexFromCharacterIndex(e.Start);
        if (line >= 0)
        {
            Editor.ScrollToLine(line);
        }
    }

    private void OnLayoutSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged)
        {
            ApplyLayoutMode(e.NewSize.Width);
        }
    }

    /// <summary>
    /// Switches between "editor | results" and "editor above results" so the page stays usable
    /// on small screens, narrow windows and high DPI scaling (where the effective width in DIPs
    /// is small).
    /// </summary>
    private void ApplyLayoutMode(double width)
    {
        var shouldStack = width < StackedLayoutThreshold;
        if (shouldStack == _isStacked)
        {
            return;
        }

        _isStacked = shouldStack;

        LayoutGrid.ColumnDefinitions.Clear();
        LayoutGrid.RowDefinitions.Clear();

        if (shouldStack)
        {
            LayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            LayoutGrid.RowDefinitions.Add(new RowDefinition
            {
                Height = new GridLength(0.9, GridUnitType.Star),
                MinHeight = 170
            });
            LayoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            LayoutGrid.RowDefinitions.Add(new RowDefinition
            {
                Height = new GridLength(1.3, GridUnitType.Star),
                MinHeight = 220
            });

            Place(EditorCard, row: 0, column: 0);
            Place(Splitter, row: 1, column: 0);
            Place(ResultsScroll, row: 2, column: 0);
            ResultsScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;

            Splitter.Width = double.NaN;
            Splitter.Height = 8;
            Splitter.HorizontalAlignment = HorizontalAlignment.Stretch;
            Splitter.VerticalAlignment = VerticalAlignment.Stretch;
            Splitter.ResizeDirection = GridResizeDirection.Rows;
            Splitter.ResizeBehavior = GridResizeBehavior.PreviousAndNext;
        }
        else
        {
            LayoutGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
                MinWidth = 320
            });
            LayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            LayoutGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1.15, GridUnitType.Star),
                MinWidth = 360
            });
            LayoutGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Place(EditorCard, row: 0, column: 0);
            Place(Splitter, row: 0, column: 1);
            Place(ResultsScroll, row: 0, column: 2);
            ResultsScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;

            Splitter.Width = 10;
            Splitter.Height = double.NaN;
            Splitter.HorizontalAlignment = HorizontalAlignment.Stretch;
            Splitter.VerticalAlignment = VerticalAlignment.Stretch;
            Splitter.ResizeDirection = GridResizeDirection.Columns;
            Splitter.ResizeBehavior = GridResizeBehavior.PreviousAndNext;
        }
    }

    private static void Place(UIElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
    }
}
