using Haiyu.DynamicIsland.Helpers;
using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.GameTask;

/// <summary>
/// 游戏核心任务胶囊拓展态视图（展示完整任务步骤与并行活动文件进度）。
/// </summary>
public sealed partial class GameTaskExtendedView : UserControl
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
            typeof(GameTaskExtendedView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public GameTaskExtendedView()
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

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is GameTaskExtendedView view)
        {
            view.Bindings.Update();
        }
    }
}
