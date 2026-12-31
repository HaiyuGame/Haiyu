using Haiyu.IPC.Clients;
using Haiyu.IPC.Models;

namespace HaiyuIPCTest.Tests.Transport;

internal static class PageTests
{
    public static async Task RunAsync(string instance, CancellationToken token)
    {
        var client = new PageClient(instance);
        foreach (string key in new[] { "WavesMainGameContextV2", "WavesBiliBiliGameContextV2",
            "WavesGlobalGameContextV2", "PunishMainGameContextV2", "PunishBiliBiliGameContextV2",
            "PunishGlobalGameContextV2", "PunishTwGameContextV2" })
        {
            var game = await client.CallAsync(new(FrameKind.Query, "game", key), token);
            if (game.Key != key || game.Kind != FrameKind.State || game.Data is not { Length: > 0 })
                throw new Exception("Wrong game");
            var ready = await client.CallAsync(game with { Kind = FrameKind.Subscribe, Data = null }, token);
            if (ready.Kind != FrameKind.Ready) throw new Exception("Game subscription rejected");
        }
        Console.WriteLine("通过  七个真实游戏上下文独立查询和订阅");
        var query = new LifeFrame(FrameKind.Query, "probe", "test");
        var first = await client.CallAsync(query, token);
        await client.CallAsync(query with { Kind = FrameKind.Command, Data = [1] }, token);
        var stale = await client.CallAsync(first with { Kind = FrameKind.Subscribe, Data = null }, token);
        if (stale.Kind != FrameKind.Resync) throw new Exception("Stale subscription");
        var current = await client.CallAsync(query, token);
        if (current.Data![0] != 1) throw new Exception("Missing state");
        await using var reader = client.ReadAsync(current with { Kind = FrameKind.Subscribe, Data = null }, token)
            .GetAsyncEnumerator();
        if (!await reader.MoveNextAsync() || reader.Current.Kind != FrameKind.Ready)
            throw new Exception("Subscription rejected");
        var next = reader.MoveNextAsync().AsTask();
        await Task.Delay(2200, token);
        if (next.IsCompleted) throw new Exception("Idle traffic");
        await client.CallAsync(query with { Kind = FrameKind.Command, Data = [2] }, token);
        if (!await next || reader.Current.Kind != FrameKind.Event || reader.Current.Data![0] != 2)
            throw new Exception("Missing event");
        Console.WriteLine("通过  先查询后订阅、版本冲突、空闲零推送、增量事件");

        // 多订阅者隔离：同一版本下建立两条独立订阅。
        var sharedState = await client.CallAsync(query, token);
        await using var sub1 = client.ReadAsync(sharedState with { Kind = FrameKind.Subscribe, Data = null }, token)
            .GetAsyncEnumerator();
        await using var sub2 = client.ReadAsync(sharedState with { Kind = FrameKind.Subscribe, Data = null }, token)
            .GetAsyncEnumerator();
        if (!await sub1.MoveNextAsync() || sub1.Current.Kind != FrameKind.Ready
            || !await sub2.MoveNextAsync() || sub2.Current.Kind != FrameKind.Ready)
            throw new Exception("Multi-subscriber rejected");
        await client.CallAsync(query with { Kind = FrameKind.Command, Data = [3] }, token);
        if (!await sub1.MoveNextAsync() || sub1.Current.Data![0] != 3
            || !await sub2.MoveNextAsync() || sub2.Current.Data![0] != 3)
            throw new Exception("Multi-subscriber event mismatch");
        await sub1.DisposeAsync();
        await client.CallAsync(query with { Kind = FrameKind.Command, Data = [4] }, token);
        if (!await sub2.MoveNextAsync() || sub2.Current.Data![0] != 4)
            throw new Exception("Remaining subscriber affected by peer dispose");
        Console.WriteLine("通过  多订阅者相互隔离、单端释放不影响另一端");
    }
}
