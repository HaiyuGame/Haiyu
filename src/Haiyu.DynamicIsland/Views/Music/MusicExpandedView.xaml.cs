using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.Music;

public sealed partial class MusicExpandedView : UserControl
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
            typeof(MusicExpandedView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public MusicExpandedView()
    {
        InitializeComponent();
        DataContextChanged += (_, args) =>
        {
            if (args.NewValue is MusicIslandItemViewModel vm && !ReferenceEquals(ViewModel, vm))
            {
                ViewModel = vm;
            }
        };
        ActualThemeChanged += (_, _) => Bindings.Update();
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MusicExpandedView view)
        {
            view.Bindings.Update();
        }
    }

    public SolidColorBrush CreateAccentBrush(Color? color) =>
        new(color ?? Color.FromArgb(0xFF, 0x8B, 0x5C, 0xF6));

    public SolidColorBrush CreateLikeBrush(bool liked) =>
        liked
            ? new SolidColorBrush(Color.FromArgb(0xFF, 0xF4, 0x3F, 0x5E))
            : GetInactiveForegroundBrush();

    public SolidColorBrush CreateToggleBrush(bool enabled, Color? accent) =>
        enabled
            ? new SolidColorBrush(accent ?? Color.FromArgb(0xFF, 0x8B, 0x5C, 0xF6))
            : GetInactiveForegroundBrush();

    private SolidColorBrush GetInactiveForegroundBrush()
    {
        bool isLight = ActualTheme == ElementTheme.Light;
        return new SolidColorBrush(
            isLight
                ? Color.FromArgb(0x99, 0x0F, 0x17, 0x2A)
                : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)
        );
    }
}
