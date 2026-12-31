using Haiyu.IPC.Clients;
using Haiyu.IPC.Enums;
using HaiyuIPCTest.Infrastructure;

namespace HaiyuIPCTest.Tests.Tasks;

internal static class ScheduleTests
{
    public static async Task RunAsync(LifeClient client, CancellationToken token)
    {
        var list = await client.TasksAsync(token);
        Check.That(
            list.Accepted && list.State.Tasks.Length == 1 && list.State.Jobs.Length == 0,
            "任务范围查询不含校验列表"
        );
        var task = (await client.SnapshotAsync(token)).State.Tasks.Single();
        Check.That(task.Id == "diagnostic" && !task.Running, "隔离实例仅注册调度自检");
        Check.That(
            (await client.ScheduleAsync(LifeAction.TaskStart, "missing", token)).Error
                == "UnknownTask",
            "拒绝未知任务"
        );
        var start = await client.ScheduleAsync(LifeAction.TaskStart, task.Id, token);
        Check.That((await client.WaitForTaskAsync(start, token)).Running, "后台定时器已启动");
        Check.That(
            (await client.ScheduleAsync(LifeAction.TaskStart, task.Id, token)).Error == "Busy",
            "拒绝重复启动"
        );
        Check.That((await client.ExitIfIdleAsync(token)).Error == "Busy", "定时任务阻止空闲退出");
        var stop = await client.ScheduleAsync(LifeAction.TaskStop, task.Id, token);
        Check.That(
            await client.WaitForTaskAsync(stop, token) is { Running: false, Error: null },
            "停止定时器"
        );
        var once = await client.ScheduleAsync(LifeAction.TaskInvoke, task.Id, token);
        Check.That(
            await client.WaitForTaskAsync(once, token) is { Running: false, Error: null },
            "单次执行完成"
        );
        var next = await client.ScheduleAsync(LifeAction.TaskInvoke, task.Id, token);
        Check.That(
            !(await client.CancelInvocationAsync(task.Id, once.RequestId, token)).Accepted,
            "旧操作编号无法取消新任务"
        );
        Check.That(
            (await client.CancelInvocationAsync(task.Id, next.RequestId, token)).Accepted,
            "取消当前单次执行"
        );
        Check.That(
            (await client.WaitForTaskAsync(next, token)).Error
                is "TaskCanceledException"
                    or "OperationCanceledException",
            "确认后台取消结果"
        );
    }
}
