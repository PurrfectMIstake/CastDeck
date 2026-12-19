using System.Windows;
using CastDeck.Interop;

namespace CastDeck;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DwmTitleBar.Apply(this);
    }
}
