using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.ServerSelect;

public sealed partial class ServerSelectExpandedView : UserControl
{
    public ServerSelectIslandItemViewModel? ViewModel
    {
        get => (ServerSelectIslandItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(
            nameof(ViewModel),
            typeof(ServerSelectIslandItemViewModel),
            typeof(ServerSelectExpandedView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public ServerSelectExpandedView()
    {
        InitializeComponent();
        DataContextChanged += (_, args) =>
        {
            if (args.NewValue is ServerSelectIslandItemViewModel vm && !ReferenceEquals(ViewModel, vm))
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
        if (d is ServerSelectExpandedView view)
        {
            view.Bindings.Update();
        }
    }
}
