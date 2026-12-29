using Haiyu.Guide.Contracts;
using Haiyu.Guide.Models;

namespace Haiyu.Guide.Services;

/// <summary>
/// 全局弱引用锚点注册中心。仅存储 <see cref="WeakReference{T}"/>，
/// 每次操作自动淘汰失效引用，确保页面导航卸载后零内存滞留。
/// </summary>
public sealed class GuideAnchorRegistry : IGuideAnchorRegistry
{
    /// <summary>
    /// 进程内共享实例，供附加属性 <c>GuideAnchor</c> 与 DI 容器共同复用。
    /// </summary>
    public static GuideAnchorRegistry Shared { get; } = new();

    private readonly object _gate = new();
    private readonly Dictionary<string, List<GuideAnchorRegistration>> _entries = new(
        StringComparer.Ordinal
    );

    public event EventHandler? AnchorsChanged;

    private GuideAnchorRegistry() { }

    public void Register(
        string anchorId,
        FrameworkElement element,
        double? paddingOverride = null,
        double? cornerRadiusOverride = null,
        GuideHighlightShape? shapeOverride = null
    )
    {
        if (string.IsNullOrWhiteSpace(anchorId) || element is null)
        {
            return;
        }

        lock (_gate)
        {
            if (!_entries.TryGetValue(anchorId, out var list))
            {
                list = new List<GuideAnchorRegistration>(2);
                _entries[anchorId] = list;
            }

            PruneDead(list);

            var existing = list.FirstOrDefault(r =>
                r.ElementRef.TryGetTarget(out var target) && ReferenceEquals(target, element)
            );
            if (existing is not null)
            {
                existing.PaddingOverride = paddingOverride;
                existing.CornerRadiusOverride = cornerRadiusOverride;
                existing.ShapeOverride = shapeOverride;
            }
            else
            {
                list.Add(
                    new GuideAnchorRegistration(
                        anchorId,
                        element,
                        paddingOverride,
                        cornerRadiusOverride,
                        shapeOverride
                    )
                );
            }
        }

        AnchorsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Unregister(string anchorId, FrameworkElement element)
    {
        if (string.IsNullOrWhiteSpace(anchorId) || element is null)
        {
            return;
        }

        bool changed = false;
        lock (_gate)
        {
            if (!_entries.TryGetValue(anchorId, out var list))
            {
                return;
            }

            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (
                    !list[i].ElementRef.TryGetTarget(out var target)
                    || ReferenceEquals(target, element)
                )
                {
                    list.RemoveAt(i);
                    changed = true;
                }
            }

            if (list.Count == 0)
            {
                _entries.Remove(anchorId);
            }
        }

        if (changed)
        {
            AnchorsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool TryResolve(
        string anchorId,
        UIElement coordinateSpace,
        double defaultPadding,
        double defaultCornerRadius,
        GuideHighlightShape defaultShape,
        out GuideAnchorSnapshot snapshot
    )
    {
        snapshot = default;
        if (string.IsNullOrWhiteSpace(anchorId) || coordinateSpace is null)
        {
            return false;
        }

        GuideAnchorRegistration? chosen = null;
        FrameworkElement? chosenElement = null;

        lock (_gate)
        {
            if (!_entries.TryGetValue(anchorId, out var list))
            {
                return false;
            }

            // 逆序查找最新注册且当前可见、处于同一 XamlRoot 下的有效元素。
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var entry = list[i];
                if (!entry.ElementRef.TryGetTarget(out var candidate))
                {
                    list.RemoveAt(i);
                    continue;
                }

                if (
                    candidate.IsLoaded
                    && candidate.XamlRoot == coordinateSpace.XamlRoot
                    && candidate.Visibility == Visibility.Visible
                    && candidate.ActualWidth > 0.5
                    && candidate.ActualHeight > 0.5
                    && IsEffectivelyVisible(candidate, coordinateSpace)
                )
                {
                    chosen = entry;
                    chosenElement = candidate;
                    break;
                }
            }

            if (list.Count == 0)
            {
                _entries.Remove(anchorId);
            }
        }

        if (chosen is null || chosenElement is null)
        {
            return false;
        }

        try
        {
            var transform = chosenElement.TransformToVisual(coordinateSpace);
            var rawBounds = transform.TransformBounds(
                new Rect(0, 0, chosenElement.ActualWidth, chosenElement.ActualHeight)
            );
            if (rawBounds.Width <= 0.5 || rawBounds.Height <= 0.5)
            {
                return false;
            }

            double padding = Math.Max(0.0, chosen.PaddingOverride ?? defaultPadding);
            var padded = new Rect(
                rawBounds.X - padding,
                rawBounds.Y - padding,
                rawBounds.Width + padding * 2.0,
                rawBounds.Height + padding * 2.0
            );

            var shape = chosen.ShapeOverride ?? defaultShape;
            double cornerRadius = Math.Max(0.0, chosen.CornerRadiusOverride ?? defaultCornerRadius);

            if (shape == GuideHighlightShape.Circle)
            {
                double side = Math.Max(padded.Width, padded.Height);
                double cx = padded.X + padded.Width * 0.5;
                double cy = padded.Y + padded.Height * 0.5;
                padded = new Rect(cx - side * 0.5, cy - side * 0.5, side, side);
                cornerRadius = side * 0.5;
            }
            else if (shape == GuideHighlightShape.Pill)
            {
                cornerRadius = Math.Min(padded.Width, padded.Height) * 0.5;
            }
            else
            {
                cornerRadius = Math.Min(cornerRadius, Math.Min(padded.Width, padded.Height) * 0.5);
            }

            snapshot = new GuideAnchorSnapshot(
                IsAvailable: true,
                Bounds: padded,
                CornerRadius: cornerRadius,
                Shape: shape,
                Element: chosenElement
            );
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public bool HasLiveAnchor(string anchorId, UIElement coordinateSpace)
    {
        return TryResolve(
            anchorId,
            coordinateSpace,
            defaultPadding: 0,
            defaultCornerRadius: 0,
            defaultShape: GuideHighlightShape.RoundedRectangle,
            out _
        );
    }

    private static void PruneDead(List<GuideAnchorRegistration> list)
    {
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (!list[i].ElementRef.TryGetTarget(out _))
            {
                list.RemoveAt(i);
            }
        }
    }

    private static bool IsEffectivelyVisible(DependencyObject element, UIElement boundary)
    {
        DependencyObject? current = element;
        while (current is not null)
        {
            if (current is UIElement uiElement && uiElement.Visibility != Visibility.Visible)
            {
                return false;
            }

            if (ReferenceEquals(current, boundary))
            {
                break;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return true;
    }
}
