using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CastDeck.Interop;
using CastDeck.Services;
using CastDeck.ViewModels;

namespace CastDeck.Views.Dialogs;

public partial class AddTvDialog : Window
{
    private enum Tone
    {
        Info,
        Success,
        Error,
    }

    private readonly MainViewModel _viewModel;
    private readonly bool _focusCode;
    private bool _busy;

    public AddTvDialog(MainViewModel viewModel, string? host = null, string? port = null, bool focusCode = false)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _focusCode = focusCode;

        if (!string.IsNullOrWhiteSpace(host))
        {
            TxtHost.Text = host.Trim();
        }

        if (!string.IsNullOrWhiteSpace(port))
        {
            if (focusCode)
            {
                TxtPairPort.Text = port.Trim();
            }
            else
            {
                TxtConnectPort.Text = port.Trim();
            }
        }

        SourceInitialized += (_, _) => DwmTitleBar.Apply(this, "#0D131D");
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtHost.Text))
        {
            TxtHost.Focus();
        }
        else if (_focusCode)
        {
            TxtCode.Focus();
        }
        else if (string.IsNullOrWhiteSpace(TxtConnectPort.Text))
        {
            TxtConnectPort.Focus();
        }
        else
        {
            BtnConnect.Focus();
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        TxtHost.IsEnabled = !busy;
        TxtPairPort.IsEnabled = !busy;
        TxtCode.IsEnabled = !busy;
        TxtConnectPort.IsEnabled = !busy;
        BtnPair.IsEnabled = !busy;
        BtnAutoDetect.IsEnabled = !busy;
        BtnUse5555.IsEnabled = !busy;
        BtnConnect.IsEnabled = !busy;
        Mouse.OverrideCursor = busy ? Cursors.Wait : null;
    }

    private void ShowStatus(TextBlock target, string message, Tone tone)
    {
        target.Text = message;
        target.Foreground = tone switch
        {
            Tone.Success => UiBrushes.Green,
            Tone.Error => UiBrushes.Red,
            _ => UiBrushes.Blue,
        };
        target.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void Pair_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        SetBusy(true);
        ShowStatus(TxtPairStatus, "Pairing with the TV…", Tone.Info);
        try
        {
            var (result, suggestedPort) = await _viewModel.PairTvAsync(TxtHost.Text, TxtPairPort.Text, TxtCode.Text);
            if (!result.Success)
            {
                ShowStatus(TxtPairStatus, result.Message, Tone.Error);
                return;
            }

            TxtCode.Text = string.Empty;
            if (suggestedPort.HasValue)
            {
                TxtConnectPort.Text = suggestedPort.Value.ToString();
                ShowStatus(TxtPairStatus, $"Paired! Connect port {suggestedPort.Value} was found automatically. Click “Connect & add TV” to finish.", Tone.Success);
            }
            else
            {
                ShowStatus(TxtPairStatus, "Paired! Enter the connect port shown on your TV's Wireless debugging screen, or click Auto-detect.", Tone.Success);
            }
        }
        catch (Exception ex)
        {
            ShowStatus(TxtPairStatus, $"Pairing failed: {ex.Message}", Tone.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void AutoDetect_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        SetBusy(true);
        ShowStatus(TxtStatus, "Looking for the connect port on your network…", Tone.Info);
        try
        {
            var port = await _viewModel.FindConnectPortAsync(TxtHost.Text);
            if (port.HasValue)
            {
                TxtConnectPort.Text = port.Value.ToString();
                ShowStatus(TxtStatus, $"Found the connect port: {port.Value}. Click “Connect & add TV” to finish.", Tone.Success);
            }
            else
            {
                ShowStatus(TxtStatus, "Couldn't find the connect port automatically. Open Wireless debugging on your TV to see the port, or use 5555 on older Android TVs.", Tone.Error);
            }
        }
        catch (Exception ex)
        {
            ShowStatus(TxtStatus, $"Auto-detect failed: {ex.Message}", Tone.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void Use5555_Click(object sender, RoutedEventArgs e)
    {
        TxtConnectPort.Text = EndpointUtil.DefaultAdbPort.ToString();
        ShowStatus(TxtStatus, "Connect port set to 5555. Make sure network debugging (ADB over network) is enabled on your TV.", Tone.Info);
        TxtConnectPort.Focus();
        TxtConnectPort.SelectAll();
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        SetBusy(true);
        ShowStatus(TxtStatus, "Connecting to TV…", Tone.Info);
        try
        {
            var progress = new Progress<string>(message => ShowStatus(TxtStatus, message, Tone.Info));
            var result = await _viewModel.ConnectAndAddTvAsync(TxtHost.Text, TxtConnectPort.Text, progress);
            if (result.Success)
            {
                DialogResult = true;
                Close();
                return;
            }

            ShowStatus(TxtStatus, result.Message, Tone.Error);
        }
        catch (Exception ex)
        {
            ShowStatus(TxtStatus, $"Couldn't add the TV: {ex.Message}", Tone.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void TxtHost_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        if (_focusCode)
        {
            TxtPairPort.Focus();
        }
        else
        {
            TxtConnectPort.Focus();
        }

        e.Handled = true;
    }

    private void TxtPairPort_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            TxtCode.Focus();
            e.Handled = true;
        }
    }

    private void TxtCode_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Pair_Click(sender, e);
            e.Handled = true;
        }
    }

    private void TxtConnectPort_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Connect_Click(sender, e);
            e.Handled = true;
        }
    }
}
