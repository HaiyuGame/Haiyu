using System.Diagnostics;
using Haiyu.IPC.Clients;
using Haiyu.IPC.Models;

namespace HaiyuIPCTest.Infrastructure;

internal sealed class TestHost(string executable) : IDisposable
{
    private Process? process;
    public string Instance { get; } = Guid.NewGuid().ToString("N");

    public async Task<LifeSnapshot> StartAsync(LifeClient client, CancellationToken token)
    {
        // 每轮单独建立管道，不连接正在使用的正式后台。
        process =
            Process.Start(
                new ProcessStartInfo(executable)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    ArgumentList = { "--instance", Instance },
                }
            ) ?? throw new InvalidOperationException("后台启动失败");
        var state = (await client.SnapshotAsync(token)).State;
        Check.That(
            state.ProcessId == process.Id && state.ProcessId != Environment.ProcessId,
            "独立后台进程"
        );
        return state;
    }

    public async Task WaitForExitAsync(CancellationToken token)
    {
        await process!.WaitForExitAsync(token);
        Check.That(process.ExitCode == 0, "后台正常退出");
        process.Dispose();
        process = null;
    }

    public async Task StopAsync(LifeClient client, CancellationToken token)
    {
        Check.That((await client.ExitIfIdleAsync(token)).Accepted, "空闲后台接受退出");
        await WaitForExitAsync(token);
    }

    public void Dispose()
    {
        // 测试异常退出时，仅回收本轮创建的进程。
        if (process is { HasExited: false })
            process.Kill();
        process?.Dispose();
    }
}
