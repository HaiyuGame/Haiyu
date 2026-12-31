using Microsoft.Extensions.Hosting;
using Microsoft.UI.Dispatching;

namespace Haiyu.Services;

/// <summary>
/// 应用生命周期根协调器。WinUI 运行在入口 STA 线程上，受 Generic Host 管理。
/// WindowManager 负责管理窗口上下文及其作用域。
/// </summary>
public sealed class WinUiApplicationHost(IHostApplicationLifetime lifetime)
{
    private IHost? _host;
    private App? _app;
    private DispatcherQueue? _dispatcher;
    private Task _initialization = Task.CompletedTask;
    private Task? _shutdown;
    private bool _hostDisposed;
    private int _shuttingDown;

    public void Run(IHost host)
    {
        if (_host is not null)
            throw new InvalidOperationException("The application host has already run.");

        _host = host;
        using var stopping = lifetime.ApplicationStopping.Register(QueueShutdown);
        try
        {
            Application.Start(_ =>
            {
                _dispatcher = DispatcherQueue.GetForCurrentThread();
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherQueueSynchronizationContext(_dispatcher));
                _app = host.Services.GetRequiredService<App>();
                if (lifetime.ApplicationStopping.IsCancellationRequested)
                    QueueShutdown();
            });
        }
        finally
        {
            // 兜底处理 XAML 启动前失败或消息循环意外退出。
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                if (!_hostDisposed)
                    host.StopAsync().GetAwaiter().GetResult();
            }
            finally
            {
                if (!_hostDisposed)
                {
                    try
                    {
                        if (host is IAsyncDisposable asyncHost)
                            asyncHost.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
                        else
                            host.Dispose();
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[ApplicationHost] Host fallback dispose failed: {ex}");
                    }
                }
                _app = null;
                _dispatcher = null;
            }
        }
    }

    public void Initialize(Func<Task> launch)
    {
        _initialization = InitializeCoreAsync(launch);
    }

    private async Task InitializeCoreAsync(Func<Task> launch)
    {
        try
        {
            // 在启动后台托管服务前将二次启动重定向到主实例。
            if (await _app!.RedirectToMainInstanceAsync())
            {
                RequestShutdown();
                return;
            }
            // 等待宿主启动完成，避免后台服务以 fire-and-forget 方式脱离生命周期。
            await _host!.StartAsync(lifetime.ApplicationStopping);
            if (!lifetime.ApplicationStopping.IsCancellationRequested)
                await launch();
        }
        catch (OperationCanceledException) when (lifetime.ApplicationStopping.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ApplicationHost] Startup failed: {ex}");
            Environment.ExitCode = 1;
            RequestShutdown();
        }
    }

    public void RequestShutdown()
    {
        if (Interlocked.Exchange(ref _shuttingDown, 1) != 0)
            return;
        lifetime.StopApplication();
        _ = Task.Run(async () =>
        {
            try
            {
                if (_app is { IsLaunchStarted: true })
                    await DesktopPages.CloudCommandAsync(null).WaitAsync(TimeSpan.FromSeconds(1));
            }
            catch { }
            finally
            {
                Process.GetCurrentProcess().Kill();
            }
        });
    }

    private void QueueShutdown()
    {
        if (Volatile.Read(ref _shuttingDown) != 0)
            return;
        _dispatcher?.TryEnqueue(() => _shutdown ??= ShutdownAsync());
    }

    private async Task ShutdownAsync()
    {
        await _initialization;
        try
        {
            // 停止托管服务期间保持调度器和窗口作用域有效。
            using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await _host!.StopAsync(stopCts.Token);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ApplicationHost] Host stop failed: {ex}");
            Environment.ExitCode = 1;
        }
        finally
        {
            try
            {
                await _app!.ShutdownAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ApplicationHost] UI cleanup failed: {ex}");
                Environment.ExitCode = 1;
            }
            finally
            {
                try
                {
                    // 在消息循环结束前释放依赖 UI 线程的单例服务。
                    _hostDisposed = true;
                    if (_host is IAsyncDisposable asyncHost)
                        await asyncHost.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
                    else
                        _host!.Dispose();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ApplicationHost] Host dispose failed: {ex}");
                }
                finally
                {
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(1500);
                        Environment.Exit(Environment.ExitCode);
                    });
                    _app!.Exit();
                }
            }
        }
    }
}
