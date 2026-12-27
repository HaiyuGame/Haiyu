using Haiyu.DynamicIsland.Helpers;
using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.GameTask;

/// <summary>
/// 游戏核心任务胶囊紧凑态视图。
/// </summary>
public sealed partial class GameTaskCompactView : UserControl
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
            typeof(GameTaskCompactView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public GameTaskCompactView()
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
        DynamicIslandBrushCache.Get(Color.FromArgb(0x36, color.R, color.G, color.B));

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is GameTaskCompactView view)
        {
            view.Bindings.Update();
        }
    }
}
