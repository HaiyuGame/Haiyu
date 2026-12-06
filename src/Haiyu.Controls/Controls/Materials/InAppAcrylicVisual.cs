// C# adaptation of HO-COOH/WinUIEssentials InAppAcrylicVisual and PlacementVisualBase.
// Copyright (c) 2023 HO-COOH. MIT license: ../../ThirdParty/WinUIEssentials/LICENSE.txt.
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using WComposition = Windows.UI.Composition;
using MComposition = Microsoft.UI.Composition;

namespace Haiyu.Controls;

/// <summary>
/// A decorative acrylic surface using the system compositor's backdrop sampling,
/// bridged into WinUI through ContentExternalBackdropLink. Place behind content,
/// not inside the Background property. No dependency on WinUI3Package.dll.
/// Includes an optional Composition pointer-tracking reveal spotlight and border highlight.
/// </summary>
public sealed partial class InAppAcrylicVisual : Control, IPointerTrackingListener
{
    private ElementTheme? appliedTheme;
    private ExternalBackdropLink? link;
    private WComposition.Compositor? systemCompositor;
    private WComposition.CompositionColorBrush? tint;
    private WComposition.CompositionColorBrush? luminosity;
    private WComposition.CompositionBackdropBrush? backdrop;
    private WComposition.CompositionEffectFactory? factory;
    private WComposition.CompositionEffectBrush? effectBrush;
    private WComposition.ImplicitAnimationCollection? colorAnimations;
    private WComposition.ColorKeyFrameAnimation? colorAnimation;

    private MComposition.ContainerVisual? rootContainer;
    private MComposition.Visual? placement;
    private MComposition.RectangleClip? clip;
    private MComposition.RectangleClip? placementClip;

    // Pointer spotlight & border reveal visuals (Microsoft.UI.Composition)
    private MComposition.ContainerVisual? spotlightLayer;
    private MComposition.SpriteVisual? spotlightSurface;
    private MComposition.CompositionRadialGradientBrush? surfaceBrush;
    private MComposition.ShapeVisual? spotlightBorder;
    private MComposition.CompositionRoundedRectangleGeometry? borderGeometry;
    private MComposition.CompositionSpriteShape? borderShape;
    private MComposition.CompositionRadialGradientBrush? borderBrush;
    private MComposition.ScalarKeyFrameAnimation? fadeInAnim;
    private MComposition.ScalarKeyFrameAnimation? fadeOutAnim;
    private PointerTrackingHub? pointerHub;
    private bool spotlightVisible;
    private Vector2 lastSpotlightCenter;

    public bool IsPointerSpotlightEnabled
    {
        get => (bool)GetValue(IsPointerSpotlightEnabledProperty);
        set => SetValue(IsPointerSpotlightEnabledProperty, value);
    }

    public static readonly DependencyProperty IsPointerSpotlightEnabledProperty = DependencyProperty.Register(
        nameof(IsPointerSpotlightEnabled),
        typeof(bool),
        typeof(InAppAcrylicVisual),
        new PropertyMetadata(true, OnSpotlightPropertyChanged)
    );

    public double SpotlightRadius
    {
        get => (double)GetValue(SpotlightRadiusProperty);
        set => SetValue(SpotlightRadiusProperty, value);
    }

    public static readonly DependencyProperty SpotlightRadiusProperty = DependencyProperty.Register(
        nameof(SpotlightRadius),
        typeof(double),
        typeof(InAppAcrylicVisual),
        new PropertyMetadata(130.0, OnSpotlightPropertyChanged)
    );

    private static void OnSpotlightPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InAppAcrylicVisual visual)
        {
            visual.UpdateSpotlightConfiguration();
        }
    }

    public InAppAcrylicVisual()
    {
        IsTabStop = false;
        IsHitTestVisible = false;
        Loaded += (_, _) => Connect();
        Unloaded += (_, _) => Disconnect();
        SizeChanged += (_, _) => UpdateBorderGeometry();
        ActualThemeChanged += (_, _) => UpdateColors();
        // A reattached control may update its inherited ActualTheme without
        // raising ActualThemeChanged. Reconcile only when the value differs.
        LayoutUpdated += (_, _) =>
        {
            if (tint is not null && appliedTheme != ActualTheme) UpdateColors();
        };
        RegisterPropertyChangedCallback(CornerRadiusProperty, (_, _) => UpdateCornerRadius());
    }

    private void Connect()
    {
        if (link is not null) return;
        try
        {
            var host = ElementCompositionPreview.GetElementVisual(this);
            var compositor = host.Compositor;
            link = ExternalBackdropLink.Create(compositor);
            link.ExternalBackdropBorderMode = MComposition.CompositionBorderMode.Soft;

            systemCompositor = new WComposition.Compositor();
            tint = systemCompositor.CreateColorBrush();
            luminosity = systemCompositor.CreateColorBrush();

            colorAnimation = systemCompositor.CreateColorKeyFrameAnimation();
            var animation = colorAnimation;
            {
                animation.Target = "Color";
                animation.InsertExpressionKeyFrame(1, "this.FinalValue");
                animation.Duration = TimeSpan.FromMilliseconds(250);
                colorAnimations = systemCompositor.CreateImplicitAnimationCollection();
                colorAnimations["Color"] = animation;
                tint.ImplicitAnimations = colorAnimations;
                luminosity.ImplicitAnimations = colorAnimations;
            }

            using var blur = new GaussianBlurEffect
            {
                BlurAmount = 30,
                Optimization = EffectOptimization.Balanced,
                BorderMode = EffectBorderMode.Hard,
                Source = new WComposition.CompositionEffectSourceParameter("Backdrop"),
            };
            using var luminosityEffect = new BlendEffect
            {
                Mode = BlendEffectMode.Color,
                Background = blur,
                Foreground = new WComposition.CompositionEffectSourceParameter("Luminosity"),
            };
            using var tintEffect = new BlendEffect
            {
                Mode = BlendEffectMode.Luminosity,
                Background = luminosityEffect,
                Foreground = new WComposition.CompositionEffectSourceParameter("Tint"),
            };
            factory = systemCompositor.CreateEffectFactory(tintEffect);
            effectBrush = factory.CreateBrush();
            backdrop = systemCompositor.CreateBackdropBrush();
            effectBrush.SetSourceParameter("Backdrop", backdrop);
            effectBrush.SetSourceParameter("Luminosity", luminosity);
            effectBrush.SetSourceParameter("Tint", tint);
            link.SystemBackdrop = effectBrush;

            placement = link.PlacementVisual;
            placement.BorderMode = MComposition.CompositionBorderMode.Soft;

            rootContainer = compositor.CreateContainerVisual();
            rootContainer.BorderMode = MComposition.CompositionBorderMode.Soft;
            clip = compositor.CreateRectangleClip();
            placementClip = compositor.CreateRectangleClip();
            using (var size = compositor.CreateExpressionAnimation("host.Size"))
            using (var right = compositor.CreateExpressionAnimation("host.Size.X"))
            using (var bottom = compositor.CreateExpressionAnimation("host.Size.Y"))
            {
                size.SetReferenceParameter("host", host);
                right.SetReferenceParameter("host", host);
                bottom.SetReferenceParameter("host", host);

                rootContainer.StartAnimation("Size", size);
                placement.StartAnimation("Size", size);
                clip.StartAnimation("Right", right);
                clip.StartAnimation("Bottom", bottom);
                placementClip.StartAnimation("Right", right);
                placementClip.StartAnimation("Bottom", bottom);

                // Spotlight overlay layer (surface radial glow + 1px border highlight)
                spotlightLayer = compositor.CreateContainerVisual();
                spotlightLayer.Opacity = 0f;
                spotlightLayer.StartAnimation("Size", size);

                spotlightSurface = compositor.CreateSpriteVisual();
                spotlightSurface.StartAnimation("Size", size);

                borderGeometry = compositor.CreateRoundedRectangleGeometry();
                borderGeometry.Offset = new Vector2(0.5f, 0.5f);

                borderShape = compositor.CreateSpriteShape(borderGeometry);
                borderShape.StrokeThickness = 1.0f;

                spotlightBorder = compositor.CreateShapeVisual();
                spotlightBorder.BorderMode = MComposition.CompositionBorderMode.Soft;
                spotlightBorder.Shapes.Add(borderShape);
                spotlightBorder.StartAnimation("Size", size);

                spotlightLayer.Children.InsertAtTop(spotlightSurface);
                spotlightLayer.Children.InsertAtTop(spotlightBorder);
            }

            fadeInAnim = compositor.CreateScalarKeyFrameAnimation();
            fadeInAnim.InsertKeyFrame(1f, 1f);
            fadeInAnim.Duration = TimeSpan.FromMilliseconds(160);

            fadeOutAnim = compositor.CreateScalarKeyFrameAnimation();
            fadeOutAnim.InsertKeyFrame(1f, 0f);
            fadeOutAnim.Duration = TimeSpan.FromMilliseconds(260);

            // ContentExternalBackdropLink requires the rounded clip directly on placement.Clip;
            // parent ContainerVisual.Clip does not clip the external system backdrop surface.
            placement.Clip = placementClip;
            rootContainer.Clip = clip;
            rootContainer.Children.InsertAtBottom(placement);
            rootContainer.Children.InsertAtTop(spotlightLayer);

            UpdateColors();
            UpdateCornerRadius();
            UpdateBorderGeometry();
            UpdateSpotlightConfiguration();

            ElementCompositionPreview.SetElementChildVisual(this, rootContainer);
        }
        catch
        {
            Disconnect();
            throw;
        }
    }

    private void UpdateColors()
    {
        if (tint is null || luminosity is null) return;
        appliedTheme = ActualTheme;
        bool light = appliedTheme == ElementTheme.Light;
        luminosity.ImplicitAnimations = null;
        luminosity.Color = light ? Color.FromArgb(217, 252, 252, 252) : Color.FromArgb(245, 44, 44, 44);
        tint.Color = light ? Color.FromArgb(0, 252, 252, 252) : Color.FromArgb(38, 44, 44, 44);

        RebuildSpotlightBrushes();

        if (IsPointerSpotlightEnabled && link is not null)
        {
            pointerHub ??= PointerTrackingHub.Subscribe(this, this);
        }

        if (rootContainer is not null && ElementCompositionPreview.GetElementChildVisual(this) != rootContainer)
        {
            ElementCompositionPreview.SetElementChildVisual(this, rootContainer);
        }
    }

    private void RebuildSpotlightBrushes()
    {
        if (spotlightSurface is null || borderShape is null) return;

        bool light = appliedTheme == ElementTheme.Light;
        var compositor = spotlightSurface.Compositor;
        float radius = (float)Math.Clamp(SpotlightRadius, 40.0, 400.0);

        var newSurfaceBrush = compositor.CreateRadialGradientBrush();
        newSurfaceBrush.MappingMode = MComposition.CompositionMappingMode.Absolute;
        newSurfaceBrush.EllipseRadius = new Vector2(radius, radius);
        newSurfaceBrush.EllipseCenter = lastSpotlightCenter;

        var newBorderBrush = compositor.CreateRadialGradientBrush();
        newBorderBrush.MappingMode = MComposition.CompositionMappingMode.Absolute;
        newBorderBrush.EllipseRadius = new Vector2(radius * 0.65f, radius * 0.65f);
        newBorderBrush.EllipseCenter = lastSpotlightCenter;

        if (light)
        {
            newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(0f, Color.FromArgb(16, 15, 23, 42)));
            newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(0.55f, Color.FromArgb(6, 15, 23, 42)));
            newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(1f, Color.FromArgb(0, 15, 23, 42)));

            newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(0f, Color.FromArgb(64, 15, 23, 42)));
            newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(0.45f, Color.FromArgb(18, 15, 23, 42)));
            newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(1f, Color.FromArgb(0, 15, 23, 42)));
        }
        else
        {
            newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(0f, Color.FromArgb(18, 255, 255, 255)));
            newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(0.5f, Color.FromArgb(6, 255, 255, 255)));
            newSurfaceBrush.ColorStops.Add(compositor.CreateColorGradientStop(1f, Color.FromArgb(0, 255, 255, 255)));

            newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(0f, Color.FromArgb(52, 255, 255, 255)));
            newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(0.4f, Color.FromArgb(14, 255, 255, 255)));
            newBorderBrush.ColorStops.Add(compositor.CreateColorGradientStop(1f, Color.FromArgb(0, 255, 255, 255)));
        }

        var oldSurface = surfaceBrush;
        var oldBorder = borderBrush;
        surfaceBrush = newSurfaceBrush;
        borderBrush = newBorderBrush;
        spotlightSurface.Brush = newSurfaceBrush;
        borderShape.StrokeBrush = newBorderBrush;
        oldSurface?.Dispose();
        oldBorder?.Dispose();
    }

    private void UpdateCornerRadius()
    {
        if (clip is null) return;
        var r = CornerRadius;
        var tl = new Vector2((float)r.TopLeft);
        var tr = new Vector2((float)r.TopRight);
        var bl = new Vector2((float)r.BottomLeft);
        var br = new Vector2((float)r.BottomRight);

        clip.TopLeftRadius = tl;
        clip.TopRightRadius = tr;
        clip.BottomLeftRadius = bl;
        clip.BottomRightRadius = br;

        if (placementClip is not null)
        {
            placementClip.TopLeftRadius = tl;
            placementClip.TopRightRadius = tr;
            placementClip.BottomLeftRadius = bl;
            placementClip.BottomRightRadius = br;
        }

        if (borderGeometry is not null)
        {
            float radius = (float)Math.Max(0.0, r.TopLeft);
            borderGeometry.CornerRadius = new Vector2(radius, radius);
        }

        // Seamless edge-to-edge panels (CornerRadius == 0, e.g. nav rail / titlebar seam)
        // should not draw an inner border stroke to avoid bright dividing lines.
        if (spotlightBorder is not null)
        {
            bool hasRounding = r.TopLeft > 0 || r.TopRight > 0 || r.BottomLeft > 0 || r.BottomRight > 0;
            spotlightBorder.IsVisible = hasRounding;
        }
    }

    private void UpdateBorderGeometry()
    {
        if (borderGeometry is null) return;
        float w = Math.Max(0f, (float)ActualWidth - 1f);
        float h = Math.Max(0f, (float)ActualHeight - 1f);
        borderGeometry.Size = new Vector2(w, h);
    }

    private void UpdateSpotlightConfiguration()
    {
        float radius = (float)Math.Clamp(SpotlightRadius, 40.0, 400.0);
        if (surfaceBrush is not null)
        {
            surfaceBrush.EllipseRadius = new Vector2(radius, radius);
        }
        if (borderBrush is not null)
        {
            borderBrush.EllipseRadius = new Vector2(radius * 0.65f, radius * 0.65f);
        }

        if (link is null) return;

        if (IsPointerSpotlightEnabled)
        {
            pointerHub ??= PointerTrackingHub.Subscribe(this, this);
        }
        else
        {
            if (pointerHub is not null)
            {
                pointerHub.Unsubscribe(this);
                pointerHub = null;
            }
            SetSpotlightVisible(false);
        }
    }

    private void SetSpotlightVisible(bool visible)
    {
        if (spotlightVisible == visible || spotlightLayer is null) return;
        spotlightVisible = visible;

        var anim = visible ? fadeInAnim : fadeOutAnim;
        if (anim is not null)
        {
            spotlightLayer.StartAnimation("Opacity", anim);
        }
        else
        {
            spotlightLayer.Opacity = visible ? 1f : 0f;
        }
    }

    void IPointerTrackingListener.OnRootPointerMoved(UIElement root, Point position)
    {
        if (!IsPointerSpotlightEnabled
            || surfaceBrush is null
            || borderBrush is null
            || Visibility != Visibility.Visible)
        {
            return;
        }

        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 1 || h <= 1) return;

        Point topLeft;
        try
        {
            topLeft = TransformToVisual(root).TransformPoint(default);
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

        // Only activate when hovering over the element or within a tight 24px margin,
        // preventing distant neighboring pills/buttons from lighting up simultaneously.
        const float activationMargin = 24f;
        if (dx * dx + dy * dy <= activationMargin * activationMargin)
        {
            var center = new Vector2(lx, ly);
            lastSpotlightCenter = center;
            surfaceBrush.EllipseCenter = center;
            borderBrush.EllipseCenter = center;
            SetSpotlightVisible(true);
        }
        else
        {
            SetSpotlightVisible(false);
        }
    }

    void IPointerTrackingListener.OnRootPointerExited()
    {
        SetSpotlightVisible(false);
    }

    private void Disconnect()
    {
        if (pointerHub is not null)
        {
            pointerHub.Unsubscribe(this);
            pointerHub = null;
        }
        spotlightVisible = false;

        ElementCompositionPreview.SetElementChildVisual(this, null);
        if (link is not null) link.SystemBackdrop = null;

        rootContainer?.StopAnimation("Size");
        placement?.StopAnimation("Size");
        spotlightLayer?.StopAnimation("Size");
        spotlightLayer?.StopAnimation("Opacity");
        spotlightSurface?.StopAnimation("Size");
        spotlightBorder?.StopAnimation("Size");
        clip?.StopAnimation("Right");
        clip?.StopAnimation("Bottom");
        placementClip?.StopAnimation("Right");
        placementClip?.StopAnimation("Bottom");

        fadeInAnim?.Dispose(); fadeInAnim = null;
        fadeOutAnim?.Dispose(); fadeOutAnim = null;
        borderShape?.Dispose(); borderShape = null;
        borderGeometry?.Dispose(); borderGeometry = null;
        borderBrush?.Dispose(); borderBrush = null;
        spotlightBorder?.Dispose(); spotlightBorder = null;
        surfaceBrush?.Dispose(); surfaceBrush = null;
        spotlightSurface?.Dispose(); spotlightSurface = null;
        spotlightLayer?.Dispose(); spotlightLayer = null;
        rootContainer?.Dispose(); rootContainer = null;

        placement?.Dispose(); placement = null;
        placementClip?.Dispose(); placementClip = null;
        clip?.Dispose(); clip = null;
        link?.Dispose(); link = null;
        effectBrush?.Dispose(); effectBrush = null;
        factory?.Dispose(); factory = null;
        backdrop?.Dispose(); backdrop = null;
        tint?.Dispose(); tint = null;
        luminosity?.Dispose(); luminosity = null;
        colorAnimations?.Dispose(); colorAnimations = null;
        colorAnimation?.Dispose(); colorAnimation = null;
        systemCompositor?.Dispose(); systemCompositor = null;
        appliedTheme = null;
    }
}
