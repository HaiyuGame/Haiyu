using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.Music;

public sealed partial class MusicCompactView : UserControl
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
            typeof(MusicCompactView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public MusicCompactView()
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
        if (d is MusicCompactView view)
        {
            view.Bindings.Update();
        }
    }

    public SolidColorBrush CreateAccentBrush(Color? color)
    {
        var c = color ?? Color.FromArgb(0xFF, 0x8B, 0x5C, 0xF6);
        return new SolidColorBrush(c);
    }
}
