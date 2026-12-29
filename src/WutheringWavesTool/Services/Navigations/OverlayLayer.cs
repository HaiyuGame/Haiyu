using Haiyu.Models.Enums;
using Microsoft.UI.Xaml.Input;

namespace Haiyu.Services.Navigations;

public sealed partial class OverlayLayer : IOverlayLayer
{
    private Grid? owner;
    private Grid? content;
    private OverlayDirection direction;
    private CancellationTokenSource? animation;
    private bool closing;
    private IDisposable? lifetime;
    private bool disposed;

    public Grid? OwnerControl
    {
        get => owner;
        set
        {
            if (ReferenceEquals(owner, value))
                return;
            ObjectDisposedException.ThrowIf(disposed, this);
            ReleaseContent();
            owner = value;
        }
    }

    public event EventHandler? Changed;

    public bool IsShow() => content != null;

    public UIElement? CurrentContent => content?.Children.FirstOrDefault();

    public void Show(UIElement ui, OverlayDirection direction = OverlayDirection.Right) =>
        TryShow(ui, null, direction);

    public bool TryShow(
        UIElement ui,
        IDisposable? lifetime,
        OverlayDirection direction = OverlayDirection.Right
    )
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(ui);
        if (IsShow())
            return false;
        var host = owner ?? throw new InvalidOperationException("请先设置叠加层宿主。");
        // 对临时容器做位移，保留业务控件自身的变换和交互设置。
        var surface = new Grid { Children = { ui } };
        host.Children.Add(surface);
        content = surface;
        this.direction = direction;
        animation = new CancellationTokenSource();
        this.lifetime = lifetime;
        host.KeyDown += OnKeyDown;
        try
        {
            PlayEntrance(host, surface, animation.Token);
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch
        {
            this.lifetime = null;
            ReleaseContent();
            throw;
        }
    }

    private partial void PlayEntrance(Grid host, Grid surface, CancellationToken token);

    private partial Task PlayExitAsync(Grid host, Grid surface, CancellationToken token);

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (
            e.Handled
            || e.Key != Windows.System.VirtualKey.Escape
            || owner?.XamlRoot is not { } root
            || VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Count != 0
        )
            return;
        e.Handled = true;
        Back();
    }

    public void Back()
    {
        if (closing || content == null || owner == null || animation == null)
            return;

        closing = true;
        content.IsHitTestVisible = false;
        _ = CloseAsync(owner, content, animation.Token);
    }

    private async Task CloseAsync(Grid host, Grid surface, CancellationToken token)
    {
        try
        {
            await PlayExitAsync(host, surface, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Debug.WriteLine($"叠加层退出动画失败：{ex}");
        }
        finally
        {
            // 宿主解绑时可能已同步清理，旧动画不能关闭后续页面。
            if (ReferenceEquals(content, surface))
                ReleaseContent();
        }
    }

    private void ReleaseContent()
    {
        if (content == null || owner == null)
            return;
        var view = content;
        var scope = lifetime;
        using var pending = animation;
        animation = null;
        closing = false;
        content = null;
        lifetime = null;
        owner.KeyDown -= OnKeyDown;
        try
        {
            pending?.Cancel();
            owner.Children.Remove(view);
            view.Children.Clear();
            Changed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            scope?.Dispose();
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        try
        {
            ReleaseContent();
        }
        finally
        {
            owner = null;
            Changed = null;
        }
    }
}
