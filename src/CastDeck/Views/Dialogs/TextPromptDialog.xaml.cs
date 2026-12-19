using System.Windows;
using System.Windows.Input;
using CastDeck.Interop;

namespace CastDeck.Views.Dialogs;

public partial class TextPromptDialog : Window
{
    public TextPromptDialog(string title, string label, string? initialValue = null, string? hint = null, string confirmLabel = "Save")
    {
        InitializeComponent();
        Title = title;
        TxtLabel.Text = label;
        TxtValue.Text = initialValue ?? string.Empty;
        BtnSave.Content = confirmLabel;

        if (!string.IsNullOrWhiteSpace(hint))
        {
            TxtHint.Text = hint;
            TxtHint.Visibility = Visibility.Visible;
        }

        SourceInitialized += (_, _) => DwmTitleBar.Apply(this, "#0D131D");
        Loaded += (_, _) =>
        {
            TxtValue.Focus();
            TxtValue.SelectAll();
        };
    }

    public string Value => TxtValue.Text.Trim();

    public static string? Show(Window? owner, string title, string label, string? initialValue = null, string? hint = null, string confirmLabel = "Save")
    {
        var dialog = new TextPromptDialog(title, label, initialValue, hint, confirmLabel);
        if (owner is not null && owner.IsLoaded)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void TxtValue_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            DialogResult = true;
            e.Handled = true;
        }
    }
}
