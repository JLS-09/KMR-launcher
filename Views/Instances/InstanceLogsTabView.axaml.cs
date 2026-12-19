using System;
using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using KMRLauncherMvvm.ViewModels.Instances;

namespace KMRLauncherMvvm.Views.Instances;

public partial class InstanceLogsTabView : UserControl
{
    private const double SideBySideWidth = 750;

    private InstanceLogsViewModel? _viewModel;
    private INotifyCollectionChanged? _items;

    public InstanceLogsTabView()
    {
        InitializeComponent();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("narrow", e.NewSize.Width < SideBySideWidth);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.ScrollRequested -= ScrollTo;
            _viewModel.PropertyChanged -= OnViewModelChanged;
        }

        _viewModel = DataContext as InstanceLogsViewModel;
        if (_viewModel is null) return;

        _viewModel.ScrollRequested += ScrollTo;
        _viewModel.PropertyChanged += OnViewModelChanged;
        WatchItems();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(InstanceLogsViewModel.Items)) return;

        WatchItems();
        if (_viewModel?.SelectedSession?.IsRunning == true)
            Dispatcher.UIThread.Post(ScrollToEnd, DispatcherPriority.Loaded);
        else
            Dispatcher.UIThread.Post(() => (LogList.Scroll as ScrollViewer)?.ScrollToHome(), DispatcherPriority.Loaded);
    }

    private void WatchItems()
    {
        if (_items is not null) _items.CollectionChanged -= OnItemsChanged;
        _items = _viewModel?.Items;
        if (_items is not null) _items.CollectionChanged += OnItemsChanged;
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || LogList.Scroll is not ScrollViewer scroll) return;
        if (scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 4)
            Dispatcher.UIThread.Post(ScrollToEnd, DispatcherPriority.Loaded);
    }

    private void ScrollToEnd() => (LogList.Scroll as ScrollViewer)?.ScrollToEnd();

    private void ScrollTo(object item) =>
        Dispatcher.UIThread.Post(() => LogList.ScrollIntoView(item), DispatcherPriority.Loaded);

    private async void Copy_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(_viewModel.ShownText());
    }
}
