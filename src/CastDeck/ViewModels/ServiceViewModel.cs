using System.Windows.Media;
using CastDeck.Models;
using CastDeck.Services;

namespace CastDeck.ViewModels;

public sealed class ServiceViewModel : ObservableObject
{
    private string _installedSummary = "—";

    public ServiceViewModel(ServiceDefinition definition)
    {
        Definition = definition;
        var hex = UiBrushes.NormalizeHex(definition.ColorHex);
        TileBrush = UiBrushes.Hex(hex);
        MonogramBrush = UiBrushes.ContrastForeground(hex);
        IconGeometry = AppIcons.TryParse(definition.IconPath);
    }

    public ServiceDefinition Definition { get; }

    public string Id => Definition.Id;

    public string Name => Definition.Name;

    public string Monogram => Definition.Monogram;

    public bool IsCustom => Definition.IsCustom;

    public string PackagesText => Definition.PackageLabel;

    public Brush TileBrush { get; }

    public Brush MonogramBrush { get; }

    /// <summary>Frozen vector geometry for the app icon, or null to show the monogram fallback.</summary>
    public Geometry? IconGeometry { get; }

    public bool HasIcon => IconGeometry is not null;

    public bool HasNoIcon => IconGeometry is null;

    public string InstalledSummary
    {
        get => _installedSummary;
        set
        {
            if (SetProperty(ref _installedSummary, value))
            {
                OnPropertyChanged(nameof(Tooltip));
            }
        }
    }

    public string Tooltip => $"{Name}\n{Definition.PackageLabel}\n{InstalledSummary}";
}
