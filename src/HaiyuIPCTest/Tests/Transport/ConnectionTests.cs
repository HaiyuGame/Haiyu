using Haiyu.IPC.Clients;
using HaiyuIPCTest.Infrastructure;

namespace HaiyuIPCTest.Tests.Transport;

internal static class ConnectionTests
{
    public static async Task RunAsync(TestHost host, LifeClient client, CancellationToken token)
    {
        var initial = await host.StartAsync(client, token);
        Check.That(initial.Jobs.Length == 7, "读取七个本地游戏通道");
        var reads = await Task.WhenAll(
            Enumerable.Range(0, 16).Select(_ => client.SnapshotAsync(token))
        );
        Check.That(
            reads.All(r => r.Accepted && r.State.HostId == initial.HostId)
                && reads.Select(r => r.RequestId).Distinct().Count() == reads.Length,
            "并发查询的响应逐一对应"
        );
        await using var stream = client.WatchAsync(token).GetAsyncEnumerator();
        Check.That(
            await stream.MoveNextAsync() && stream.Current.HostId == initial.HostId,
            "订阅首帧为完整快照"
        );
        await host.StopAsync(client, token);
        using var bootstrap = new LifeClient(host.Instance);
        var fresh = await host.StartAsync(bootstrap, token);
        Check.That(
            fresh.HostId != initial.HostId
                && (await client.SnapshotAsync(token)).State.HostId == fresh.HostId,
            "重启后命令管道重连"
        );
        while (await stream.MoveNextAsync())
        {
            if (stream.Current.HostId != fresh.HostId)
                continue;
            Check.That(stream.Current.Jobs.Length == 7, "事件订阅自动恢复");
            return;
        }
        throw new InvalidOperationException("订阅意外结束");
    }
}
