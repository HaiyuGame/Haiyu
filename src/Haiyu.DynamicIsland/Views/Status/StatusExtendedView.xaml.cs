using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.Status;

public sealed partial class StatusExtendedView : UserControl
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
            typeof(StatusExtendedView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public StatusExtendedView()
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
        if (d is StatusExtendedView view)
        {
            view.Bindings.Update();
        }
    }
}
