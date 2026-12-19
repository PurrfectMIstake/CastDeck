using System.Windows;
using System.Windows.Controls;
using CastDeck.ViewModels;
using CastDeck.Views.Dialogs;

namespace CastDeck.Views;

public partial class CastView : UserControl
{
    public CastView()
    {
        InitializeComponent();
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private Window? HostWindow => Window.GetWindow(this);

    private void NewGroup_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        var dialog = new GroupEditorDialog(Vm) { Owner = HostWindow };
        dialog.ShowDialog();
    }

    private void EditGroup_Click(object sender, RoutedEventArgs e)
    {
        if (Vm?.SelectedGroup is null || Vm.SelectedGroup.IsAll)
        {
            return;
        }

        var dialog = new GroupEditorDialog(Vm, Vm.SelectedGroup) { Owner = HostWindow };
        dialog.ShowDialog();
    }

    private void CustomApps_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        var dialog = new CustomAppsDialog(Vm) { Owner = HostWindow };
        dialog.ShowDialog();
    }

    private void AddTv_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        var dialog = new AddTvDialog(Vm) { Owner = HostWindow };
        dialog.ShowDialog();
    }

    private void ManageTvs_Click(object sender, RoutedEventArgs e)
    {
        Vm?.SetSection(AppSection.Devices);
    }

    private void ScanFromEmpty_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        Vm.SetSection(AppSection.Devices);
        if (Vm.ScanNetworkCommand.CanExecute(null))
        {
            Vm.ScanNetworkCommand.Execute(null);
        }
    }
}
