using Haiyu.DesktopLifeProgram.Services.Tasks;
using Haiyu.IPC.Enums;
using Haiyu.IPC.Models;
using Waves.Core.Common;
using Waves.Core.Common.Downloads;
using Waves.Core.GameContext;
using Waves.Core.Models.Enums;

namespace Haiyu.DesktopLifeProgram.Services.Verification;

/// <summary>
/// 旧版 LifeServer 管道的请求处理器：管理 7 个游戏通道的单文件 MD5 校验槽位，并统一转发定时任务与生成状态快照。
/// </summary>
internal sealed class VerificationJobs(ScheduleRegistry schedules) : IDisposable
{
    private readonly object gate = schedules.Gate;
    private readonly Guid hostId = Guid.NewGuid();
    private readonly Dictionary<string, Slot> slots = GameContextFactory
        .GetAllLocalContextName()
        .ToDictionary(key => key, key => new Slot(key), StringComparer.Ordinal);
    private long revision;
    private bool exiting;
    public long Revision => Interlocked.Read(ref revision);

    public int ActiveScheduledTaskCount
    {
        get
        {
            lock (gate)
                return schedules.ActiveCount;
        }
    }

    public LifeSnapshot Snapshot()
    {
        lock (gate)
            return new(
                hostId,
                Environment.ProcessId,
                revision,
                slots.Values.Select(s => s.Status).ToArray(),
                schedules.Snapshot()
            );
    }

    public LifeReply Execute(Request request, CancellationToken token)
    {
        lock (gate)
        {
            LifeReply Reply(string? error = null) =>
                new(
                    request.Id,
                    error,
                    request.Action >= LifeAction.TaskStart
                        ? new LifeSnapshot(
                            hostId,
                            Environment.ProcessId,
                            revision,
                            [],
                            request.Action == LifeAction.TaskList ? schedules.Snapshot() : []
                        )
                        : Snapshot()
                );
            if (request.Action == LifeAction.TaskList)
                return Reply();
            if (exiting)
                return Reply("Stopping");
            if (request.Action == LifeAction.Snapshot)
                return Reply();
            if (request.Action == LifeAction.ExitIfIdle)
            {
                if (schedules.Active || slots.Values.Any(s => s.Control != null))
                    return Reply("Busy");
                exiting = true;
                return Reply();
            }
            if (
                request.Action
                is LifeAction.TaskStart
                    or LifeAction.TaskStop
                    or LifeAction.TaskInvoke
                    or LifeAction.TaskCancel
            )
                return Reply(schedules.Submit(request, () => revision++, token));
            if (request.Action == LifeAction.Verify)
            {
                if (request.Context is null || !slots.TryGetValue(request.Context, out var slot))
                    return Reply("UnknownContext");
                if (slot.Control != null)
                    return Reply("Busy");
                if (
                    request.JobId == Guid.Empty
                    || slots.Values.Any(s => s.Status.JobId == request.JobId)
                )
                    return Reply("InvalidJob");
                if (
                    request.Md5 is not { Length: 32 } hash
                    || !hash.All(char.IsAsciiHexDigit)
                    || request.File is not { Length: > 3 and <= 32767 } path
                    || !Path.IsPathFullyQualified(path)
                    || !char.IsAsciiLetter(path[0])
                    || path[1] != ':'
                    || path.AsSpan(2).Contains(':')
                    || path.Contains('\0')
                    || path.Contains("//")
                )
                    return Reply("InvalidFile");
                slot.Status = new(request.Context, request.JobId, JobPhase.Running, 0, 0);
                var state = new DownloadState
                {
                    CancelToken = CancellationTokenSource.CreateLinkedTokenSource(token),
                };
                slot.Control = state;
                revision++;
                slot.Worker = Task.Run(() => Verify(slot, state, path, hash));
                return Reply();
            }
            var job = slots.Values.FirstOrDefault(s => s.Status.JobId == request.JobId);
            if (job?.Control is not { } control)
                return Reply("NotRunning");
            var phase = job.Status.Phase;
            switch (request.Action)
            {
                case LifeAction.Pause when phase == JobPhase.Running:
                    control.PauseAsync().GetAwaiter().GetResult();
                    phase = JobPhase.Paused;
                    break;
                case LifeAction.Resume when phase == JobPhase.Paused:
                    control.ResumeAsync().GetAwaiter().GetResult();
                    phase = JobPhase.Running;
                    break;
                case LifeAction.Cancel when phase is JobPhase.Running or JobPhase.Paused:
                    control.CancelToken.Cancel();
                    phase = JobPhase.Cancelling;
                    break;
                default:
                    return Reply("InvalidTransition");
            }
            job.Status = job.Status with { Phase = phase };
            revision++;
            return Reply();
        }
    }

    private async Task Verify(Slot slot, DownloadState state, string path, string hash)
    {
        JobPhase result = JobPhase.Failed;
        try
        {
            var sink = new ProgressSink(
                (done, total) =>
                {
                    lock (gate)
                    {
                        slot.Status = slot.Status with { Bytes = done, Total = total };
                        revision++;
                    }
                }
            );
            if (!File.Exists(path))
                return;
            // Waves.Core 返回 true 表示文件需要修复，读取失败也会返回 true。
            bool mismatch = await VerifyTask.ValidateGameFileAsync(
                hash,
                path,
                state,
                state.CancelToken,
                sink
            );
            result = mismatch ? JobPhase.NeedsRepair : JobPhase.Verified;
        }
        catch (OperationCanceledException)
        {
            result = JobPhase.Cancelled;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Verify failed: {error.GetType().Name}");
        }
        finally
        {
            lock (gate)
            {
                slot.Status = slot.Status with
                {
                    Phase = state.CancelToken.IsCancellationRequested ? JobPhase.Cancelled : result,
                };
                slot.Control = null;
                state.CancelToken.Dispose();
                revision++;
            }
        }
    }

    public void Dispose()
    {
        Task[] pending;
        lock (gate)
        {
            exiting = true;
            foreach (var slot in slots.Values)
                slot.Control?.CancelToken.Cancel();
            pending = slots.Values.Select(s => s.Worker).ToArray();
        }
        Task.WhenAll(pending).GetAwaiter().GetResult();
    }
}
