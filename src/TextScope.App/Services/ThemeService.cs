using System.Windows;
using System.Windows.Media;
using TextScope.Core.Enums;

namespace TextScope.App.Services;

/// <summary>
/// Applies the light or dark theme and the editor font size. Theme resources live in
/// Themes/Light.xaml and Themes/Dark.xaml; swapping the first merged dictionary together with
/// DynamicResource everywhere makes the switch instant and keeps the palette in one place.
/// </summary>
public static class ThemeService
{
    private const string EditorFontSizeKey = "EditorFontSize";
    private const string UiScaleKey = "UiScale";

    /// <summary>Theme currently applied to the whole application.</summary>
    public static AppTheme CurrentTheme { get; private set; } = AppTheme.Light;

    public static void Apply(AppTheme theme)
    {
        CurrentTheme = theme;
        var application = System.Windows.Application.Current;
        if (application is null)
        {
            return;
        }

        /* An absolute pack URI keeps the lookup working no matter which assembly started the
           process (the application itself or the automated UI smoke test). */
        var assemblyName = typeof(ThemeService).Assembly.GetName().Name;
        var source = theme == AppTheme.Dark
            ? $"pack://application:,,,/{assemblyName};component/Themes/Dark.xaml"
            : $"pack://application:,,,/{assemblyName};component/Themes/Light.xaml";
        var dictionary = new ResourceDictionary { Source = new Uri(source, UriKind.Absolute) };
        var merged = application.Resources.MergedDictionaries;

        if (merged.Count == 0)
        {
            merged.Add(dictionary);
        }
        else
        {
            merged[0] = dictionary;
        }

        ApplyWindowChrome(theme);
    }

    public static void ApplyFontSize(int fontSize)
    {
        var application = System.Windows.Application.Current;
        if (application is null)
        {
            return;
        }

        application.Resources[EditorFontSizeKey] = (double)Math.Clamp(fontSize, 11, 32);
        application.Resources[UiScaleKey] = Math.Clamp(fontSize / 14.0, 0.8, 2.0);
    }

    /// <summary>Dark title bar and rounded corners on Windows 11 (best effort, never fails).</summary>
    public static void ApplyWindowChrome(AppTheme theme)
    {
        var windows = System.Windows.Application.Current?.Windows;
        if (windows is null)
        {
            return;
        }

        var snapshot = new List<Window>(windows.Count);
        foreach (Window window in windows)
        {
            snapshot.Add(window);
        }

        foreach (var window in snapshot)
        {
            ApplyWindowChrome(window, theme);
        }
    }

    public static void ApplyWindowChrome(Window window, AppTheme theme)
    {
        if (window is null)
        {
            return;
        }

        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            /* DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33,
               DWMWA_CAPTION_COLOR = 35. Older Windows builds simply ignore unknown attributes. */
            var dark = theme == AppTheme.Dark ? 1 : 0;
            _ = NativeMethods.DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));

            var corner = 2; /* DWMWCP_ROUND */
            _ = NativeMethods.DwmSetWindowAttribute(handle, 33, ref corner, sizeof(int));

            var captionColor = theme == AppTheme.Dark ? 0x00202020 : 0x00F3F3F3;
            _ = NativeMethods.DwmSetWindowAttribute(handle, 35, ref captionColor, sizeof(int));
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException
                                               or ArgumentException)
        {
            /* Older Windows builds: keep the default chrome. */
        }
    }

    public static Window? MainWindow => System.Windows.Application.Current?.MainWindow;

    public static T? FindResource<T>(string key) where T : class
        => System.Windows.Application.Current?.TryFindResource(key) as T;

    private static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("dwmapi.dll", ExactSpelling = true)]
        internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
