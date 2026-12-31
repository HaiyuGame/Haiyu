using System.IO.Pipes;
using System.Runtime.CompilerServices;
using Haiyu.IPC.Models;
using Haiyu.IPC.Transport;

namespace Haiyu.IPC.Clients;

public sealed class PageClient(string instance = "Main")
{
    private readonly string name = Wire.Name(instance, false) + ".Scoped.v1";

    public async IAsyncEnumerable<LifeFrame> ReadAsync(LifeFrame request,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(3000, token).ConfigureAwait(false);
        await Wire.Send(pipe, request, token).ConfigureAwait(false);
        while (true)
        {
            var frame = await Wire.Receive<LifeFrame>(pipe, token).ConfigureAwait(false);
            if (frame.Kind == FrameKind.Error)
                throw new InvalidOperationException(frame.Error);
            yield return frame;
            if (frame.Kind is FrameKind.Result or FrameKind.State or FrameKind.Resync)
                yield break;
        }
    }

    public async Task<LifeFrame> CallAsync(LifeFrame request, CancellationToken token = default)
    {
        await foreach (var frame in ReadAsync(request, token).ConfigureAwait(false))
            return frame;
        throw new EndOfStreamException();
    }

    public async Task ObserveAsync(string topic, string key, Func<LifeFrame, ValueTask> apply,
        CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var state = await CallAsync(new(FrameKind.Query, topic, key), token);
                token.ThrowIfCancellationRequested();
                await apply(state);
                token.ThrowIfCancellationRequested();
                var subscribe = state with { Kind = FrameKind.Subscribe, Data = null };
                await foreach (var frame in ReadAsync(subscribe, token))
                {
                    token.ThrowIfCancellationRequested();
                    if (frame.Kind == FrameKind.Event)
                        await apply(frame);
                }
            }
            catch (Exception e) when (e is IOException or TimeoutException)
            {
                await Task.Delay(750, token);
            }
        }
    }
}
