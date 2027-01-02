using System.Text.Json;
using Haiyu.IPC.Clients;
using Haiyu.IPC.Models;
using HaiyuIPCTest.Infrastructure;

namespace HaiyuIPCTest.Tests.Transport;

internal static class HealthTests
{
    public static async Task RunAsync(string instance, CancellationToken token)
    {
        var pages = new PageClient(instance);

        var reply = await pages.CallAsync(new(FrameKind.Query, "health", "status"), token);
        Check.That(reply.Kind == FrameKind.State && reply.Data is not null, "health/status 返回状态帧");
        using var doc = JsonDocument.Parse(reply.Data!);
        var root = doc.RootElement;
        int pid = root.GetProperty("ProcessId").GetInt32();
        long uptime = root.GetProperty("UptimeSeconds").GetInt64();
        long ws = root.GetProperty("WorkingSetBytes").GetInt64();
        long managed = root.GetProperty("ManagedHeapBytes").GetInt64();
        int activeTransfers = root.GetProperty("ActiveTransferCount").GetInt32();
        int runningGames = root.GetProperty("RunningGameCount").GetInt32();
        bool isAbiRunning = root.GetProperty("IsAbiRunning").GetBoolean();

        Check.That(pid > 0, "health/status 进程 ID 有效");
        Check.That(ws > 0, "health/status 工作集字节数有效");
        Check.That(managed > 0, "health/status 托管堆字节数有效");
        Check.That(uptime >= 0, "health/status 运行时长非负");
        Check.That(!isAbiRunning, "health/status 冷启动时 ABI 未运行");
        Check.That(activeTransfers == 0, "health/status 初始无活跃传输");
        Check.That(runningGames == 0, "health/status 初始无运行中游戏");

        var gcReply = await pages.CallAsync(new(FrameKind.Command, "health", "gc"), token);
        Check.That(gcReply.Kind == FrameKind.Result && gcReply.Data is not null, "health/gc 返回结果帧");
        using var gcDoc = JsonDocument.Parse(gcReply.Data!);
        int gcPid = gcDoc.RootElement.GetProperty("ProcessId").GetInt32();
        Check.That(gcPid == pid, "health/gc 返回同进程健康快照");

        bool rejected = false;
        try
        {
            await pages.CallAsync(new(FrameKind.Query, "health", "unknown"), token);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        Check.That(rejected, "拒绝未知 health 查询键");
    }
}
