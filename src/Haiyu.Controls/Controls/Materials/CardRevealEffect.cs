using System.Numerics;
using System.Runtime.CompilerServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace Haiyu.Controls;

/// <summary>
/// Attached Composition pointer-tracking reveal spotlight + 1px radial border glow
/// for any FrameworkElement (Control, Border, Grid, SettingsCard, SettingsExpander, etc.)
/// without needing to rewrite its template.
/// </summary>
public static class CardRevealEffect
{
    private static readonly ConditionalWeakTable<FrameworkElement, CardRevealHost> Hosts = new();

    public static bool GetIsEnabled(DependencyObject obj) => (bool)obj.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject obj, bool value) => obj.SetValue(IsEnabledProperty, value);

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(CardRevealEffect),
        new PropertyMetadata(false, OnIsEnabledChanged)
    );

    public static double GetRadius(DependencyObject obj) => (double)obj.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject obj, double value) => obj.SetValue(RadiusProperty, value);

    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
        "Radius",
        typeof(double),
        typeof(CardRevealEffect),
        new PropertyMetadata(200.0, OnRadiusChanged)
    );

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;

        if ((bool)e.NewValue)
        {
            var host = Hosts.GetValue(element, static el => new CardRevealHost(el));
            host.Enable();
        }
        else if (Hosts.TryGetValue(element, out var host))
        {
            host.Disable();
        }
    }

    private static void OnRadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element && Hosts.TryGetValue(element, out var host))
        {
            host.UpdateRadius((double)e.NewValue);
        }
    }

    private static DependencyProperty? GetCornerRadiusProperty(FrameworkElement element) => element switch
    {
        Control => Control.CornerRadiusProperty,
        Border => Border.CornerRadiusProperty,
        Grid => Grid.CornerRadiusProperty,
        _ => null
    };

    private static CornerRadius GetCornerRadius(FrameworkElement element) => element switch
    {
        Control c => c.CornerRadius,
        Border b => b.CornerRadius,
        Grid g => g.CornerRadius,
        _ => default
    };

    private sealed class CardRevealHost : IPointerTrackingListener
    {
        private readonly FrameworkElement control;
        private bool enabled;
        private bool connected;
        private bool visible;
        private double radius = 200.0;

        private ContainerVisual? rootVisual;
        private RectangleClip? clip;
        private SpriteVisual? surfaceVisual;
        private CompositionRadialGradientBrush? surfaceBrush;
        private ShapeVisual? borderVisual;
        private CompositionRoundedRectangleGeometry? borderGeometry;
        private CompositionSpriteShape? borderShape;
        private CompositionRadialGradientBrush? borderBrush;
        private ScalarKeyFrameAnimation? fadeInAnim;
        private ScalarKeyFrameAnimation? fadeOutAnim;
        private PointerTrackingHub? pointerHub;
        private long cornerRadiusToken;
        private DependencyProperty? cornerRadiusProperty;
        private UIElement? visualTarget;
        private Vector2 lastCenter;

        internal CardRevealHost(FrameworkElement control)
        {
            this.control = control;
            radius = GetRadius(control);
            control.Loaded += OnLoaded;
            control.Unloaded += OnUnloaded;
            control.SizeChanged += OnSizeChanged;
            control.ActualThemeChanged += OnActualThemeChanged;
        }

        internal void Enable()
        {
            enabled = true;
            if (control.IsLoaded)
            {
                Connect();
            }
        }

        internal void Disable()
        {
            enabled = false;
            Disconnect();
        }

        internal void UpdateRadius(double newRadius)
        {
            radius = Math.Clamp(newRadius, 60.0, 420.0);
            ApplyRadius();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (enabled) Connect();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Disconnect();
        }

        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateGeometry();
        }

        private void OnActualThemeChanged(FrameworkElement sender, object args)
        {
            UpdateThemeColors();
            if (connected)
            {
                pointerHub ??= PointerTrackingHub.Subscribe(control, this);
                EnsureVisualAttached();
                control.DispatcherQueue?.TryEnqueue(EnsureVisualAttached);
            }
        }

        private void EnsureVisualAttached()
        {
            if (!connected || visualTarget is null || rootVisual is null) return;
            if (ElementCompositionPreview.GetElementChildVisual(visualTarget) != rootVisual)
            {
                ElementCompositionPreview.SetElementChildVisual(visualTarget, rootVisual);
            }
        }

        private void Connect()
        {
            if (connected) return;
            connected = true;

            if (control is Control ctrl)
            {
                if (VisualTreeHelper.GetChildrenCount(ctrl) == 0)
                {
                    ctrl.ApplyTemplate();
                }

                visualTarget = VisualTreeHelper.GetChildrenCount(ctrl) > 0
                    ? VisualTreeHelper.GetChild(ctrl, 0) as UIElement
                    : null;
                visualTarget ??= ctrl;
            }
            else
            {
                visualTarget = control;
            }

            var hostVisual = ElementCompositionPreview.GetElementVisual(visualTarget);
            var compositor = hostVisual.Compositor;

            rootVisual = compositor.CreateContainerVisual();
            rootVisual.BorderMode = CompositionBorderMode.Soft;
            rootVisual.Opacity = 0f;

            clip = compositor.CreateRectangleClip();

            surfaceBrush = compositor.CreateRadialGradientBrush();
            surfaceBrush.MappingMode = CompositionMappingMode.Absolute;
            surfaceVisual = compositor.CreateSpriteVisual();
            surfaceVisual.Brush = surfaceBrush;

            borderBrush = compositor.CreateRadialGradientBrush();
            borderBrush.MappingMode = CompositionMappingMode.Absolute;
            borderGeometry = compositor.CreateRoundedRectangleGeometry();
            borderGeometry.Offset = new Vector2(0.5f, 0.5f);
            borderShape = compositor.CreateSpriteShape(borderGeometry);
            borderShape.StrokeBrush = borderBrush;
            borderShape.StrokeThickness = 1.0f;

            borderVisual = compositor.CreateShapeVisual();
            borderVisual.BorderMode = CompositionBorderMode.Soft;
            borderVisual.Shapes.Add(borderShape);

            using (var size = compositor.CreateExpressionAnimation("host.Size"))
            using (var right = compositor.CreateExpressionAnimation("host.Size.X"))
            using (var bottom = compositor.CreateExpressionAnimation("host.Size.Y"))
            {
                size.SetReferenceParameter("host", hostVisual);
                right.SetReferenceParameter("host", hostVisual);
                bottom.SetReferenceParameter("host", hostVisual);

                rootVisual.StartAnimation("Size", size);
                surfaceVisual.StartAnimation("Size", size);
                borderVisual.StartAnimation("Size", size);
                clip.StartAnimation("Right", right);
                clip.StartAnimation("Bottom", bottom);
            }

            fadeInAnim = compositor.CreateScalarKeyFrameAnimation();
            fadeInAnim.InsertKeyFrame(1f, 1f);
            fadeInAnim.Duration = TimeSpan.FromMilliseconds(160);

            fadeOutAnim = compositor.CreateScalarKeyFrameAnimation();
            fadeOutAnim.InsertKeyFrame(1f, 0f);
            fadeOutAnim.Duration = TimeSpan.FromMilliseconds(260);

            rootVisual.Clip = clip;
            rootVisual.Children.InsertAtBottom(surfaceVisual);
            rootVisual.Children.InsertAtTop(borderVisual);

            cornerRadiusProperty = GetCornerRadiusProperty(control);
            if (cornerRadiusProperty is not null)
            {
                cornerRadiusToken = control.RegisterPropertyChangedCallback(
                    cornerRadiusProperty,
                    (_, _) => UpdateCornerRadius());
            }

            UpdateThemeColors();
            UpdateCornerRadius();
            UpdateGeometry();
            ApplyRadius();

            ElementCompositionPreview.SetElementChildVisual(visualTarget, rootVisual);
            pointerHub = PointerTrackingHub.Subscribe(control, this);
        }

        private void Disconnect()
        {
            if (!connected) return;
            connected = false;
            visible = false;

            if (cornerRadiusToken != 0 && cornerRadiusProperty is not null)
            {
                control.UnregisterPropertyChangedCallback(cornerRadiusProperty, cornerRadiusToken);
                cornerRadiusToken = 0;
                cornerRadiusProperty = null;
            }

            if (pointerHub is not null)
            {
                pointerHub.Unsubscribe(this);
                pointerHub = null;
            }

            if (visualTarget is not null)
            {
                ElementCompositionPreview.SetElementChildVisual(visualTarget, null);
                visualTarget = null;
            }

            rootVisual?.StopAnimation("Size");
            rootVisual?.StopAnimation("Opacity");
            surfaceVisual?.StopAnimation("Size");
            borderVisual?.StopAnimation("Size");
            clip?.StopAnimation("Right");
            clip?.StopAnimation("Bottom");

            fadeInAnim?.Dispose(); fadeInAnim = null;
            fadeOutAnim?.Dispose(); fadeOutAnim = null;
            borderShape?.Dispose(); borderShape = null;
            borderGeometry?.Dispose(); borderGeometry = null;
            borderBrush?.Dispose(); borderBrush = null;
            borderVisual?.Dispose(); borderVisual = null;
            surfaceBrush?.Dispose(); surfaceBrush = null;
            surfaceVisual?.Dispose(); surfaceVisual = null;
            clip?.Dispose(); clip = null;
            rootVisual?.Dispose(); rootVisual = null;
        }

        private void ApplyRadius()
        {
            float r = (float)radius;
            if (surfaceBrush is not null) surfaceBrush.EllipseRadius = new Vector2(r, r);
            if (borderBrush is not null) borderBrush.EllipseRadius = new Vector2(r * 0.72f, r * 0.72f);
        }

        private void UpdateCornerRadius()
        {
            if (clip is null) return;
            var cr = GetCornerRadius(control);
            clip.TopLeftRadius = new Vector2((float)cr.TopLeft);
            clip.TopRightRadius = new Vector2((float)cr.TopRight);
            clip.BottomLeftRadius = new Vector2((float)cr.BottomLeft);
            clip.BottomRightRadius = new Vector2((float)cr.BottomRight);

            if (borderGeometry is not null)
            {
                float r = (float)Math.Max(0.0, cr.TopLeft);
                borderGeometry.CornerRadius = new Vector2(r, r);
            }
        }

        private void UpdateGeometry()
        {
            if (borderGeometry is null) return;
            borderGeometry.Size = new Vector2(
                Math.Max(0f, (float)control.ActualWidth - 1f),
                Math.Max(0f, (float)control.ActualHeight - 1f));
        }

        private void UpdateThemeColors()
        {
            if (surfaceVisual is null || borderShape is null) return;
            var compositor = surfaceVisual.Compositor;
            float r = (float)radius;

            var newSurfaceBrush = compositor.CreateRadialGradientBrush();
            newSurfaceBrush.MappingMode = CompositionMappingMode.Absolute;
            newSurfaceBrush.EllipseRadius = new Vector2(r, r);
            newSurfaceBrush.EllipseCenter = lastCenter;

            var newBorderBrush = compositor.CreateRadialGradientBrush();
            newBorderBrush.MappingMode = CompositionMappingMode.Absolute;
            newBorderBrush.EllipseRadius = new Vector2(r * 0.72f, r * 0.72f);
            newBorderBrush.EllipseCenter = lastCenter;

            if (control.ActualTheme == ElementTheme.Light)
            {
                newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(0f, Color.FromArgb(14, 15, 23, 42)));
                newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(0.55f, Color.FromArgb(5, 15, 23, 42)));
                newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(1f, Color.FromArgb(0, 15, 23, 42)));

                newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(0f, Color.FromArgb(68, 15, 23, 42)));
                newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(0.45f, Color.FromArgb(20, 15, 23, 42)));
                newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(1f, Color.FromArgb(0, 15, 23, 42)));
            }
            else
            {
                newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(0f, Color.FromArgb(16, 255, 255, 255)));
                newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(0.5f, Color.FromArgb(5, 255, 255, 255)));
                newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(1f, Color.FromArgb(0, 255, 255, 255)));

                newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(0f, Color.FromArgb(48, 255, 255, 255)));
                newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(0.4f, Color.FromArgb(12, 255, 255, 255)));
                newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(1f, Color.FromArgb(0, 255, 255, 255)));
            }

            var oldSurface = surfaceBrush;
            var oldBorder = borderBrush;
            surfaceBrush = newSurfaceBrush;
            borderBrush = newBorderBrush;
            surfaceVisual.Brush = newSurfaceBrush;
            borderShape.StrokeBrush = newBorderBrush;
            oldSurface?.Dispose();
            oldBorder?.Dispose();
        }

        private void SetVisible(bool isVisible)
        {
            if (visible == isVisible || rootVisual is null) return;
            visible = isVisible;

            var anim = isVisible ? fadeInAnim : fadeOutAnim;
            if (anim is not null)
            {
                rootVisual.StartAnimation("Opacity", anim);
            }
            else
            {
                rootVisual.Opacity = isVisible ? 1f : 0f;
            }
        }

        void IPointerTrackingListener.OnRootPointerMoved(UIElement root, Point position)
        {
            if (!connected
                || surfaceBrush is null
                || borderBrush is null
                || control.Visibility != Visibility.Visible)
            {
                return;
            }

            double w = control.ActualWidth;
            double h = control.ActualHeight;
            if (w <= 1 || h <= 1) return;

            Point topLeft;
            try
            {
                topLeft = control.TransformToVisual(root).TransformPoint(default);
            }
            catch
            {
                return;
            }

            float lx = (float)(position.X - topLeft.X);
            float ly = (float)(position.Y - topLeft.Y);

            float clampedX = Math.Clamp(lx, 0f, (float)w);
            float clampedY = Math.Clamp(ly, 0f, (float)h);
            float dx = lx - clampedX;
            float dy = ly - clampedY;

            const float activationMargin = 36f;
            if (dx * dx + dy * dy <= activationMargin * activationMargin)
            {
                var center = new Vector2(lx, ly);
                lastCenter = center;
                surfaceBrush.EllipseCenter = center;
                borderBrush.EllipseCenter = center;
                SetVisible(true);
            }
            else
            {
                SetVisible(false);
            }
        }

        void IPointerTrackingListener.OnRootPointerExited()
        {
            SetVisible(false);
        }
    }
}
