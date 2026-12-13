using System.Diagnostics;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace Haiyu.Controls;

/// <summary>
/// Lightweight Win2D particle overlay designed to sit above ApplicationBackgroundControl.
/// Uses CanvasControl (CanvasImageSource with true premultiplied alpha) instead of
/// CanvasAnimatedControl (SwapChainPanel) so it never occludes system Composition
/// ExternalBackdropLink wallpapers or MediaPlayerPresenter video surfaces behind it.
/// </summary>
public sealed partial class AmbientParticleOverlay : Grid
{
    private struct Particle
    {
        public float X;
        public float Y;
        public float Radius;
        public float Vx;
        public float Vy;
        public float BaseAlpha;
        public float Phase;
        public float Speed;
        public int SpriteIndex;
    }

    private const int DefaultParticleCount = 64;
    private const float SpriteSize = 32f;

    private CanvasControl? canvas;
    private CanvasRenderTarget?[] sprites = new CanvasRenderTarget?[3];
    private Particle[] particles = [];
    private readonly Random rng = new();
    private readonly Stopwatch clock = new();
    private double lastTimestamp;
    private bool renderingSubscribed;
    private bool particlesInitialized;
    private bool isSuspendedForBackground;

    public bool IsParticlesEnabled
    {
        get => (bool)GetValue(IsParticlesEnabledProperty);
        set => SetValue(IsParticlesEnabledProperty, value);
    }

    public static readonly DependencyProperty IsParticlesEnabledProperty = DependencyProperty.Register(
        nameof(IsParticlesEnabled),
        typeof(bool),
        typeof(AmbientParticleOverlay),
        new PropertyMetadata(true, OnOverlayStateChanged)
    );

    public bool IsPaused
    {
        get => (bool)GetValue(IsPausedProperty);
        set => SetValue(IsPausedProperty, value);
    }

    public static readonly DependencyProperty IsPausedProperty = DependencyProperty.Register(
        nameof(IsPaused),
        typeof(bool),
        typeof(AmbientParticleOverlay),
        new PropertyMetadata(false, OnOverlayStateChanged)
    );

    public double ParticleOpacity
    {
        get => (double)GetValue(ParticleOpacityProperty);
        set => SetValue(ParticleOpacityProperty, value);
    }

    public static readonly DependencyProperty ParticleOpacityProperty = DependencyProperty.Register(
        nameof(ParticleOpacity),
        typeof(double),
        typeof(AmbientParticleOverlay),
        new PropertyMetadata(0.85, OnOverlayStateChanged)
    );

    public int ParticleCount
    {
        get => (int)GetValue(ParticleCountProperty);
        set => SetValue(ParticleCountProperty, value);
    }

    public static readonly DependencyProperty ParticleCountProperty = DependencyProperty.Register(
        nameof(ParticleCount),
        typeof(int),
        typeof(AmbientParticleOverlay),
        new PropertyMetadata(DefaultParticleCount, OnOverlayStateChanged)
    );

    private static void OnOverlayStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AmbientParticleOverlay overlay)
        {
            overlay.SyncRenderState();
        }
    }

    public AmbientParticleOverlay()
    {
        IsHitTestVisible = false;
        Background = null;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (isSuspendedForBackground) return;
        EnsureCanvas();
        SyncRenderState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        StopRenderingLoop();
        ReleaseCanvas();
    }

    internal void SuspendResources()
    {
        isSuspendedForBackground = true;
        StopRenderingLoop();
        ReleaseCanvas();
    }

    internal void ResumeResources()
    {
        if (!isSuspendedForBackground) return;
        isSuspendedForBackground = false;
        if (IsLoaded)
        {
            EnsureCanvas();
            SyncRenderState();
        }
    }

    private void EnsureCanvas()
    {
        if (canvas is not null) return;

        var ctrl = new CanvasControl
        {
            ClearColor = Colors.Transparent,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };

        ctrl.CreateResources += OnCreateResources;
        ctrl.Draw += OnDraw;

        canvas = ctrl;
        Children.Add(ctrl);
    }

    private void ReleaseCanvas()
    {
        var ctrl = canvas;
        canvas = null;

        if (ctrl is not null)
        {
            ctrl.CreateResources -= OnCreateResources;
            ctrl.Draw -= OnDraw;
            Children.Remove(ctrl);
            ctrl.RemoveFromVisualTree();
        }

        DisposeSprites();
    }

    private void SyncRenderState()
    {
        bool active = !isSuspendedForBackground && IsParticlesEnabled && !IsPaused && ParticleOpacity > 0.01;
        if (canvas is not null)
        {
            canvas.Visibility = IsParticlesEnabled ? Visibility.Visible : Visibility.Collapsed;
        }

        if (active && canvas is not null)
        {
            StartRenderingLoop();
        }
        else
        {
            StopRenderingLoop();
        }
    }

    private void StartRenderingLoop()
    {
        if (renderingSubscribed) return;
        renderingSubscribed = true;
        clock.Restart();
        lastTimestamp = 0;
        CompositionTarget.Rendering += OnCompositionRendering;
    }

    private void StopRenderingLoop()
    {
        if (!renderingSubscribed) return;
        renderingSubscribed = false;
        CompositionTarget.Rendering -= OnCompositionRendering;
        clock.Stop();
    }

    private void OnCompositionRendering(object? sender, object e)
    {
        if (canvas is null || ActualWidth <= 1 || ActualHeight <= 1) return;

        double now = clock.Elapsed.TotalSeconds;
        float dt = (float)Math.Clamp(now - lastTimestamp, 0.0, 0.05);
        lastTimestamp = now;

        float w = (float)ActualWidth;
        float h = (float)ActualHeight;
        EnsureParticles(w, h);

        float total = (float)now;
        for (int i = 0; i < particles.Length; i++)
        {
            ref var p = ref particles[i];
            p.X += (p.Vx + MathF.Sin(total * p.Speed + p.Phase) * 14f) * dt;
            p.Y += p.Vy * dt;

            if (p.Y < -24f || p.X < -32f || p.X > w + 32f)
            {
                p = CreateParticle(w, h, randomY: false);
            }
        }

        canvas.Invalidate();
    }

    private void OnCreateResources(CanvasControl sender, CanvasCreateResourcesEventArgs args)
    {
        DisposeSprites();
        sprites[0] = CreateGlowSprite(sender, Color.FromArgb(255, 255, 255, 255), Color.FromArgb(145, 224, 242, 254));
        sprites[1] = CreateGlowSprite(sender, Color.FromArgb(255, 167, 243, 208), Color.FromArgb(155, 34, 229, 138));
        sprites[2] = CreateGlowSprite(sender, Color.FromArgb(255, 221, 214, 254), Color.FromArgb(160, 167, 139, 250));
    }

    private static CanvasRenderTarget CreateGlowSprite(ICanvasResourceCreator creator, Color coreColor, Color haloColor)
    {
        var target = new CanvasRenderTarget(creator, SpriteSize, SpriteSize, 96f);
        using var ds = target.CreateDrawingSession();
        ds.Clear(Colors.Transparent);

        var center = new Vector2(SpriteSize * 0.5f, SpriteSize * 0.5f);
        float radius = SpriteSize * 0.5f;

        using var brush = new CanvasRadialGradientBrush(
            creator,
            [
                new CanvasGradientStop { Position = 0.0f, Color = coreColor },
                new CanvasGradientStop { Position = 0.28f, Color = haloColor },
                new CanvasGradientStop { Position = 1.0f, Color = Color.FromArgb(0, haloColor.R, haloColor.G, haloColor.B) },
            ])
        {
            Center = center,
            RadiusX = radius,
            RadiusY = radius,
        };

        ds.FillCircle(center, radius, brush);
        return target;
    }

    private void DisposeSprites()
    {
        for (int i = 0; i < sprites.Length; i++)
        {
            sprites[i]?.Dispose();
            sprites[i] = null;
        }
    }

    private void EnsureParticles(float w, float h)
    {
        int desired = Math.Clamp(ParticleCount, 8, 120);
        if (particlesInitialized && particles.Length == desired) return;

        particles = new Particle[desired];
        for (int i = 0; i < desired; i++)
        {
            particles[i] = CreateParticle(w, h, randomY: true);
        }
        particlesInitialized = true;
    }

    private Particle CreateParticle(float w, float h, bool randomY)
    {
        float roll = (float)rng.NextDouble();
        int spriteIndex = roll > 0.62f ? 2 : (roll > 0.30f ? 1 : 0);
        float depth = 0.55f + (float)rng.NextDouble() * 0.85f;

        return new Particle
        {
            X = (float)rng.NextDouble() * w,
            Y = randomY ? (float)rng.NextDouble() * h : h + 16f + (float)rng.NextDouble() * 48f,
            Radius = (3.2f + (float)rng.NextDouble() * 5.4f) * depth,
            Vx = ((float)rng.NextDouble() - 0.5f) * 22f,
            Vy = -(26f + (float)rng.NextDouble() * 38f) * depth,
            BaseAlpha = (0.38f + (float)rng.NextDouble() * 0.50f) * Math.Min(1f, depth + 0.15f),
            Phase = (float)(rng.NextDouble() * Math.PI * 2.0),
            Speed = 1.4f + (float)rng.NextDouble() * 1.9f,
            SpriteIndex = spriteIndex,
        };
    }

    private void OnDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (!IsParticlesEnabled || !particlesInitialized) return;

        float masterOpacity = (float)Math.Clamp(ParticleOpacity, 0.0, 1.0);
        if (masterOpacity <= 0.01f) return;

        float total = (float)clock.Elapsed.TotalSeconds;
        var ds = args.DrawingSession;

        for (int i = 0; i < particles.Length; i++)
        {
            ref readonly var p = ref particles[i];
            var sprite = sprites[p.SpriteIndex];
            if (sprite is null) continue;

            float flicker = 0.68f + 0.32f * MathF.Sin(total * (p.Speed * 1.4f) + p.Phase);
            float alpha = Math.Clamp(p.BaseAlpha * flicker * masterOpacity, 0f, 1f);
            if (alpha <= 0.01f) continue;

            float d = p.Radius * 2f;
            var dest = new Rect(p.X - p.Radius, p.Y - p.Radius, d, d);
            ds.DrawImage(sprite, dest, sprite.Bounds, alpha);
        }
    }
}
