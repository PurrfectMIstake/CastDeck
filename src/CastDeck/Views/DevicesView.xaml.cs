using System.Windows;
using System.Windows.Controls;
using CastDeck.Models;
using CastDeck.ViewModels;
using CastDeck.Views.Dialogs;

namespace CastDeck.Views;

public partial class DevicesView : UserControl
{
    public DevicesView()
    {
        InitializeComponent();
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private Window? HostWindow => Window.GetWindow(this);

    private void AddTv_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        var dialog = new AddTvDialog(Vm) { Owner = HostWindow };
        dialog.ShowDialog();
    }

    private void UseDiscovered_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not FrameworkElement { DataContext: DiscoveredEndpoint endpoint })
        {
            return;
        }

        var focusCode = endpoint.Kind == DiscoveryKind.AdbPairing;
        string? port = endpoint.Kind switch
        {
            DiscoveryKind.AdbConnect => endpoint.Port > 0 ? endpoint.Port.ToString() : null,
            DiscoveryKind.AdbLegacy => endpoint.Port > 0 ? endpoint.Port.ToString() : null,
            DiscoveryKind.AdbPairing => endpoint.Port > 0 ? endpoint.Port.ToString() : null,
            _ => null,
        };

        var dialog = new AddTvDialog(Vm, endpoint.Host, port, focusCode) { Owner = HostWindow };
        dialog.ShowDialog();
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not FrameworkElement { DataContext: DeviceViewModel device })
        {
            return;
        }

        var result = TextPromptDialog.Show(
            HostWindow,
            "Rename TV",
            "TV name",
            device.Record.Name ?? string.Empty,
            "Leave blank to use the TV's model name.",
            "Save");
        if (result is null)
        {
            return;
        }

        Vm.RenameDevice(device, result);
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not FrameworkElement { DataContext: DeviceViewModel device })
        {
            return;
        }

        var confirmed = ConfirmDialog.Show(
            HostWindow,
            "Remove TV",
            $"Remove “{device.Name}” from CastDeck? It will be disconnected and removed from all groups. Streaming apps stay signed in on the TV.",
            "Remove TV",
            danger: true);
        if (!confirmed)
        {
            return;
        }

        await Vm.RemoveDeviceAsync(device);
    }
}
