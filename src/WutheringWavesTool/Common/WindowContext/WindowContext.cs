using CommunityToolkit.WinUI;
using Haiyu.Models.Options;
using Microsoft.UI.Dispatching;
using Waves.Core.Services;

namespace Haiyu.Common.WindowContext;

/// <summary>
/// WindowContext
/// </summary>
public class WindowContext : IDisposable
{
    private int _disposed;
    private readonly Lazy<IOverlayLayer> _overlayLayer;

    /// <summary>
    /// Key
    /// </summary>
    public string Key { get; }

    private Window _window;

    public Window GetWindow() => _window;

    public void SetWindow(Window window)
    {
        this._window = window;
        this.PickersService.InitWindow(window.GetWindowHandle());
    }

    public WindowContext(IServiceScope service, string key)
    {
        Service = service;
        this.TipShow = service.ServiceProvider.GetRequiredService<ITipShow>();
        this.DialogManager = service.ServiceProvider.GetRequiredService<IDialogManager>();
        this.SystemPublisher = service.ServiceProvider.GetRequiredService<SystemEventPublisher>();
        this.PickersService = service.ServiceProvider.GetRequiredService<IPickersService>();
        this.NavigationService = service.ServiceProvider.GetRequiredService<INavigationService>();
        this.NavigationViewService = service.ServiceProvider.GetRequiredService<INavigationViewService>();
        _overlayLayer = new Lazy<IOverlayLayer>(() => service.ServiceProvider.GetRequiredService<IOverlayLayer>());
        Key = key;
    }

    public object Parameter
    {
        get => this.Option.Parameter;
    }

    /// <summary>
    /// 消息弹出框
    /// </summary>
    public ITipShow TipShow { get; }

    /// <summary>
    /// 对话框管理器
    /// </summary>
    public IDialogManager DialogManager { get; }

    public IPickersService PickersService { get; }
    public INavigationService NavigationService { get; }
    public INavigationViewService NavigationViewService { get; }

    // 首次访问时解析，由窗口作用域统一释放。
    public IOverlayLayer OverlayLayer => _overlayLayer.Value;

    /// <summary>
    /// 系统事件
    /// </summary>
    public SystemEventPublisher SystemPublisher { get; }

    /// <summary>
    /// 作用域Service
    /// </summary>
    public IServiceScope Service { get; }

    /// <summary>
    /// 当前窗口上下文选项
    /// </summary>
    public WindowManagerOption Option { get; init; }

    /// <summary>
    /// 最小化
    /// </summary>
    public void Minimize()
    {
        ArgumentNullException.ThrowIfNull(this._window);
        this._window.Minimize();
    }

    /// <summary>
    /// 关闭
    /// </summary>
    public void Close()
    {
        ArgumentNullException.ThrowIfNull(this._window);
        this._window.Close();
    }

    public void Show()
    {
        ArgumentNullException.ThrowIfNull(this._window);
        _window.Show();
    }

    /// <summary>
    /// 关闭
    /// </summary>
    public void Hide()
    {
        ArgumentNullException.ThrowIfNull(this._window);
        this._window.Hide();
    }

    public async Task TryInvokeAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(this._window);
        await SafeInvokeAsync(
                this._window.DispatcherQueue,
                action,
                priority: Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal
            )
            .ConfigureAwait(false);
    }

    public void TryInvoke(Action action)
    {
        this._window.DispatcherQueue.TryEnqueue(() => action.Invoke());
    }

    async Task SafeInvokeAsync(
        DispatcherQueue dispatcher,
        Func<Task> action,
        DispatcherQueuePriority priority = DispatcherQueuePriority.Normal
    )
    {
        try
        {
            if (dispatcher.HasThreadAccess)
            {
                await action().ConfigureAwait(false);
            }
            else
            {
                await dispatcher.EnqueueAsync(action, priority).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"UI操作失败: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        this.Service.Dispose();
    }
}
