using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.ServerSelect;

public sealed partial class ServerSelectCompactView : UserControl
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
            typeof(ServerSelectCompactView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public ServerSelectCompactView()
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
        if (d is ServerSelectCompactView view)
        {
            view.Bindings.Update();
        }
    }
}
