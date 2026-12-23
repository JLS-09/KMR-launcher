using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using KMRLauncherMvvm.ViewModels;

namespace KMRLauncherMvvm.Views;

public partial class DiscoverPageView : UserControl
{
    private const double WideWidth = 1070;

    private DiscoverPageViewModel? _viewModel;

    public DiscoverPageView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = DataContext as DiscoverPageViewModel;
        if (_viewModel is not null) _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DiscoverPageViewModel.Sort))
            Dispatcher.UIThread.Post(ScrollToTop, DispatcherPriority.Background);
    }

    private void ScrollToTop()
    {
        if (ModList.Scroll is { } scroll) scroll.Offset = default;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("narrow", e.NewSize.Width < WideWidth);
    }
}
