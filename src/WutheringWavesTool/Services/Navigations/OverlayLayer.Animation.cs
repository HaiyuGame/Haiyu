using System.Numerics;
using CommunityToolkit.WinUI.Animations;
using Haiyu.Models.Enums;
using Windows.UI.ViewManagement;

namespace Haiyu.Services.Navigations;

public sealed partial class OverlayLayer
{
    private Vector3 GetOffset(Grid host)
    {
        // 宿主首次布局前还没有尺寸，使用短距离滑入。
        float width = host.ActualWidth > 0 ? (float)host.ActualWidth : 64f;
        float height = host.ActualHeight > 0 ? (float)host.ActualHeight : 64f;
        return direction switch
        {
            OverlayDirection.Top => -Vector3.UnitY * height,
            OverlayDirection.Bottom => Vector3.UnitY * height,
            OverlayDirection.Left => -Vector3.UnitX * width,
            OverlayDirection.Right => Vector3.UnitX * width,
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };
    }

    private partial void PlayEntrance(Grid host, Grid surface, CancellationToken token)
    {
        if (!new UISettings().AnimationsEnabled) return;

        AnimationBuilder.Create()
            .Translation(
                from: GetOffset(host),
                to: Vector3.Zero,
                duration: TimeSpan.FromMilliseconds(300),
                easingType: EasingType.Cubic
            )
            .Start(surface, token);
    }

    private partial Task PlayExitAsync(Grid host, Grid surface, CancellationToken token)
    {
        if (!host.IsLoaded || !new UISettings().AnimationsEnabled)
            return Task.CompletedTask;

        // 从当前位移接续，支持在入场过程中直接返回。
        return AnimationBuilder.Create()
            .Translation(
                to: GetOffset(host),
                duration: TimeSpan.FromMilliseconds(300),
                easingType: EasingType.Cubic
            )
            .StartAsync(surface, token);
    }
}
