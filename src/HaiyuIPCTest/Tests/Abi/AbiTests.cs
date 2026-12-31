using Haiyu.IPC.Clients;
using Haiyu.IPC.Models;
using HaiyuIPCTest.Infrastructure;

namespace HaiyuIPCTest.Tests.Abi;

internal static class AbiTests
{
    public static async Task RunAsync(string instance, CancellationToken token)
    {
        var client = new PageClient(instance);
        var cold = await client.CallAsync(new(FrameKind.Query, "abi", "status"), token);
        Check.That(cold.Kind == FrameKind.State && cold.Data is [0], "后台冷启动时无 ABI 实例");

        bool unknownFailed = false;
        try
        {
            await client.CallAsync(new(FrameKind.Command, "abi", "unknown"), token);
        }
        catch (InvalidOperationException)
        {
            unknownFailed = true;
        }
        Check.That(unknownFailed, "拒绝未知 ABI 命令");

        // 对隔离空目录并发初始化应均明确失败，且之后仍可重试。
        var results = await Task.WhenAll(
            TryInitAsync(client, token),
            TryInitAsync(client, token)
        );
        Check.That(results.All(failed => failed), "并发初始化失败均返回错误");

        var afterInit = await client.CallAsync(new(FrameKind.Query, "abi", "status"), token);
        Check.That(afterInit.Kind == FrameKind.State && afterInit.Data is [0], "初始化失败后保持未启动状态");

        Check.That(await TryInitAsync(client, token), "初始化失败后允许重试");

        var close = await client.CallAsync(new(FrameKind.Command, "abi", "close"), token);
        Check.That(close.Kind == FrameKind.Result, "未初始化时关闭 ABI 幂等成功");
    }

    private static async Task<bool> TryInitAsync(PageClient client, CancellationToken token)
    {
        try
        {
            await client.CallAsync(new(FrameKind.Command, "abi", "initialize"), token);
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }
}
