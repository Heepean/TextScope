using System.Windows;
using System.Windows.Input;
using TextScope.App.Localization;

namespace TextScope.App.Views;

/// <summary>
/// Small themed dialog used for confirmations and messages. Returns 0 for the primary button,
/// 1 for the secondary button and 2 for cancel / window close.
/// </summary>
public partial class DialogWindow : Window
{
    private DialogWindow()
    {
        InitializeComponent();
    }

    public int Result { get; private set; } = 2;

    public static int Show(string title, string message, string primaryText, string? secondaryText = null,
        string? cancelText = null, bool destructive = false)
    {
        var dialog = new DialogWindow();
        dialog.TitleText.Text = title;
        dialog.MessageText.Text = message;
        dialog.PrimaryButton.Content = primaryText;
        dialog.PrimaryButton.Style = (Style)(dialog.TryFindResource(destructive ? "DangerButton" : "AccentButton")
                                             ?? dialog.PrimaryButton.Style);

        if (secondaryText is null)
        {
            dialog.SecondaryButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            dialog.SecondaryButton.Content = secondaryText;
            dialog.SecondaryButton.Visibility = Visibility.Visible;
        }

        if (cancelText is null)
        {
            dialog.CancelButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            dialog.CancelButton.Content = cancelText;
            dialog.CancelButton.Visibility = Visibility.Visible;
        }

        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null && !ReferenceEquals(owner, dialog) && owner.IsVisible)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.ShowDialog();
        return dialog.Result;
    }

    public static void ShowMessage(string title, string message)
    {
        Show(title, message, Strings.DialogOk);
    }

    private void OnPrimaryClick(object sender, RoutedEventArgs e) => CloseWith(0);

    private void OnSecondaryClick(object sender, RoutedEventArgs e) => CloseWith(1);

    private void OnCancelClick(object sender, RoutedEventArgs e) => CloseWith(2);

    private void CloseWith(int result)
    {
        Result = result;
        DialogResult = result == 2 ? false : true;
        Close();
    }

    private void OnBorderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                /* The mouse was released before the drag started. */
            }
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CloseWith(2);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }
}
