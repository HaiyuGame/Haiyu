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

    public static ImageSource CreateSourceGameIcon(bool isPunish) =>
        DynamicIslandGameIconCache.Get(isPunish ? MusicSourceId.Punish : MusicSourceId.Wuwa);

    public static SolidColorBrush CreateAccentBrush(Color color) => DynamicIslandBrushCache.Get(color);

    public static SolidColorBrush CreateLikeBrush(bool liked) =>
        DynamicIslandBrushCache.Get(
            liked
                ? Color.FromArgb(0xFF, 0xF4, 0x3F, 0x5E)
                : Color.FromArgb(0x99, 0x94, 0xA3, 0xB8)
        );

    public SolidColorBrush CreateSourceTabBackground(bool selected, bool isPunish)
    {
        if (!selected)
        {
            return DynamicIslandBrushCache.Get(Colors.Transparent);
        }

        return DynamicIslandBrushCache.Get(
            isPunish
                ? MusicSourceRegistry.PunishDefaultAccent
                : MusicSourceRegistry.WuwaDefaultAccent
        );
    }

    public SolidColorBrush CreateSourceTabForeground(bool selected)
    {
        if (selected)
        {
            return DynamicIslandBrushCache.Get(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
        }

        return DynamicIslandBrushCache.Get(
            ActualTheme == ElementTheme.Light
                ? Color.FromArgb(0xCC, 0x0F, 0x17, 0x2A)
                : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)
        );
    }

    public SolidColorBrush CreateAllTracksChipBackground(bool active)
    {
        if (active)
        {
            return DynamicIslandBrushCache.Get(MusicSourceRegistry.PunishDefaultAccent);
        }

        return GetDefaultChipBackground();
    }

    public SolidColorBrush CreateAllTracksChipForeground(bool active)
    {
        if (active)
        {
            return DynamicIslandBrushCache.Get(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
        }

        return GetDefaultChipForeground();
    }

    public SolidColorBrush CreateFavoritesChipBackground(bool active)
    {
        if (active)
        {
            return DynamicIslandBrushCache.Get(Color.FromArgb(0xFF, 0xF4, 0x3F, 0x5E));
        }

        return GetDefaultChipBackground();
    }

    public SolidColorBrush CreateFavoritesChipForeground(bool active)
    {
        if (active)
        {
            return DynamicIslandBrushCache.Get(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
        }

        return GetDefaultChipForeground();
    }

    // 与 DynamicIsland.xaml 中深浅色主题的 DynamicIslandChipBackgroundBrush / PrimaryForegroundBrush 保持一致。
    private SolidColorBrush GetDefaultChipBackground() =>
        DynamicIslandBrushCache.Get(
            ActualTheme == ElementTheme.Light
                ? Color.FromArgb(0x14, 0x0F, 0x17, 0x2A)
                : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)
        );

    private SolidColorBrush GetDefaultChipForeground() =>
        DynamicIslandBrushCache.Get(
            ActualTheme == ElementTheme.Light
                ? Color.FromArgb(0xFF, 0x0F, 0x17, 0x2A)
                : Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)
        );
}
