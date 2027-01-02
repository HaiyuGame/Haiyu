using System.ComponentModel;
using Haiyu.Models;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Haiyu.Controls;

public sealed partial class CommandPaletteOverlay : UserControl
{
    private CommandPaletteViewModel? _subscribedViewModel;

    public CommandPaletteViewModel ViewModel
    {
        get => (CommandPaletteViewModel)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(CommandPaletteViewModel),
        typeof(CommandPaletteOverlay),
        new PropertyMetadata(null, OnViewModelChanged)
    );

    public CommandPaletteOverlay()
    {
        InitializeComponent();
        Unloaded += OnUnloaded;
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CommandPaletteOverlay overlay)
        {
            overlay.AttachViewModel(e.NewValue as CommandPaletteViewModel);
        }
    }

    private void AttachViewModel(CommandPaletteViewModel? vm)
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }
        _subscribedViewModel = vm;
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CommandPaletteViewModel.IsOpen) && ViewModel?.IsOpen == true)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (ViewModel?.IsOpen == true)
                {
                    SearchBox.Focus(FocusState.Programmatic);
                    SearchBox.SelectAll();
                }
            });
        }
    }

    private void Backdrop_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        ViewModel?.Close();
        e.Handled = true;
    }

    private async void SearchBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel is null)
            return;

        switch (e.Key)
        {
            case VirtualKey.Down:
                e.Handled = true;
                ViewModel.MoveSelection(1);
                ScrollSelectedIntoView();
                break;
            case VirtualKey.Up:
                e.Handled = true;
                ViewModel.MoveSelection(-1);
                ScrollSelectedIntoView();
                break;
            case VirtualKey.Enter:
                e.Handled = true;
                await ViewModel.ExecuteSelectedAsync();
                break;
            case VirtualKey.Escape:
                e.Handled = true;
                ViewModel.Close();
                break;
        }
    }

    private async void ResultsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (ViewModel is null || e.ClickedItem is not CommandPaletteItem item)
            return;

        await ViewModel.ExecuteItemAsync(item);
    }

    private void ScrollSelectedIntoView()
    {
        if (
            ViewModel is not null
            && ViewModel.SelectedIndex >= 0
            && ViewModel.SelectedIndex < ViewModel.FilteredItems.Count
        )
        {
            ResultsList.ScrollIntoView(ViewModel.FilteredItems[ViewModel.SelectedIndex]);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _subscribedViewModel = null;
        }
    }
}
