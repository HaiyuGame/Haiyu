using Microsoft.Xaml.Interactivity;

namespace Haiyu.Guide.Behaviors;

/// <summary>
/// 强类型列表项点击命令行为。订阅 <see cref="ListViewBase.ItemClick"/> 并在卸载时自动解绑，
/// 杜绝在 <c>DataTemplate</c> 内直接挂载事件委托引发的内存泄漏。
/// </summary>
public sealed class GuideStepItemClickBehavior : Behavior<ListViewBase>
{
    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(
        nameof(Command),
        typeof(ICommand),
        typeof(GuideStepItemClickBehavior),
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
