using Microsoft.Xaml.Interactivity;

namespace Haiyu.DynamicIsland.Behaviors;

/// <summary>
/// 强类型列表项点击命令行为。直接订阅 <see cref="ListViewBase.ItemClick"/> 并在卸载时自动解绑，
/// 替代反射式 <c>EventTriggerBehavior</c>，避免 <c>IL2026</c> 裁剪警告与视图泄漏。
/// </summary>
public sealed class ItemClickCommandBehavior : Behavior<ListViewBase>
{
    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.Register(
            nameof(Command),
            typeof(ICommand),
            typeof(ItemClickCommandBehavior),
            new PropertyMetadata(null)
        );

    protected override void OnAttached()
    {
        base.OnAttached();
        if (AssociatedObject is null)
        {
            return;
        }

        AssociatedObject.ItemClick += OnItemClick;
        AssociatedObject.Unloaded += OnUnloaded;
    }

    protected override void OnDetaching()
    {
        Unsubscribe();
        base.OnDetaching();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Unsubscribe();
    }

    private void Unsubscribe()
    {
        if (AssociatedObject is null)
        {
            return;
        }

        AssociatedObject.ItemClick -= OnItemClick;
        AssociatedObject.Unloaded -= OnUnloaded;
    }

    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (Command is { } command && command.CanExecute(e.ClickedItem))
        {
            command.Execute(e.ClickedItem);
        }
    }
}
