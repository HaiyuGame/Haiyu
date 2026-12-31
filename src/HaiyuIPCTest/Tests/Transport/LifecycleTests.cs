using Haiyu.IPC.Clients;
using Haiyu.IPC.Models;
using HaiyuIPCTest.Infrastructure;

namespace HaiyuIPCTest.Tests.Transport;

internal static class LifecycleTests
{
    public static async Task RunAsync(string executable, CancellationToken token)
    {
        // 场景 A：UI 在线时执行整体退出，应通知 UI 后正常退出后台。
        using (var host = new TestHost(executable))
        using (var bootstrap = new LifeClient(host.Instance))
        {
            await host.StartAsync(bootstrap, token);
            var pages = new PageClient(host.Instance);
            await using var uiEvents = pages
                .ReadAsync(new(FrameKind.Subscribe, "ui", "window"), token)
                .GetAsyncEnumerator();
            var received = uiEvents.MoveNextAsync().AsTask();
            // 等待服务端完成 UI 订阅登记后再下发退出命令。
            await Task.Delay(200, token);
            var ack = await pages.CallAsync(new(FrameKind.Command, "ui", "shutdown"), token);
            Check.That(ack.Kind == FrameKind.Result && ack.Key == "shutdown", "整体退出命令返回确认");
            Check.That(
                await received && uiEvents.Current.Kind == FrameKind.Event
                    && uiEvents.Current.Topic == "ui"
                    && uiEvents.Current.Key == "shutdown",
                "整体退出通知在线 UI 一同退出"
            );
            await uiEvents.DisposeAsync();
            await host.WaitForExitAsync(token);
        }

        // 场景 B：UI 离线时执行整体退出，后台无需等待 UI 直接正常退出。
        using (var host = new TestHost(executable))
        using (var bootstrap = new LifeClient(host.Instance))
        {
            await host.StartAsync(bootstrap, token);
            var pages = new PageClient(host.Instance);
            var ack = await pages.CallAsync(new(FrameKind.Command, "ui", "shutdown"), token);
            Check.That(ack.Kind == FrameKind.Result && ack.Key == "shutdown", "UI 离线时整体退出命令返回确认");
            await host.WaitForExitAsync(token);
        }
    }
}
