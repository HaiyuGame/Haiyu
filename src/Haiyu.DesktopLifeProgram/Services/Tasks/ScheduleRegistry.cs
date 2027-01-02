using Haiyu.IPC.Enums;
using Haiyu.IPC.Models;
using Waves.Core.Contracts.Tasks;
using Waves.Core.Services;
using Waves.Core.Services.Tasks;
using Waves.Settings;

namespace Haiyu.DesktopLifeProgram.Services.Tasks;

internal sealed class ScheduleRegistry : IAsyncDisposable
{
    private readonly Dictionary<string, TimerTaskServiceBase> services = new();
    private readonly Dictionary<string, ScheduledTaskState> states = new();
    private readonly Haiyu.KuroClient.KuroClient? client;
    private readonly Dictionary<string, CancellationTokenSource> invocations = new();
    private readonly List<Task> pending = new();
    public object Gate { get; } = new();

    public ScheduleRegistry(SystemEventPublisher systemEvent, bool isolated, bool enabled)
    {
        if (isolated)
        {
            Add(new DiagnosticTask());
            return;
        }
        if (!enabled)
            return;
        var logger = new LoggerService();
        logger.InitLogger(AppSettings.LogPath, Serilog.RollingInterval.Day);
        var accounts = new KuroAccountService(logger, new AppSettings());
        client = new(new SystemProxySettings());
        var publisher = systemEvent;
        Add(new AutoKuroGameSignService(publisher, logger, accounts, client));
        Add(new AutoKuroClientSignService(publisher, logger, accounts, client));
    }

    private void Add<T>(T task)
        where T : TimerTaskServiceBase, ITaskName
    {
        services.Add(task.Guid, task);
        states.Add(
            task.Guid,
            new(
                task.Guid,
                task.DisplayName,
                task.Description,
                task.Note,
                false,
                false,
                Guid.Empty,
                null
            )
        );
    }

    // 调用方与校验任务共用同一把锁，避免空闲退出与提交任务发生竞争。
    public ScheduledTaskState[] Snapshot() => states.Values.ToArray();

    public bool Active => states.Values.Any(s => s.Running || s.Busy);

    public int ActiveCount => states.Values.Count(s => s.Running || s.Busy);

    public string? Submit(Request request, Action changed, CancellationToken token)
    {
        if (request.TaskId is not { } id || !states.TryGetValue(id, out var state))
            return "UnknownTask";
        if (request.Action == LifeAction.TaskCancel)
        {
            if (request.JobId != state.OperationId || !invocations.TryGetValue(id, out var current))
                return "UnknownOperation";
            _ = current.CancelAsync();
            return null;
        }
        if (state.Busy || (state.Running && request.Action == LifeAction.TaskStart))
            return "Busy";
        var service = services[id];
        if (request.Action == LifeAction.TaskInvoke)
        {
            var source = CancellationTokenSource.CreateLinkedTokenSource(token);
            invocations.Add(id, source);
            token = source.Token;
        }
        states[id] = state with { Busy = true, OperationId = request.Id, Error = null };
        changed();
        pending.RemoveAll(t => t.IsCompleted);
        pending.Add(
            Task.Run(async () =>
            {
                string? error = null;
                try
                {
                    switch (request.Action)
                    {
                        case LifeAction.TaskStart:
                            await service.InitializationAsync();
                            break;
                        case LifeAction.TaskStop:
                            await service.CancelAsync();
                            break;
                        case LifeAction.TaskInvoke:
                            await service.InvokeAsync(token);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    error = ex.GetType().Name;
                    if (request.Action == LifeAction.TaskStart)
                    {
                        try
                        {
                            await service.CancelAsync();
                        }
                        catch (Exception cleanup)
                        {
                            error = cleanup.GetType().Name;
                        }
                    }
                }
                finally
                {
                    lock (Gate)
                    {
                        if (invocations.Remove(id, out var source))
                            source.Dispose();
                        states[id] = states[id] with
                        {
                            Busy = false,
                            Running = service.IsRuning,
                            Error = error,
                        };
                        changed();
                    }
                }
            })
        );
        return null;
    }

    public async ValueTask DisposeAsync()
    {
        await Task.WhenAll(pending);
        foreach (var service in services.Values)
            await service.DisposeAsync();
        client?.Dispose();
    }
}
