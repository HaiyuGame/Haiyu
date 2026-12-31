using System.IO.Pipes;
using Haiyu.DesktopLifeProgram.Services.Verification;
using Haiyu.IPC.Enums;
using Haiyu.IPC.Models;
using Haiyu.IPC.Transport;
using Microsoft.Extensions.Hosting;

namespace Haiyu.DesktopLifeProgram.Transport;

internal sealed class LifeServer(
    string instance,
    VerificationJobs jobs,
    IHostApplicationLifetime lifetime
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        // 两个管道分别等待连接，避免读取事件较慢的客户端阻塞控制命令。
        var listeners = new List<Task>();
        foreach (bool events in new[] { false, true })
        {
            var name = Wire.Name(instance, events);
            for (int i = 0; i < 8; i++)
                listeners.Add(Listen(name, events, stop));
        }
        await Task.WhenAll(listeners);
    }

    private async Task Listen(string name, bool events, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await using var pipe = new NamedPipeServerStream(
                name,
                PipeDirection.InOut,
                8,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
            );
            try
            {
                await pipe.WaitForConnectionAsync(stop);
                if (events)
                    await Publish(pipe, stop);
                else
                    await Dispatch(pipe, stop);
            }
            catch (Exception e)
                when (e
                        is IOException
                            or InvalidDataException
                            or OperationCanceledException
                            or MemoryPack.MemoryPackSerializationException
                )
            {
                // 只断开当前异常连接，其他客户端和正在执行的任务不受影响。
                if (e is MemoryPack.MemoryPackSerializationException)
                    Console.Error.WriteLine($"管道序列化异常：{e.Message}");
            }
        }
    }

    private async Task Dispatch(Stream pipe, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            var request = await Wire.Receive<Request>(pipe, stop);
            var reply = instance == "Main" && request.Action == LifeAction.ExitIfIdle
                ? new LifeReply(request.Id, "Resident", jobs.Snapshot())
                : jobs.Execute(request, stop);
            bool exit = request.Action == LifeAction.ExitIfIdle && reply.Accepted;
            using var write = CancellationTokenSource.CreateLinkedTokenSource(stop);
            write.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                await Wire.Send(pipe, reply, write.Token);
            }
            finally
            {
                if (exit)
                    lifetime.StopApplication();
            }
        }
    }

    private async Task Publish(Stream pipe, CancellationToken stop)
    {
        long revision = -1;
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var disconnected = pipe.ReadAsync(new byte[1].AsMemory(), connection.Token).AsTask();
        using var clock = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        do
        {
            if (disconnected.IsCompleted) return;
            if (jobs.Revision == revision)
                continue;
            var snapshot = jobs.Snapshot();
            if (instance == "Main") snapshot = snapshot with { Jobs = [] };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            await Wire.Send(pipe, snapshot, deadline.Token);
            revision = snapshot.Revision;

        } while (await clock.WaitForNextTickAsync(stop));
    }
}
