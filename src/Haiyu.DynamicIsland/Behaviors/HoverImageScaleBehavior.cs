using CommunityToolkit.WinUI.Animations;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.Xaml.Interactivity;

namespace Haiyu.DynamicIsland.Behaviors;

/// <summary>
/// 卡片悬停背景图缩放行为。在 <see cref="OnDetaching"/> 与 <c>Unloaded</c> 时自动解绑事件，
/// 避免 <c>DataTemplate</c> 内部直接挂代码隐藏事件导致引用泄漏。
/// </summary>
public sealed class HoverImageScaleBehavior : Behavior<Grid>
{
    public double HoverScale
    {
        get => (double)GetValue(HoverScaleProperty);
        set => SetValue(HoverScaleProperty, value);
    }

    public static readonly DependencyProperty HoverScaleProperty =
        DependencyProperty.Register(
            nameof(HoverScale),
            typeof(double),
            typeof(HoverImageScaleBehavior),
            new PropertyMetadata(1.45)
        );

    protected override void OnAttached()
    {
        base.OnAttached();
        if (AssociatedObject is null)
        {
            return;
        }

        AssociatedObject.PointerEntered += OnPointerEntered;
        AssociatedObject.PointerExited += OnPointerExited;
        AssociatedObject.PointerCanceled += OnPointerExited;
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

        AssociatedObject.PointerEntered -= OnPointerEntered;
        AssociatedObject.PointerExited -= OnPointerExited;
        AssociatedObject.PointerCanceled -= OnPointerExited;
        AssociatedObject.Unloaded -= OnUnloaded;
    }

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e) =>
        AnimateCardBackground(HoverScale);

    private void OnPointerExited(object sender, PointerRoutedEventArgs e) =>
        AnimateCardBackground(1.0);

    private void AnimateCardBackground(double scale)
    {
        if (AssociatedObject is not Grid card
            || card.Children.OfType<Image>().FirstOrDefault() is not Image image)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(image);
        visual.CenterPoint = new Vector3(
            (float)image.ActualWidth * 0.5f,
            (float)image.ActualHeight * 0.5f,
            0f
        );
        AnimationBuilder
            .Create()
            .Scale(
                to: scale,
                duration: TimeSpan.FromMilliseconds(280),
                easingType: EasingType.Cubic,
                easingMode: EasingMode.EaseOut
            )
            .Start(image);
    }
}
