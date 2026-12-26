using Microsoft.Graphics.Canvas.Effects;
using WComposition = Windows.UI.Composition;

namespace Haiyu.Controls;

/// <summary>
/// 按 UI 线程共享并引用计数管理 <see cref="WComposition.Compositor"/> 与亚克力
/// <see cref="WComposition.CompositionEffectFactory"/>，避免每个
/// <see cref="InAppAcrylicVisual"/> 重复创建独立系统合成器与三段式着色器管线。
/// </summary>
internal sealed class SharedAcrylicCompositor
{
    [ThreadStatic]
    private static SharedAcrylicCompositor? _current;

    private int _refCount;
    private bool _disposed;

    private SharedAcrylicCompositor(
        WComposition.Compositor compositor,
        WComposition.CompositionEffectFactory effectFactory,
        WComposition.ColorKeyFrameAnimation colorAnimation,
        WComposition.ImplicitAnimationCollection colorAnimations
    )
    {
        Compositor = compositor;
        EffectFactory = effectFactory;
        ColorAnimation = colorAnimation;
        ColorAnimations = colorAnimations;
    }

    internal WComposition.Compositor Compositor { get; }

    internal WComposition.CompositionEffectFactory EffectFactory { get; }

    internal WComposition.ColorKeyFrameAnimation ColorAnimation { get; }

    internal WComposition.ImplicitAnimationCollection ColorAnimations { get; }

    internal static SharedAcrylicCompositor Acquire()
    {
        if (_current is { _disposed: false } existing)
        {
            existing._refCount++;
            return existing;
        }

        WComposition.Compositor? compositor = null;
        WComposition.CompositionEffectFactory? effectFactory = null;
        WComposition.ColorKeyFrameAnimation? colorAnimation = null;
        WComposition.ImplicitAnimationCollection? colorAnimations = null;

        try
        {
            compositor = new WComposition.Compositor();

            colorAnimation = compositor.CreateColorKeyFrameAnimation();
            colorAnimation.Target = "Color";
            colorAnimation.InsertExpressionKeyFrame(1, "this.FinalValue");
            colorAnimation.Duration = TimeSpan.FromMilliseconds(250);

            colorAnimations = compositor.CreateImplicitAnimationCollection();
            colorAnimations["Color"] = colorAnimation;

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

            effectFactory = compositor.CreateEffectFactory(tintEffect);

            var instance = new SharedAcrylicCompositor(
                compositor,
                effectFactory,
                colorAnimation,
                colorAnimations
            )
            {
                _refCount = 1,
            };
            _current = instance;
            return instance;
        }
        catch
        {
            colorAnimations?.Dispose();
            colorAnimation?.Dispose();
            effectFactory?.Dispose();
            compositor?.Dispose();
            throw;
        }
    }

    internal void Release()
    {
        if (_disposed)
        {
            return;
        }

        _refCount--;
        if (_refCount > 0)
        {
            return;
        }

        _disposed = true;
        if (ReferenceEquals(_current, this))
        {
            _current = null;
        }

        ColorAnimations.Dispose();
        ColorAnimation.Dispose();
        EffectFactory.Dispose();
        Compositor.Dispose();
    }
}
