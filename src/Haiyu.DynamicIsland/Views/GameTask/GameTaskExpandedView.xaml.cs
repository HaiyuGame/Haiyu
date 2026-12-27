using Haiyu.DynamicIsland.Helpers;
using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.GameTask;

/// <summary>
/// 游戏核心任务胶囊展开态视图（无图表，展示核心进度、速率、剩余时间、容量与活动文件）。
/// </summary>
public sealed partial class GameTaskExpandedView : UserControl
{
    public GameTaskIslandItemViewModel? ViewModel
    {
        get => (GameTaskIslandItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(
            nameof(ViewModel),
            typeof(GameTaskIslandItemViewModel),
            typeof(GameTaskExpandedView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public GameTaskExpandedView()
    {
        InitializeComponent();
        DataContextChanged += (_, args) =>
        {
            if (args.NewValue is GameTaskIslandItemViewModel vm && !ReferenceEquals(ViewModel, vm))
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

    public static Brush CreateAccentBrush(Color color) => DynamicIslandBrushCache.Get(color);

    public static Brush CreateSoftAccentBrush(Color color) =>
        DynamicIslandBrushCache.Get(Color.FromArgb(0x2E, color.R, color.G, color.B));

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is GameTaskExpandedView view)
        {
            view.Bindings.Update();
        }
    }
}
