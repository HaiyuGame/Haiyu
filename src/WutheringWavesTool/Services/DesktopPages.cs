using System.Collections.Concurrent;
using System.Text.Json;
using Haiyu.IPC.Clients;
using Haiyu.IPC.Models;
using Waves.Core.GameContext;

namespace Haiyu.Services;

internal static class DesktopPages
{
    internal static readonly PageClient Client = new();
    private static readonly object ObserverLock = new();
    private static readonly Dictionary<string, SharedGameObserver> GameObservers = new(StringComparer.Ordinal);
    private static SharedGameObserver? CloudObserver;

    private sealed class SharedGameObserver
    {
        public int RefCount;
        public CancellationTokenSource Cts = new();
        public Task? Loop;
    }

    public static async Task ShutdownAllAsync()
    {
        try
        {
            await Client.CallAsync(new(FrameKind.Command, "ui", "shutdown"))
                .WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch { }
        Instance.Host.Services.GetRequiredService<WinUiApplicationHost>().RequestShutdown();
    }

    public static async Task<DesktopHealthSnapshot?> GetHealthAsync(CancellationToken token = default)
    {
        var reply = await Client.CallAsync(new(FrameKind.Query, "health", "status"), token);
        return reply.Data is null
            ? null
            : JsonSerializer.Deserialize(reply.Data, DesktopJson.Default.DesktopHealthSnapshot);
    }

    public static async Task<DesktopHealthSnapshot?> CollectDesktopGcAsync(CancellationToken token = default)
    {
        var reply = await Client.CallAsync(new(FrameKind.Command, "health", "gc"), token);
        return reply.Data is null
            ? null
            : JsonSerializer.Deserialize(reply.Data, DesktopJson.Default.DesktopHealthSnapshot);
    }

    public static async Task StartAsync()
    {
        var ping = new LifeFrame(FrameKind.Query, "ping", "");
        using var quick = new CancellationTokenSource(250);
        try { await Client.CallAsync(ping, quick.Token); return; }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException or IOException) { }
        var folder = Path.Combine(System.AppContext.BaseDirectory, "DesktopLife");
        var exe = Path.Combine(folder, "Haiyu.DesktopLifeProgram.exe");
        using var host = Process.Start(new ProcessStartInfo(exe)
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (true)
        {
            try { await Client.CallAsync(ping, timeout.Token); return; }
            catch (Exception e) when (e is IOException or TimeoutException)
            {
                await Task.Delay(200, timeout.Token);
            }
        }
    }

    public static void Attach(KuroGameContextBaseV2 context, string key)
    {
        context.DesktopStatus = async token =>
        {
            var reply = await Client.CallAsync(new(FrameKind.Query, "status", key), token);
            return JsonSerializer.Deserialize(reply.Data!, DesktopJson.Default.GameContextStatus)!;
        };
        context.DesktopCommand = async operation =>
        {
            var payload = JsonSerializer.SerializeToUtf8Bytes(operation, DesktopJson.Default.DesktopOperation);
            var reply = await Client.CallAsync(new(FrameKind.Command, "game", key, payload));
            return reply.Data is [1];
        };
    }

    public static async Task ObserveGameAsync(KuroGameContextBaseV2 context, string key,
        Microsoft.UI.Xaml.Window window, CancellationToken lifetime)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        bool holding = false;
        void SetHolding(bool shouldHold)
        {
            if (shouldHold && !holding)
            {
                holding = true;
                AcquireSharedGameObserver(context, key);
            }
            else if (!shouldHold && holding)
            {
                holding = false;
                ReleaseSharedGameObserver(key);
            }
        }

        void Changed(object sender, Microsoft.UI.Xaml.WindowVisibilityChangedEventArgs args) =>
            SetHolding(args.Visible && !ended.IsCancellationRequested);

        window.VisibilityChanged += Changed;
        try
        {
            SetHolding(window.AppWindow.IsVisible && !ended.IsCancellationRequested);
            await Task.Delay(Timeout.Infinite, ended.Token);
        }
        catch (OperationCanceledException) when (ended.IsCancellationRequested) { }
        finally
        {
            window.VisibilityChanged -= Changed;
            SetHolding(false);
        }
    }

    private static void AcquireSharedGameObserver(KuroGameContextBaseV2 context, string key)
    {
        lock (ObserverLock)
        {
            if (GameObservers.TryGetValue(key, out var existing))
            {
                existing.RefCount++;
                return;
            }

            var observer = new SharedGameObserver { RefCount = 1 };
            GameObservers[key] = observer;
            observer.Loop = RunSharedGameObserverAsync(context, key, observer.Cts.Token);
        }
    }

    private static void ReleaseSharedGameObserver(string key)
    {
        CancellationTokenSource? toCancel = null;
        lock (ObserverLock)
        {
            if (!GameObservers.TryGetValue(key, out var existing))
                return;
            existing.RefCount--;
            if (existing.RefCount <= 0)
            {
                GameObservers.Remove(key);
                toCancel = existing.Cts;
            }
        }
        if (toCancel is not null)
        {
            toCancel.Cancel();
            toCancel.Dispose();
        }
    }

    private static async Task RunSharedGameObserverAsync(
        KuroGameContextBaseV2 context,
        string key,
        CancellationToken token
    )
    {
        try
        {
            await Client.ObserveAsync(
                "game",
                key,
                frame =>
                {
                    token.ThrowIfCancellationRequested();
                    return context.ApplyDesktopStateAsync(
                        JsonSerializer.Deserialize(frame.Data!, DesktopJson.Default.DesktopState)!,
                        frame.HostId,
                        frame.Kind == FrameKind.State
                    );
                },
                token
            );
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            lock (ObserverLock)
            {
                if (GameObservers.TryGetValue(key, out var current) && current.RefCount > 0)
                {
                    current.Cts.Dispose();
                    current.Cts = new CancellationTokenSource();
                    var retryToken = current.Cts.Token;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(1000, retryToken);
                            await RunSharedGameObserverAsync(context, key, retryToken);
                        }
                        catch (OperationCanceledException) when (retryToken.IsCancellationRequested) { }
                    });
                }
            }
        }
    }

    public static Task CloudCommandAsync(CloudStart? start) => Client.CallAsync(
        new(FrameKind.Command, "cloud", start == null ? "cancel" : "start",
            start == null ? null : JsonSerializer.SerializeToUtf8Bytes(start, DesktopJson.Default.CloudStart)));

    public static async Task CloudAckAsync()
    {
        try
        {
            await Client.CallAsync(new(FrameKind.Command, "cloud", "ack"));
        }
        catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException)
        {
        }
    }

    public static async Task ObserveCloudAsync(global::Waves.Core.Contracts.CloudGame.IKuroCloudGameContext context,
        Microsoft.UI.Xaml.Window window, CancellationToken lifetime)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        bool holding = false;
        void SetHolding(bool shouldHold)
        {
            if (shouldHold && !holding)
            {
                holding = true;
                AcquireSharedCloudObserver(context);
            }
            else if (!shouldHold && holding)
            {
                holding = false;
                ReleaseSharedCloudObserver();
            }
        }

        void Changed(object sender, Microsoft.UI.Xaml.WindowVisibilityChangedEventArgs args) =>
            SetHolding(args.Visible && !ended.IsCancellationRequested);

        window.VisibilityChanged += Changed;
        try
        {
            SetHolding(window.AppWindow.IsVisible && !ended.IsCancellationRequested);
            await Task.Delay(Timeout.Infinite, ended.Token);
        }
        catch (OperationCanceledException) when (ended.IsCancellationRequested) { }
        finally
        {
            window.VisibilityChanged -= Changed;
            SetHolding(false);
        }
    }

    private static void AcquireSharedCloudObserver(
        global::Waves.Core.Contracts.CloudGame.IKuroCloudGameContext context
    )
    {
        lock (ObserverLock)
        {
            if (CloudObserver is not null)
            {
                CloudObserver.RefCount++;
                return;
            }

            var observer = new SharedGameObserver { RefCount = 1 };
            CloudObserver = observer;
            observer.Loop = RunSharedCloudObserverAsync(context, observer.Cts.Token);
        }
    }

    private static void ReleaseSharedCloudObserver()
    {
        CancellationTokenSource? toCancel = null;
        lock (ObserverLock)
        {
            if (CloudObserver is null)
                return;
            CloudObserver.RefCount--;
            if (CloudObserver.RefCount <= 0)
            {
                toCancel = CloudObserver.Cts;
                CloudObserver = null;
            }
        }
        if (toCancel is not null)
        {
            toCancel.Cancel();
            toCancel.Dispose();
        }
    }

    private static async Task RunSharedCloudObserverAsync(
        global::Waves.Core.Contracts.CloudGame.IKuroCloudGameContext context,
        CancellationToken token
    )
    {
        try
        {
            await Client.ObserveAsync(
                "cloud",
                "queue",
                frame =>
                {
                    token.ThrowIfCancellationRequested();
                    var tracker = context.CloudGameProcessTracker;
                    if (tracker is null)
                    {
                        return ValueTask.CompletedTask;
                    }
                    return tracker.HandleEventAsync(
                        JsonSerializer.Deserialize(frame.Data!, DesktopJson.Default.CloudMessageArgs)!
                    );
                },
                token
            );
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            lock (ObserverLock)
            {
                if (CloudObserver is { RefCount: > 0 } current)
                {
                    current.Cts.Dispose();
                    current.Cts = new CancellationTokenSource();
                    var retryToken = current.Cts.Token;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(1000, retryToken);
                            await RunSharedCloudObserverAsync(context, retryToken);
                        }
                        catch (OperationCanceledException) when (retryToken.IsCancellationRequested) { }
                    });
                }
            }
        }
    }

    private static async Task ObserveAsync(string topic, string key, Func<LifeFrame, ValueTask> apply,
        Microsoft.UI.Xaml.Window window, CancellationToken lifetime)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        CancellationTokenSource? active = null;
        void Refresh(bool visible)
        {
            active?.Cancel();
            active?.Dispose();
            active = null;
            if (!visible || ended.IsCancellationRequested) return;
            active = CancellationTokenSource.CreateLinkedTokenSource(ended.Token);
            _ = Watch(active.Token);
        }
        async Task Watch(CancellationToken token)
        {
            try
            {
                await Client.ObserveAsync(topic, key, frame =>
                {
                    token.ThrowIfCancellationRequested();
                    return apply(frame);
                }, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { Debug.WriteLine(error); }
        }
        void Changed(object sender, Microsoft.UI.Xaml.WindowVisibilityChangedEventArgs args) => Refresh(args.Visible);
        window.VisibilityChanged += Changed;
        try
        {
            Refresh(window.AppWindow.IsVisible);
            await Task.Delay(Timeout.Infinite, ended.Token);
        }
        catch (OperationCanceledException) when (ended.IsCancellationRequested) { }
        finally
        {
            window.VisibilityChanged -= Changed;
            active?.Cancel();
            active?.Dispose();
        }
    }
}
