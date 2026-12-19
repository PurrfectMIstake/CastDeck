using System.Windows.Input;

namespace CastDeck.ViewModels;

public enum AppSection
{
    Cast,
    Devices,
    Activity,
}

public sealed class NavItemViewModel : ObservableObject
{
    private bool _isSelected;

    public NavItemViewModel(AppSection section, string title, string glyph, ICommand command)
    {
        Section = section;
        Title = title;
        Glyph = glyph;
        Command = command;
    }

    public AppSection Section { get; }

    public string Title { get; }

    public string Glyph { get; }

    public ICommand Command { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
