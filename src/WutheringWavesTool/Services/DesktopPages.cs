using System.Text.Json;
using Haiyu.IPC.Clients;
using Haiyu.IPC.Models;
using Waves.Core.GameContext;

namespace Haiyu.Services;

internal static class DesktopPages
{
    internal static readonly PageClient Client = new();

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

    public static Task ObserveGameAsync(KuroGameContextBaseV2 context, string key,
        Microsoft.UI.Xaml.Window window, CancellationToken lifetime) =>
        ObserveAsync("game", key, frame => context.ApplyDesktopStateAsync(
            JsonSerializer.Deserialize(frame.Data!, DesktopJson.Default.DesktopState)!,
            frame.HostId,
            frame.Kind == FrameKind.State), window, lifetime);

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

    public static Task ObserveCloudAsync(global::Waves.Core.Contracts.CloudGame.IKuroCloudGameContext context,
        Microsoft.UI.Xaml.Window window, CancellationToken lifetime) =>
        ObserveAsync("cloud", "queue", frame => context.CloudGameProcessTracker.HandleEventAsync(
            JsonSerializer.Deserialize(frame.Data!, DesktopJson.Default.CloudMessageArgs)!), window, lifetime);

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
