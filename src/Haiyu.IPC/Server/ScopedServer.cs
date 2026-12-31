using System.IO.Pipes;
using System.Threading.Channels;
using Haiyu.IPC.Models;
using Haiyu.IPC.Transport;

namespace Haiyu.IPC.Server;

public sealed class ScopedServer(string instance)
{
    public async Task ListenAsync(
        Func<LifeFrame, Stream, CancellationToken, Task> handle,
        CancellationToken stop
    )
    {
        string name = Wire.Name(instance, false) + ".Scoped.v1";
        await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => Accept()));

        async Task Accept()
        {
            while (!stop.IsCancellationRequested)
            {
                await using var pipe = new NamedPipeServerStream(
                    name,
                    PipeDirection.InOut,
                    24,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
                );
                using var session = CancellationTokenSource.CreateLinkedTokenSource(stop);
                try
                {
                    await pipe.WaitForConnectionAsync(stop);
                    session.CancelAfter(5000);
                    var request = await Wire.Receive<LifeFrame>(pipe, session.Token);
                    session.CancelAfter(Timeout.Infinite);
                    // 该流上不会再有后续请求；读取到 EOF 时即可释放空闲订阅。
                    var closed = pipe.ReadAsync(new byte[1].AsMemory(), session.Token).AsTask();
                    var work = handle(request, pipe, session.Token);
                    await Task.WhenAny(closed, work);
                    await session.CancelAsync();
                    await work;
                    try
                    {
                        await closed;
                    }
                    catch (OperationCanceledException) { }
                }
                catch (Exception e)
                    when (e is OperationCanceledException
                        || e.GetType() == typeof(IOException)
                        || e is EndOfStreamException
                    ) { }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"Scoped request failed: {e.GetType().Name}");
                    try
                    {
                        using var timeout = new CancellationTokenSource(1000);
                        await SendAsync(
                            pipe,
                            new(FrameKind.Error, "", "", Error: e.GetType().Name),
                            timeout.Token
                        );
                    }
                    catch (Exception error)
                        when (error is IOException or OperationCanceledException) { }
                }
            }
        }
    }

    public static Task SendAsync(Stream pipe, LifeFrame frame, CancellationToken token) =>
        Wire.Send(pipe, frame, token);
}

public sealed class StatePublisher(string topic, string key, byte[] initial)
{
    private readonly object gate = new();
    private readonly HashSet<Channel<LifeFrame>> listeners = [];
    private LifeFrame current = new(FrameKind.State, topic, key, initial, Guid.NewGuid());

    public void Publish(byte[] data)
    {
        lock (gate)
        {
            current = current with { Data = data, Revision = current.Revision + 1 };
            foreach (var channel in listeners)
                if (!channel.Writer.TryWrite(current with { Kind = FrameKind.Event }))
                    channel.Writer.TryComplete();
        }
    }

    public async Task ServeAsync(LifeFrame request, Stream pipe, CancellationToken token)
    {
        if (request.Kind == FrameKind.Query)
        {
            LifeFrame state;
            lock (gate)
                state = current;
            await ScopedServer.SendAsync(pipe, state, token);
            return;
        }
        if (request.Kind != FrameKind.Subscribe)
            throw new InvalidDataException();
        var channel = Channel.CreateBounded<LifeFrame>(64);
        lock (gate)
        {
            if (request.HostId == current.HostId && request.Revision == current.Revision)
                listeners.Add(channel);
            else
            {
                channel.Writer.TryWrite(request with { Kind = FrameKind.Resync });
                channel.Writer.TryComplete();
            }
        }
        try
        {
            if (!channel.Reader.TryPeek(out var first) || first.Kind != FrameKind.Resync)
                await ScopedServer.SendAsync(pipe, request with { Kind = FrameKind.Ready }, token);
            await foreach (var frame in channel.Reader.ReadAllAsync(token))
                await ScopedServer.SendAsync(pipe, frame, token);
        }
        finally
        {
            lock (gate)
                listeners.Remove(channel);
        }
    }
}
