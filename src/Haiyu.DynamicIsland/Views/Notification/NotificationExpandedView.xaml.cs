using Haiyu.DynamicIsland.Helpers;
using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.Notification;

/// <summary>
/// 应用消息通知胶囊展开态视图。
/// </summary>
public sealed partial class NotificationExpandedView : UserControl
{
    public SystemNotificationIslandItemViewModel? ViewModel
    {
        get => (SystemNotificationIslandItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(
            nameof(ViewModel),
            typeof(SystemNotificationIslandItemViewModel),
            typeof(NotificationExpandedView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public NotificationExpandedView()
    {
        InitializeComponent();
        DataContextChanged += (_, args) =>
        {
            if (args.NewValue is SystemNotificationIslandItemViewModel vm && !ReferenceEquals(ViewModel, vm))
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
        if (d is NotificationExpandedView view)
        {
            view.Bindings.Update();
        }
    }
}
