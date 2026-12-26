using Haiyu.DynamicIsland.Helpers;
using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.Status;

public sealed partial class StatusExpandedView : UserControl
{
    public StatusIslandItemViewModel? ViewModel
    {
        get => (StatusIslandItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(
            nameof(ViewModel),
            typeof(StatusIslandItemViewModel),
            typeof(StatusExpandedView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public StatusExpandedView()
    {
        InitializeComponent();
        DataContextChanged += (_, args) =>
        {
            if (args.NewValue is StatusIslandItemViewModel vm && !ReferenceEquals(ViewModel, vm))
            {
                ViewModel = vm;
            }
        };
        Unloaded += (_, _) =>
        {
            Bindings.StopTracking();
            ViewModel = null;
        };
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is StatusExpandedView view)
        {
            view.Bindings.Update();
        }
    }

    public SolidColorBrush CreateAccentBrush(Color? color) =>
        DynamicIslandBrushCache.Get(color ?? Color.FromArgb(0xFF, 0x10, 0xB9, 0x81));
}
