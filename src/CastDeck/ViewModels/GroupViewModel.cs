using CastDeck.Models;

namespace CastDeck.ViewModels;

/// <summary>A selectable group chip. The special "All TVs" group always includes every saved TV.</summary>
public sealed class GroupViewModel : ObservableObject
{
    public const string AllId = "__all__";

    private bool _isSelected;

    private GroupViewModel(string id, string name, bool isAll, IReadOnlyCollection<string> deviceSerials)
    {
        Id = id;
        Name = name;
        IsAll = isAll;
        DeviceSerials = deviceSerials;
    }

    public string Id { get; }

    public string Name { get; }

    public bool IsAll { get; }

    public IReadOnlyCollection<string> DeviceSerials { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool Includes(DeviceViewModel device)
    {
        return IsAll || DeviceSerials.Contains(device.Serial, StringComparer.OrdinalIgnoreCase);
    }

    public static GroupViewModel CreateAll() => new(AllId, "All TVs", isAll: true, Array.Empty<string>());

    public static GroupViewModel FromRecord(TvGroupRecord record)
    {
        return new GroupViewModel(record.Id, record.Name, isAll: false, record.DeviceSerials.ToList());
    }
}
