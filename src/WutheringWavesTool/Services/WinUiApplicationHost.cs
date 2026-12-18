using Microsoft.Extensions.Hosting;
using Microsoft.UI.Dispatching;

namespace Haiyu.Services;

/// <summary>
/// Root lifetime owner. WinUI runs on the entry STA, below the Generic Host.
/// WindowManager remains the owner of window contexts and their scopes.
/// </summary>
public sealed class WinUiApplicationHost(IHostApplicationLifetime lifetime)
{
    private IHost? _host;
    private App? _app;
    private DispatcherQueue? _dispatcher;
    private Task _initialization = Task.CompletedTask;
    private Task? _shutdown;
    private bool _hostDisposed;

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
            // Also cover failure before XAML launch, or an unexpected loop exit.
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                if (!_hostDisposed)
                    host.StopAsync().GetAwaiter().GetResult();
            }
            finally
            {
                if (!_hostDisposed)
                    host.Dispose();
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
            // Redirect secondary activations before starting background services.
            if (await _app!.RedirectToMainInstanceAsync())
            {
                RequestShutdown();
                return;
            }
            // Await startup; do not leave hosted services running fire-and-forget.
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

    public void RequestShutdown() => lifetime.StopApplication();

    private void QueueShutdown()
    {
        // Never block inside a cancellation callback or stop XAML off-thread.
        _dispatcher?.TryEnqueue(() => _shutdown ??= ShutdownAsync());
    }

    private async Task ShutdownAsync()
    {
        await _initialization;
        try
        {
            // Keep the dispatcher and window scopes alive while services stop.
            await _host!.StopAsync();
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
                    // Dispose UI-affine singleton services before the loop ends.
                    _hostDisposed = true;
                    _host!.Dispose();
                }
                finally
                {
                    _app!.Exit();
                }
            }
        }
    }
}
