using Haiyu.IPC.Clients;
using Haiyu.IPC.Enums;
using Waves.Core.Contracts;
using Waves.Core.Contracts.Tasks;
using Waves.Core.Models.Tasks;
using Waves.Settings;

namespace Haiyu.Services.Tasks;

internal sealed class RemoteTaskManager(LifeClient client, AppSettings settings) : ITaskManager
{
    public void RegsiterTask<T>(T task)
        where T : ITaskService, ITaskName => throw new NotSupportedException("任务只能在后台注册");

    public async Task<IEnumerable<TaskWrapper>> GetTasksAsync()
    {
        var reply = await client.TasksAsync();
        if (!reply.Accepted || reply.State.Tasks.Length == 0)
            throw new InvalidOperationException("后台任务服务未就绪");
        var result = new List<TaskWrapper>();
        foreach (var t in reply.State.Tasks)
        {
            var auto = Waves.Core.Adaptives.BoolAdaptive.Instance.GetForward(
                await settings.ReadAsync(t.SettingName)
            );
            result.Add(
                new(
                    t.Id,
                    LanguageService.GetStringByText(t.Header),
                    LanguageService.GetStringByText(t.Description),
                    t.Running,
                    t.SettingName,
                    auto
                )
            );
        }
        return result;
    }

    public Task InitializeAutoLaunchTasksAsync() => Task.CompletedTask;

    public Task StartTaskAsync(string taskName) => ExecuteAsync(LifeAction.TaskStart, taskName);

    public Task StopTaskAsync(string taskName) => ExecuteAsync(LifeAction.TaskStop, taskName);

    public Task InvokeTaskAsync(string taskName, CancellationToken cts = default) =>
        ExecuteAsync(LifeAction.TaskInvoke, taskName, cts);

    private async Task ExecuteAsync(LifeAction action, string id, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var reply = await client.ScheduleAsync(action, id);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        try
        {
            var state = await client.WaitForTaskAsync(reply, timeout.Token);
            if (state.Error != null)
                throw new InvalidOperationException(state.Error);
        }
        catch (OperationCanceledException) when (action == LifeAction.TaskInvoke && reply.Accepted)
        {
            await client.CancelInvocationAsync(id, reply.RequestId);
            throw;
        }
    }
}
