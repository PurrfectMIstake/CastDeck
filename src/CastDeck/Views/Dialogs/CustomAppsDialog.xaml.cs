using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CastDeck.Interop;
using CastDeck.Services;
using CastDeck.ViewModels;

namespace CastDeck.Views.Dialogs;

public partial class CustomAppsDialog : Window
{
    private readonly MainViewModel _viewModel;
    private bool _busy;

    public CustomAppsDialog(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        SourceInitialized += (_, _) => DwmTitleBar.Apply(this, "#0D131D");
        Loaded += (_, _) => TxtName.Focus();

        IconPicker.ItemsSource = AppIcons.CustomOptions;
        IconPicker.SelectedIndex = 0;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        TxtName.IsEnabled = !busy;
        TxtPackage.IsEnabled = !busy;
        IconPicker.IsEnabled = !busy;
        BtnAdd.IsEnabled = !busy;
        Mouse.OverrideCursor = busy ? Cursors.Wait : null;
    }

    private void ShowStatus(string message, bool error)
    {
        TxtStatus.Text = message;
        TxtStatus.Foreground = error ? UiBrushes.Red : UiBrushes.Green;
        TxtStatus.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var iconKey = (IconPicker.SelectedItem as AppIconOption)?.Key;
            var (success, message) = await _viewModel.AddCustomAppAsync(TxtName.Text, TxtPackage.Text, iconKey);
            if (success)
            {
                TxtName.Text = string.Empty;
                TxtPackage.Text = string.Empty;
                IconPicker.SelectedIndex = 0;
                ShowStatus($"{message} It's now available on the Cast page.", error: false);
                TxtName.Focus();
            }
            else
            {
                ShowStatus(message, error: true);
            }
        }
        catch (Exception ex)
        {
            ShowStatus($"Couldn't add the custom app: {ex.Message}", error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || sender is not Button { DataContext: ServiceViewModel service })
        {
            return;
        }

        var confirmed = ConfirmDialog.Show(
            this,
            "Remove custom app",
            $"Remove “{service.Name}” from your catalog? This doesn't uninstall it from any TV.",
            "Remove",
            danger: true);
        if (!confirmed)
        {
            return;
        }

        SetBusy(true);
        try
        {
            await _viewModel.RemoveCustomAppAsync(service);
            ShowStatus($"Removed {service.Name} from your catalog.", error: false);
        }
        catch (Exception ex)
        {
            ShowStatus($"Couldn't remove the custom app: {ex.Message}", error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void Field_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Add_Click(sender, e);
            e.Handled = true;
        }
    }
}
