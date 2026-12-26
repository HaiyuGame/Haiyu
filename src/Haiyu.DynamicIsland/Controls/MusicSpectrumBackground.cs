using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Models.Music;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;

namespace Haiyu.DynamicIsland.Controls;

/// <summary>
/// 低 GPU 占用、零每帧堆分配的 Win2D 模糊音频可视化背景控件。
/// 将精简频谱绘制到半分辨率 96-DPI 离屏 <see cref="CanvasRenderTarget"/>，
/// 再在同一次 Win2D 绘制管线中执行单次 <see cref="GaussianBlurEffect"/> 输出，
/// 彻底避免叠加独立 <c>GlassBlurCard</c> 带来的 DWM 二次全分辨率模糊与内存泄漏。
/// </summary>
[TemplatePart(Name = PartSpectrumCanvas, Type = typeof(CanvasControl))]
public partial class MusicSpectrumBackground : Control
{
    private const string PartSpectrumCanvas = "PART_SpectrumCanvas";
    private const int VisualBands = 24;
    private const float AttackFactor = 0.42f;
    private const float DecayFactor = 0.14f;
    private const float RestEpsilon = 0.004f;
    private const float OffscreenDpi = 96f;

    private readonly float[] _rawBands = new float[VisualBands];
    private readonly float[] _displayBands = new float[VisualBands];
    private readonly Vector2[] _unitCircle = new Vector2[VisualBands + 1];

    private CanvasControl? _canvas;
    private CanvasRenderTarget? _offscreenTarget;
    private GaussianBlurEffect? _blurEffect;
    private DispatcherQueueTimer? _renderTimer;
    private IMusicPlayerService? _registeredSource;
    private int _offscreenWidth;
    private int _offscreenHeight;
    private float _phase;
    private bool _isLoaded;
    private bool _pendingClearFrame;

    public MusicSpectrumBackground()
    {
        DefaultStyleKey = typeof(MusicSpectrumBackground);
        IsTabStop = false;
        IsHitTestVisible = false;

        for (int i = 0; i <= VisualBands; i++)
        {
            float angle = i * (2f * MathF.PI / VisualBands) - MathF.PI * 0.5f;
            _unitCircle[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ActualThemeChanged += (_, _) => RequestSingleRedraw();
    }

    public MusicVisualizerMode Mode
    {
        get => (MusicVisualizerMode)GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    public static readonly DependencyProperty ModeProperty =
        DependencyProperty.Register(
            nameof(Mode),
            typeof(MusicVisualizerMode),
            typeof(MusicSpectrumBackground),
            new PropertyMetadata(MusicVisualizerMode.MirrorBars, OnRenderStateChanged)
        );

    public Color AccentColor
    {
        get => (Color)GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    public static readonly DependencyProperty AccentColorProperty =
        DependencyProperty.Register(
            nameof(AccentColor),
            typeof(Color),
            typeof(MusicSpectrumBackground),
            new PropertyMetadata(Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8), OnAccentChanged)
        );

    public bool IsPlaying
    {
        get => (bool)GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public static readonly DependencyProperty IsPlayingProperty =
        DependencyProperty.Register(
            nameof(IsPlaying),
            typeof(bool),
            typeof(MusicSpectrumBackground),
            new PropertyMetadata(false, OnRenderStateChanged)
        );

    public double BlurAmount
    {
        get => (double)GetValue(BlurAmountProperty);
        set => SetValue(BlurAmountProperty, value);
    }

    public static readonly DependencyProperty BlurAmountProperty =
        DependencyProperty.Register(
            nameof(BlurAmount),
            typeof(double),
            typeof(MusicSpectrumBackground),
            new PropertyMetadata(14.0, OnBlurChanged)
        );

    public IMusicPlayerService? SpectrumSource
    {
        get => (IMusicPlayerService?)GetValue(SpectrumSourceProperty);
        set => SetValue(SpectrumSourceProperty, value);
    }

    public static readonly DependencyProperty SpectrumSourceProperty =
        DependencyProperty.Register(
            nameof(SpectrumSource),
            typeof(IMusicPlayerService),
            typeof(MusicSpectrumBackground),
            new PropertyMetadata(null, OnSpectrumSourceChanged)
        );

    protected override void OnApplyTemplate()
    {
        DetachCanvas();
        base.OnApplyTemplate();

        _canvas = GetTemplateChild(PartSpectrumCanvas) as CanvasControl;
        if (_canvas is not null)
        {
            _canvas.CreateResources += OnCanvasCreateResources;
            _canvas.Draw += OnCanvasDraw;
            _canvas.Visibility = Mode == MusicVisualizerMode.Off
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        if (_isLoaded)
        {
            SyncActivationState();
        }
    }

    private static void OnRenderStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MusicSpectrumBackground control)
        {
            control.SyncActivationState();
        }
    }

    private static void OnAccentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MusicSpectrumBackground control)
        {
            control.RequestSingleRedraw();
        }
    }

    private static void OnBlurChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MusicSpectrumBackground control && control._blurEffect is not null)
        {
            control._blurEffect.BlurAmount = control.GetHalfResBlurAmount();
            control.RequestSingleRedraw();
        }
    }

    private static void OnSpectrumSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MusicSpectrumBackground control)
        {
            control.SyncActivationState();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;
        SyncActivationState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = false;
        StopAndReleaseTimer();
        UpdateConsumerRegistration(wantActive: false);
        DisposeGpuResources();
        DetachCanvas(removeFromVisualTree: true);
        Array.Clear(_rawBands);
        Array.Clear(_displayBands);
    }

    private void UpdateConsumerRegistration(bool wantActive)
    {
        var target = wantActive ? SpectrumSource : null;
        var previous = _registeredSource;
        if (ReferenceEquals(previous, target))
        {
            return;
        }

        // 先递增新来源再递减旧来源，避免过渡帧内引用计数短暂归零。
        _registeredSource = target;
        target?.SetSpectrumConsumerActive(true);
        previous?.SetSpectrumConsumerActive(false);
    }

    private void SyncActivationState()
    {
        bool enabled = _isLoaded && Mode != MusicVisualizerMode.Off;
        if (_canvas is not null)
        {
            _canvas.Visibility = Mode == MusicVisualizerMode.Off
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        UpdateConsumerRegistration(wantActive: enabled && IsPlaying);

        if (!enabled)
        {
            StopAndReleaseTimer();
            Array.Clear(_rawBands);
            Array.Clear(_displayBands);
            if (_canvas is not null)
            {
                _pendingClearFrame = true;
                _canvas.Invalidate();
            }
            return;
        }

        EnsureRenderTimer();
        if (_renderTimer is not null && !_renderTimer.IsRunning)
        {
            _renderTimer.Start();
        }
    }

    private void EnsureRenderTimer()
    {
        if (_renderTimer is not null || !_isLoaded)
        {
            return;
        }

        var queue = DispatcherQueue;
        if (queue is null)
        {
            return;
        }

        // 限制为 30 FPS：模糊氛围背景肉眼完全流畅，且大幅降低 GPU 与 DWM 合成压力。
        _renderTimer = queue.CreateTimer();
        _renderTimer.Interval = TimeSpan.FromMilliseconds(33);
        _renderTimer.Tick += OnRenderTimerTick;
    }

    private void StopAndReleaseTimer()
    {
        if (_renderTimer is null)
        {
            return;
        }

        _renderTimer.Stop();
        _renderTimer.Tick -= OnRenderTimerTick;
        _renderTimer = null;
    }

    private void RequestSingleRedraw()
    {
        if (_isLoaded && Mode != MusicVisualizerMode.Off && _canvas is not null)
        {
            _canvas.Invalidate();
        }
    }

    private void OnRenderTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (!_isLoaded || _canvas is null || Mode == MusicVisualizerMode.Off)
        {
            sender.Stop();
            return;
        }

        bool hasLiveEnergy = false;
        if (IsPlaying && SpectrumSource is { } source)
        {
            hasLiveEnergy = source.TryCopySpectrumBands(_rawBands);
        }
        else
        {
            Array.Clear(_rawBands);
        }

        bool hasResidual = false;
        for (int i = 0; i < VisualBands; i++)
        {
            float current = _displayBands[i];
            float target = _rawBands[i];
            float factor = target > current ? AttackFactor : DecayFactor;
            float next = current + (target - current) * factor;
            if (next < RestEpsilon && target <= RestEpsilon)
            {
                next = 0f;
            }
            else
            {
                hasResidual = true;
            }
            _displayBands[i] = next;
        }

        if (IsPlaying && (hasLiveEnergy || hasResidual))
        {
            _phase += 0.018f;
            if (_phase > MathF.PI * 2f)
            {
                _phase -= MathF.PI * 2f;
            }
        }

        if (!IsPlaying && !hasResidual)
        {
            _pendingClearFrame = true;
            _canvas.Invalidate();
            sender.Stop();
            return;
        }

        _canvas.Invalidate();
    }

    private void OnCanvasCreateResources(CanvasControl sender, CanvasCreateResourcesEventArgs args)
    {
        DisposeGpuResources();
    }

    private void OnCanvasDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        float width = (float)sender.ActualWidth;
        float height = (float)sender.ActualHeight;
        if (width <= 1f || height <= 1f || Mode == MusicVisualizerMode.Off || _pendingClearFrame)
        {
            _pendingClearFrame = false;
            return;
        }

        int rtW = Math.Max(64, (int)Math.Ceiling(width * 0.5f));
        int rtH = Math.Max(32, (int)Math.Ceiling(height * 0.5f));
        EnsureOffscreenResources(sender, rtW, rtH);

        if (_offscreenTarget is null || _blurEffect is null)
        {
            return;
        }

        using (var rtSession = _offscreenTarget.CreateDrawingSession())
        {
            rtSession.Clear(Colors.Transparent);
            DrawSpectrumEffect(rtSession, rtW, rtH);
        }

        bool isLight = ActualTheme == ElementTheme.Light;
        float opacity = isLight ? 0.38f : 0.58f;
        _blurEffect.BlurAmount = GetHalfResBlurAmount();
        _blurEffect.Source = _offscreenTarget;

        args.DrawingSession.DrawImage(
            _blurEffect,
            new Rect(0, 0, width, height),
            new Rect(0, 0, rtW, rtH),
            opacity
        );
    }

    private void EnsureOffscreenResources(ICanvasResourceCreator creator, int width, int height)
    {
        if (
            _offscreenTarget is not null
            && Math.Abs(_offscreenWidth - width) <= 2
            && Math.Abs(_offscreenHeight - height) <= 2
        )
        {
            return;
        }

        _offscreenTarget?.Dispose();
        _offscreenTarget = new CanvasRenderTarget(creator, width, height, OffscreenDpi);
        _offscreenWidth = width;
        _offscreenHeight = height;

        _blurEffect ??= new GaussianBlurEffect
        {
            Optimization = EffectOptimization.Speed,
            BorderMode = EffectBorderMode.Soft,
        };
    }

    private void DrawSpectrumEffect(CanvasDrawingSession ds, float width, float height)
    {
        Color accent = AccentColor;
        Color secondary = CreateShiftedColor(accent, 42f);

        switch (Mode)
        {
            case MusicVisualizerMode.MirrorBars:
                DrawMirrorBars(ds, width, height, accent, secondary);
                break;
            case MusicVisualizerMode.Fan:
                DrawFan(ds, width, height, accent, secondary);
                break;
            case MusicVisualizerMode.Wave:
                DrawWave(ds, width, height, accent, secondary);
                break;
            case MusicVisualizerMode.RingWave:
                DrawRingWave(ds, width, height, accent, secondary);
                break;
        }
    }

    private void DrawMirrorBars(
        CanvasDrawingSession ds,
        float width,
        float height,
        Color accent,
        Color secondary
    )
    {
        float slotWidth = width / VisualBands;
        float barWidth = Math.Max(2f, slotWidth * 0.62f);
        float gap = (slotWidth - barWidth) * 0.5f;
        float midY = height * 0.5f;
        float maxHalf = midY * 0.92f;
        float radius = barWidth * 0.5f;

        for (int i = 0; i < VisualBands; i++)
        {
            float v = _displayBands[i];
            if (v <= RestEpsilon)
            {
                continue;
            }

            float halfH = Math.Max(2f, v * maxHalf);
            float t = i / (float)(VisualBands - 1);
            Color c = LerpColor(accent, secondary, t);
            c.A = (byte)(110 + 135 * v);

            float x = i * slotWidth + gap;
            ds.FillRoundedRectangle(x, midY - halfH, barWidth, halfH * 2f, radius, radius, c);
        }
    }

    private void DrawFan(
        CanvasDrawingSession ds,
        float width,
        float height,
        Color accent,
        Color secondary
    )
    {
        Vector2 center = new(width * 0.5f, height * 0.5f);
        float maxRadius = MathF.Min(width, height) * 0.72f;
        float angleStep = 2f * MathF.PI / VisualBands;

        for (int i = 0; i < VisualBands; i++)
        {
            float v = _displayBands[i];
            if (v <= RestEpsilon)
            {
                continue;
            }

            float r = maxRadius * (0.28f + 0.72f * v);
            float a0 = i * angleStep - MathF.PI * 0.5f + _phase;
            float a1 = a0 + angleStep * 0.92f;

            using var path = new CanvasPathBuilder(ds);
            path.BeginFigure(center);
            path.AddLine(center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * r);
            path.AddLine(center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * r);
            path.EndFigure(CanvasFigureLoop.Closed);

            using var geo = CanvasGeometry.CreatePath(path);
            float t = i / (float)VisualBands;
            Color c = LerpColor(accent, secondary, t);
            c.A = (byte)(95 + 145 * v);
            ds.FillGeometry(geo, c);
        }
    }

    private void DrawWave(
        CanvasDrawingSession ds,
        float width,
        float height,
        Color accent,
        Color secondary
    )
    {
        float midY = height * 0.5f;
        float amp = midY * 0.88f;
        float stepX = width / (VisualBands - 1);

        using var path = new CanvasPathBuilder(ds);
        for (int i = 0; i < VisualBands; i++)
        {
            float x = i * stepX;
            float y = midY - _displayBands[i] * amp;
            if (i == 0)
            {
                path.BeginFigure(x, y);
            }
            else
            {
                path.AddLine(x, y);
            }
        }

        for (int i = VisualBands - 1; i >= 0; i--)
        {
            float x = i * stepX;
            float y = midY + _displayBands[i] * amp;
            path.AddLine(x, y);
        }

        path.EndFigure(CanvasFigureLoop.Closed);
        using var geo = CanvasGeometry.CreatePath(path);

        Color fill = accent;
        fill.A = 165;
        ds.FillGeometry(geo, fill);

        Color stroke = secondary;
        stroke.A = 215;
        ds.DrawGeometry(geo, stroke, 2.2f);
    }

    private void DrawRingWave(
        CanvasDrawingSession ds,
        float width,
        float height,
        Color accent,
        Color secondary
    )
    {
        Vector2 center = new(width * 0.5f, height * 0.5f);
        float baseR = MathF.Min(width, height) * 0.34f;
        float maxExpand = baseR * 1.15f;

        float energySum = 0f;
        for (int i = 0; i < VisualBands; i++)
        {
            energySum += _displayBands[i];
        }
        float avgEnergy = energySum / VisualBands;
        float cosPhase = MathF.Cos(_phase);
        float sinPhase = MathF.Sin(_phase);

        using var path = new CanvasPathBuilder(ds);
        for (int i = 0; i < VisualBands; i++)
        {
            Vector2 u = _unitCircle[i];
            Vector2 rot = new(u.X * cosPhase - u.Y * sinPhase, u.X * sinPhase + u.Y * cosPhase);
            float r = baseR * (1f + avgEnergy * 0.14f) + _displayBands[i] * maxExpand;
            Vector2 pt = center + rot * r;

            if (i == 0)
            {
                path.BeginFigure(pt);
            }
            else
            {
                path.AddLine(pt);
            }
        }

        path.EndFigure(CanvasFigureLoop.Closed);
        using var geo = CanvasGeometry.CreatePath(path);

        Color fill = accent;
        fill.A = 145;
        ds.FillGeometry(geo, fill);

        Color stroke = secondary;
        stroke.A = 225;
        ds.DrawGeometry(geo, stroke, 2.5f);

        Color inner = accent;
        inner.A = (byte)(120 + avgEnergy * 110);
        ds.DrawCircle(center, baseR * (0.85f + avgEnergy * 0.18f), inner, 2f);
    }

    private float GetHalfResBlurAmount() =>
        (float)Math.Clamp(BlurAmount * 0.5, 2.0, 18.0);

    private static Color LerpColor(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            255,
            (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t),
            (byte)(a.B + (b.B - a.B) * t)
        );
    }

    private static Color CreateShiftedColor(Color source, float hueDelta)
    {
        float r = source.R / 255f;
        float g = source.G / 255f;
        float b = source.B / 255f;
        float max = MathF.Max(r, MathF.Max(g, b));
        float min = MathF.Min(r, MathF.Min(g, b));
        float delta = max - min;

        float h = 0f;
        if (delta > 1e-4f)
        {
            if (max == r) h = ((g - b) / delta) % 6f;
            else if (max == g) h = (b - r) / delta + 2f;
            else h = (r - g) / delta + 4f;
            h *= 60f;
            if (h < 0f) h += 360f;
        }

        float s = max <= 1e-4f ? 0f : delta / max;
        float v = max;
        h = (h + hueDelta) % 360f;
        if (h < 0f) h += 360f;

        float c = v * s;
        float x = c * (1f - MathF.Abs(h / 60f % 2f - 1f));
        float m = v - c;
        float nr, ng, nb;
        switch ((int)(h / 60f))
        {
            case 0: nr = c; ng = x; nb = 0; break;
            case 1: nr = x; ng = c; nb = 0; break;
            case 2: nr = 0; ng = c; nb = x; break;
            case 3: nr = 0; ng = x; nb = c; break;
            case 4: nr = x; ng = 0; nb = c; break;
            default: nr = c; ng = 0; nb = x; break;
        }

        return Color.FromArgb(
            255,
            (byte)Math.Clamp((nr + m) * 255f, 0f, 255f),
            (byte)Math.Clamp((ng + m) * 255f, 0f, 255f),
            (byte)Math.Clamp((nb + m) * 255f, 0f, 255f)
        );
    }

    private void DisposeGpuResources()
    {
        if (_blurEffect is not null)
        {
            _blurEffect.Source = null;
            _blurEffect.Dispose();
            _blurEffect = null;
        }

        _offscreenTarget?.Dispose();
        _offscreenTarget = null;
        _offscreenWidth = 0;
        _offscreenHeight = 0;
    }

    private void DetachCanvas(bool removeFromVisualTree = false)
    {
        if (_canvas is null)
        {
            return;
        }

        _canvas.CreateResources -= OnCanvasCreateResources;
        _canvas.Draw -= OnCanvasDraw;
        if (removeFromVisualTree)
        {
            _canvas.RemoveFromVisualTree();
        }
        _canvas = null;
    }
}
