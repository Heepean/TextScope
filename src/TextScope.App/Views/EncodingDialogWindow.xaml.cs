using System.Windows;
using System.Windows.Controls;
using TextScope.App.Localization;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.App.Views;

/// <summary>One selectable encoding candidate with a decoded preview.</summary>
public sealed class EncodingOptionView
{
    public EncodingOptionView(TextEncodingChoice choice, string name, string sample)
    {
        Choice = choice;
        Name = name;
        Sample = sample;
    }

    public TextEncodingChoice Choice { get; }

    public string Name { get; }

    public string Sample { get; }
}

/// <summary>
/// Shown when a TXT file has no BOM and is not valid UTF-8: the user picks the encoding and
/// sees what the first bytes look like in each variant.
/// </summary>
public partial class EncodingDialogWindow : Window
{
    private EncodingDialogWindow()
    {
        InitializeComponent();
    }

    public TextEncodingChoice? SelectedChoice { get; private set; }

    public static TextEncodingChoice? Show(string fileName, IReadOnlyList<EncodingFallback> fallbacks)
    {
        var dialog = new EncodingDialogWindow();
        dialog.TitleText.Text = Strings.DialogEncodingTitle;
        dialog.MessageText.Text = Strings.Format("DialogEncodingMessage", fileName);

        dialog.OptionsList.ItemsSource = fallbacks
            .Select(fallback => new EncodingOptionView(fallback.Choice,
                Strings.Get(fallback.DisplayNameKey), fallback.Sample))
            .ToArray();
        dialog.OptionsList.SelectedIndex = 0;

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
        return dialog.SelectedChoice;
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (OptionsList.SelectedItem is not EncodingOptionView option)
        {
            return;
        }

        SelectedChoice = option.Choice;
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        SelectedChoice = null;
        DialogResult = false;
        Close();
    }
}
