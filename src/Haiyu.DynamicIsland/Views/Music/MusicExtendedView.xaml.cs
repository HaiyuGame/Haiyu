using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.Music;

public sealed partial class MusicExtendedView : UserControl
{
    public MusicIslandItemViewModel? ViewModel
    {
        get => (MusicIslandItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(
            nameof(ViewModel),
            typeof(MusicIslandItemViewModel),
            typeof(MusicExtendedView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public MusicExtendedView()
    {
        InitializeComponent();
        DataContextChanged += (_, args) =>
        {
            if (args.NewValue is MusicIslandItemViewModel vm && !ReferenceEquals(ViewModel, vm))
            {
                ViewModel = vm;
            }
        };
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MusicExtendedView view)
        {
            view.Bindings.Update();
        }
    }

    private void TrackButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MusicTrackSample track } && ViewModel is not null)
        {
            ViewModel.SelectTrackCommand.Execute(track);
        }
    }

    public static SolidColorBrush CreateAccentBrush(Color color) => new(color);
}
