using System.Windows;
using CastDeck.Interop;

namespace CastDeck.Views.Dialogs;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, string confirmLabel = "Confirm", bool danger = false)
    {
        InitializeComponent();
        Title = title;
        TxtMessage.Text = message;
        BtnConfirm.Content = confirmLabel;
        if (danger)
        {
            BtnConfirm.Style = (Style)FindResource("DangerButton");
        }

        SourceInitialized += (_, _) => DwmTitleBar.Apply(this, "#0D131D");
    }

    public static bool Show(Window? owner, string title, string message, string confirmLabel = "Confirm", bool danger = false)
    {
        var dialog = new ConfirmDialog(title, message, confirmLabel, danger);
        if (owner is not null && owner.IsLoaded)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
