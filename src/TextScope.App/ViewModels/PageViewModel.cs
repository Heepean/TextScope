using System.Globalization;
using System.Windows.Media;

namespace TextScope.App.ViewModels;

/// <summary>Base class for the four navigation pages.</summary>
public abstract class PageViewModel : ObservableObject
{
    protected PageViewModel(string title, string description, string iconResourceKey)
    {
        Title = title;
        Description = description;
        IconResourceKey = iconResourceKey;
    }

    public string Title { get; }

    public string Description { get; }

    /// <summary>Key of a Geometry resource in Themes/Controls.xaml.</summary>
    public string IconResourceKey { get; }

    /// <summary>Called every time the page becomes visible; pages refresh their data here.</summary>
    public virtual Task OnActivatedAsync(CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

/// <summary>One entry of the left navigation list.</summary>
public sealed class NavigationItemViewModel : ObservableObject
{
    public NavigationItemViewModel(PageViewModel page, Geometry icon)
    {
        Page = page;
        Icon = icon;
    }

    public PageViewModel Page { get; }

    public Geometry Icon { get; }

    public string Title => Page.Title;

    public string Description => Page.Description;
}

/// <summary>A single statistic card on the analysis page.</summary>
public sealed class StatisticCardViewModel
{
    public StatisticCardViewModel(string label, string value, string hint = "")
    {
        Label = label;
        Value = value;
        Hint = hint;
    }

    public string Label { get; }

    public string Value { get; }

    public string Hint { get; }

    public static StatisticCardViewModel FromCount(string label, long value, string hint = "")
        => new(label, value.ToString("N0", CultureInfo.CurrentCulture), hint);

    public static StatisticCardViewModel FromValue(string label, string value, string hint = "")
        => new(label, value, hint);
}
