using Haiyu.DynamicIsland.Helpers;
using Haiyu.DynamicIsland.Models.Music;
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
        ActualThemeChanged += (_, _) => Bindings.Update();
        Unloaded += (_, _) =>
        {
            Bindings.StopTracking();
            ViewModel = null;
        };
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MusicExtendedView view)
        {
            view.Bindings.Update();
        }
    }

    private void CategoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Category category } && ViewModel is not null)
        {
            ViewModel.SelectCategoryCommand.Execute(category);
        }
    }

    private void TrackListView_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is MusicTrackItem track && ViewModel is not null)
        {
            ViewModel.SelectTrackCommand.Execute(track);
        }
    }

    private void TrackLikeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MusicTrackItem track } && ViewModel is not null)
        {
            ViewModel.ToggleLikeTrackCommand.Execute(track);
        }
    }

    public static SolidColorBrush CreateAccentBrush(Color color) => DynamicIslandBrushCache.Get(color);

    public static SolidColorBrush CreateLikeBrush(bool liked) =>
        DynamicIslandBrushCache.Get(
            liked
                ? Color.FromArgb(0xFF, 0xF4, 0x3F, 0x5E)
                : Color.FromArgb(0x99, 0x94, 0xA3, 0xB8)
        );

    public SolidColorBrush CreateFavoritesChipBackground(bool active)
    {
        if (active)
        {
            return DynamicIslandBrushCache.Get(Color.FromArgb(0xFF, 0xF4, 0x3F, 0x5E));
        }

        // 与 DynamicIsland.xaml 中深浅色主题的 DynamicIslandChipBackgroundBrush 保持一致。
        return DynamicIslandBrushCache.Get(
            ActualTheme == ElementTheme.Light
                ? Color.FromArgb(0x14, 0x0F, 0x17, 0x2A)
                : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)
        );
    }

    public SolidColorBrush CreateFavoritesChipForeground(bool active)
    {
        if (active)
        {
            return DynamicIslandBrushCache.Get(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
        }

        return DynamicIslandBrushCache.Get(
            ActualTheme == ElementTheme.Light
                ? Color.FromArgb(0xFF, 0x0F, 0x17, 0x2A)
                : Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)
        );
    }
}
