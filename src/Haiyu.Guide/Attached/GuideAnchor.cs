using Haiyu.Guide.Models;
using Haiyu.Guide.Services;

namespace Haiyu.Guide.Attached;

/// <summary>
/// 声明式指引锚点附加属性。控件仅需设置 <c>guide:GuideAnchor.Id="..."</c>
/// </summary>
public static class GuideAnchor
{
    public static readonly DependencyProperty IdProperty = DependencyProperty.RegisterAttached(
        "Id",
        typeof(string),
        typeof(GuideAnchor),
        new PropertyMetadata(null, OnIdChanged)
    );

    public static readonly DependencyProperty PaddingProperty = DependencyProperty.RegisterAttached(
        "Padding",
        typeof(double),
        typeof(GuideAnchor),
        new PropertyMetadata(double.NaN, OnLayoutOverrideChanged)
    );

    public static readonly DependencyProperty CornerRadiusProperty =
        DependencyProperty.RegisterAttached(
            "CornerRadius",
            typeof(double),
            typeof(GuideAnchor),
            new PropertyMetadata(double.NaN, OnLayoutOverrideChanged)
        );

    public static readonly DependencyProperty ShapeProperty = DependencyProperty.RegisterAttached(
        "Shape",
        typeof(GuideHighlightShape?),
        typeof(GuideAnchor),
        new PropertyMetadata(null, OnLayoutOverrideChanged)
    );

    public static string? GetId(DependencyObject obj) => (string?)obj.GetValue(IdProperty);

    public static void SetId(DependencyObject obj, string? value) =>
        obj.SetValue(IdProperty, value);

    public static double GetPadding(DependencyObject obj) => (double)obj.GetValue(PaddingProperty);

    public static void SetPadding(DependencyObject obj, double value) =>
        obj.SetValue(PaddingProperty, value);

    public static double GetCornerRadius(DependencyObject obj) =>
        (double)obj.GetValue(CornerRadiusProperty);

    public static void SetCornerRadius(DependencyObject obj, double value) =>
        obj.SetValue(CornerRadiusProperty, value);

    public static GuideHighlightShape? GetShape(DependencyObject obj) =>
        (GuideHighlightShape?)obj.GetValue(ShapeProperty);

    public static void SetShape(DependencyObject obj, GuideHighlightShape? value) =>
        obj.SetValue(ShapeProperty, value);

    private static void OnIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        string? oldId = e.OldValue as string;
        string? newId = e.NewValue as string;

        if (!string.IsNullOrWhiteSpace(oldId))
        {
            GuideAnchorRegistry.Shared.Unregister(oldId, element);
        }

        element.Loaded -= OnElementLoaded;
        element.Unloaded -= OnElementUnloaded;

        if (string.IsNullOrWhiteSpace(newId))
        {
            return;
        }

        element.Loaded += OnElementLoaded;
        element.Unloaded += OnElementUnloaded;

        if (element.IsLoaded)
        {
            RegisterElement(newId, element);
        }
    }

    private static void OnLayoutOverrideChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is not FrameworkElement element || !element.IsLoaded)
        {
            return;
        }

        string? id = GetId(element);
        if (!string.IsNullOrWhiteSpace(id))
        {
            RegisterElement(id, element);
        }
    }

    private static void OnElementLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element)
        {
            return;
        }

        string? id = GetId(element);
        if (!string.IsNullOrWhiteSpace(id))
        {
            RegisterElement(id, element);
        }
    }

    private static void OnElementUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element)
        {
            return;
        }

        string? id = GetId(element);
        if (!string.IsNullOrWhiteSpace(id))
        {
            GuideAnchorRegistry.Shared.Unregister(id, element);
        }
    }

    private static void RegisterElement(string id, FrameworkElement element)
    {
        double padding = GetPadding(element);
        double cornerRadius = GetCornerRadius(element);
        GuideHighlightShape? shape = GetShape(element);

        GuideAnchorRegistry.Shared.Register(
            id,
            element,
            double.IsNaN(padding) ? null : padding,
            double.IsNaN(cornerRadius) ? null : cornerRadius,
            shape
        );
    }
}
