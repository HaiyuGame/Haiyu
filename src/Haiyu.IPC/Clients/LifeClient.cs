using System.IO.Pipes;
using System.Runtime.CompilerServices;
using Haiyu.IPC.Enums;
using Haiyu.IPC.Models;
using Haiyu.IPC.Transport;

namespace Haiyu.IPC.Clients;

public sealed class LifeClient(string instance = "Main") : IDisposable
{
    private readonly string commands = Wire.Name(instance, false);
    private readonly string events = Wire.Name(instance, true);
    private readonly SemaphoreSlim serial = new(1);
    private readonly CancellationTokenSource lifetime = new();
    private NamedPipeClientStream? connection;

    private static async Task<NamedPipeClientStream> Connect(string name, CancellationToken token)
    {
        var pipe = new NamedPipeClientStream(
            ".",
            name,
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
        );
        try
        {
            await pipe.ConnectAsync(2500, token).ConfigureAwait(false);
            return pipe;
        }
        catch
        {
            pipe.Dispose();
            throw;
        }
    }

    public Task<LifeReply> TasksAsync(CancellationToken token = default) =>
        Send(new(Guid.NewGuid(), LifeAction.TaskList, null, default, null, null), token);

    public Task<LifeReply> SnapshotAsync(CancellationToken token = default) =>
        Send(new(Guid.NewGuid(), LifeAction.Snapshot, null, default, null, null), token);

    public Task<LifeReply> VerifyAsync(
        string context,
        string path,
        string md5,
        CancellationToken token = default
    ) =>
        Send(
            new(
                Guid.NewGuid(),
                LifeAction.Verify,
                context,
                Guid.NewGuid(),
                Path.GetFullPath(path),
                md5
            ),
            token
        );

    public Task<LifeReply> ControlAsync(
        LifeAction action,
        Guid jobId,
        CancellationToken token = default
    ) =>
        action is LifeAction.Pause or LifeAction.Resume or LifeAction.Cancel
            ? Send(new(Guid.NewGuid(), action, null, jobId, null, null), token)
            : throw new ArgumentOutOfRangeException(nameof(action));

    public Task<LifeReply> ScheduleAsync(
        LifeAction action,
        string taskId,
        CancellationToken token = default
    ) =>
        action is LifeAction.TaskStart or LifeAction.TaskStop or LifeAction.TaskInvoke
            ? Send(new(Guid.NewGuid(), action, null, default, null, null, taskId), token)
            : throw new ArgumentOutOfRangeException(nameof(action));

    public Task<LifeReply> CancelInvocationAsync(
        string id,
        Guid operation,
        CancellationToken token = default
    ) => Send(new(Guid.NewGuid(), LifeAction.TaskCancel, null, operation, null, null, id), token);

    // 不占用命令管道等待长任务。重连后只接受同一后台、同一次操作的结果。
    public async Task<ScheduledTaskState> WaitForTaskAsync(
        LifeReply reply,
        CancellationToken token = default
    )
    {
        if (!reply.Accepted)
            throw new InvalidOperationException(reply.Error);
        await foreach (var snapshot in WatchAsync(token).ConfigureAwait(false))
        {
            if (snapshot.HostId != reply.State.HostId)
                throw new IOException("后台进程已重启");
            var state =
                snapshot.Tasks.FirstOrDefault(t => t.OperationId == reply.RequestId)
                ?? throw new IOException("任务操作已被替换");
            if (!state.Busy)
                return state;
        }
        throw new OperationCanceledException(token);
    }

    public Task<LifeReply> ExitIfIdleAsync(CancellationToken token = default) =>
        Send(new(Guid.NewGuid(), LifeAction.ExitIfIdle, null, default, null, null), token);

    private async Task<LifeReply> Send(Request request, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        await serial.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            // 响应丢失时，后台可能已经执行了命令。只重试查询，防止重复提交任务。
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    var pipe = connection ??= await Connect(commands, deadline.Token)
                        .ConfigureAwait(false);
                    await Wire.Send(pipe, request, deadline.Token).ConfigureAwait(false);
                    var reply = await Wire.Receive<LifeReply>(pipe, deadline.Token)
                        .ConfigureAwait(false);
                    if (reply.RequestId != request.Id)
                        throw new InvalidDataException("Wrong reply ID.");
                    return reply;
                }
                catch (Exception ex)
                {
                    Interlocked.Exchange(ref connection, null)?.Dispose();
                    if (
                        attempt != 0
                        || request.Action != LifeAction.Snapshot
                        || ex is not IOException
                    )
                        throw;
                }
            }
        }
        finally
        {
            serial.Release();
        }
    }

    // 首次连接和断线重连后，第一帧都包含完整状态，前台可据此恢复进度。
    public async IAsyncEnumerable<LifeSnapshot> WatchAsync(
        [EnumeratorCancellation] CancellationToken token = default
    )
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        NamedPipeClientStream? pipe = null;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                LifeSnapshot state;
                try
                {
                    pipe ??= await Connect(events, stop.Token).ConfigureAwait(false);
                    state = await Wire.Receive<LifeSnapshot>(pipe, stop.Token)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or TimeoutException)
                {
                    pipe?.Dispose();
                    pipe = null;
                    await Task.Delay(300, stop.Token).ConfigureAwait(false);
                    continue;
                }
                yield return state;
            }
        }
        finally
        {
            pipe?.Dispose();
        }
    }

    public void Dispose()
    {
        lifetime.Cancel();
        Interlocked.Exchange(ref connection, null)?.Dispose();
    }
}
