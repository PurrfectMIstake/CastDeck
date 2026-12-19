using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CastDeck.Interop;
using CastDeck.ViewModels;

namespace CastDeck.Views.Dialogs;

public sealed class SelectableDevice : ObservableObject
{
    private bool _isChecked;

    public SelectableDevice(DeviceViewModel device, bool isChecked)
    {
        Device = device;
        _isChecked = isChecked;
        Device.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DeviceViewModel.Name) or nameof(DeviceViewModel.State))
            {
                OnPropertiesChanged(nameof(Name), nameof(Subtitle));
            }
        };
    }

    public DeviceViewModel Device { get; }

    public string Name => Device.Name;

    public string Subtitle => $"{(Device.IsOnline ? "Online" : "Offline")} · {Device.IdentityDetails}";

    public bool IsChecked
    {
        get => _isChecked;
        set => SetProperty(ref _isChecked, value);
    }
}

public partial class GroupEditorDialog : Window
{
    private readonly MainViewModel _viewModel;
    private readonly GroupViewModel? _existing;
    private readonly ObservableCollection<SelectableDevice> _devices = new();
    private bool _busy;

    public GroupEditorDialog(MainViewModel viewModel, GroupViewModel? existing = null)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _existing = existing;

        SourceInitialized += (_, _) => DwmTitleBar.Apply(this, "#0D131D");

        var editing = existing is not null && !existing.IsAll;
        Title = editing ? "Edit group" : "New group";
        BtnSave.Content = editing ? "Save group" : "Create group";
        BtnDelete.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;

        if (editing && existing is not null)
        {
            TxtName.Text = existing.Name;
            foreach (var device in viewModel.Devices)
            {
                _devices.Add(new SelectableDevice(device, existing.DeviceSerials.Contains(device.Serial, StringComparer.OrdinalIgnoreCase)));
            }
        }
        else
        {
            foreach (var device in viewModel.Devices)
            {
                _devices.Add(new SelectableDevice(device, isChecked: true));
            }
        }

        DevicesList.ItemsSource = _devices;

        if (viewModel.Devices.Count == 0)
        {
            TxtNoDevices.Visibility = Visibility.Visible;
            BtnSave.IsEnabled = false;
        }

        Loaded += (_, _) =>
        {
            TxtName.Focus();
            TxtName.SelectAll();
        };
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        BtnSave.IsEnabled = !busy && _viewModel.Devices.Count > 0;
        BtnDelete.IsEnabled = !busy;
        TxtName.IsEnabled = !busy;
        DevicesList.IsEnabled = !busy;
        Mouse.OverrideCursor = busy ? Cursors.Wait : null;
    }

    private void ShowError(string message)
    {
        TxtError.Text = message;
        TxtError.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var serials = _devices.Where(d => d.IsChecked).Select(d => d.Device.Serial).ToList();
            var result = await _viewModel.SaveGroupAsync(_existing, TxtName.Text, serials);
            if (result.Success)
            {
                DialogResult = true;
                Close();
                return;
            }

            ShowError(result.Message);
        }
        catch (Exception ex)
        {
            ShowError($"Couldn't save the group: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _existing is null || _existing.IsAll)
        {
            return;
        }

        var confirmed = ConfirmDialog.Show(
            this,
            "Delete group",
            $"Delete the group “{_existing.Name}”? Your TVs stay saved and connected.",
            "Delete group",
            danger: true);
        if (!confirmed)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var result = await _viewModel.DeleteGroupAsync(_existing);
            if (result.Success)
            {
                DialogResult = true;
                Close();
                return;
            }

            ShowError(result.Message);
        }
        catch (Exception ex)
        {
            ShowError($"Couldn't delete the group: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void TxtName_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (TxtError.Visibility == Visibility.Visible)
        {
            ShowError(string.Empty);
        }
    }

    private void TxtName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_busy)
        {
            Save_Click(sender, e);
            e.Handled = true;
        }
    }
}
