using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CastDeck.ViewModels;

namespace CastDeck.Views;

public partial class ActivityView : UserControl
{
    private INotifyCollectionChanged? _observed;

    public ActivityView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => ScrollToEnd();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                ScrollToEnd();
            }
        };
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_observed is not null)
        {
            _observed.CollectionChanged -= OnActivityChanged;
        }

        _observed = (DataContext as MainViewModel)?.Activity;
        if (_observed is not null)
        {
            _observed.CollectionChanged += OnActivityChanged;
        }
    }

    private void OnActivityChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ScrollToEnd();
    }

    private void ScrollToEnd()
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (viewModel.Activity.Count > 0)
            {
                LogList.ScrollIntoView(viewModel.Activity[^1]);
            }
        }), DispatcherPriority.Background);
    }
}
