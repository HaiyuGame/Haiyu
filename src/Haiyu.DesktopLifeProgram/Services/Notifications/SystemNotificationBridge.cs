using System.Threading.Channels;
using Haiyu.IPC.Models;
using Haiyu.IPC.Server;
using Microsoft.Extensions.Hosting;
using Waves.Api.Models;
using Waves.Core.Contracts.Events;
using Waves.Core.Services;

namespace Haiyu.DesktopLifeProgram.Services.Notifications;

/// <summary>
/// 后台系统通知桥接服务：订阅后台 <see cref="SystemEventPublisher"/> 并通过命名管道转发给已连接的前台 UI 客户端。
/// 无前台连接时直接丢弃（方案 A）。
/// </summary>
internal sealed class SystemNotificationBridge(SystemEventPublisher publisher)
    : IHostedService,
        IDisposable
{
    private readonly object _gate = new();
    private readonly HashSet<Channel<byte[]>> _subscribers = [];
    private IGameEventSubscription? _subscription;
    private int _stopped;

    public async Task StartAsync(CancellationToken token)
    {
        if (Volatile.Read(ref _stopped) != 0 || _subscription is not null)
        {
            return;
        }

        var subscription = await publisher.SubscribeAsync(OnSystemMessagePublished);
        if (Volatile.Read(ref _stopped) != 0)
        {
            subscription.Dispose();
            return;
        }

        var previous = Interlocked.Exchange(ref _subscription, subscription);
        previous?.Dispose();
    }

    public Task StopAsync(CancellationToken token)
    {
        Dispose();
        return Task.CompletedTask;
    }

    private ValueTask OnSystemMessagePublished(SystemMessagerModel model)
    {
        if (Volatile.Read(ref _stopped) != 0 || model is null)
        {
            return ValueTask.CompletedTask;
        }

        lock (_gate)
        {
            if (_subscribers.Count == 0)
            {
                return ValueTask.CompletedTask;
            }
        }

        var payload = new SystemNotificationPayload(
            model.Title,
            model.Message ?? string.Empty,
            (int)model.Level,
            model.Delay,
            model.Time
        ).ToBytes();

        lock (_gate)
        {
            foreach (var channel in _subscribers)
            {
                channel.Writer.TryWrite(payload);
            }
        }

        return ValueTask.CompletedTask;
    }

    public async Task HandleAsync(LifeFrame request, Stream pipe, CancellationToken token)
    {
        if (request.Kind != FrameKind.Subscribe || request.Key != "events")
        {
            throw new InvalidDataException();
        }

        var channel = Channel.CreateBounded<byte[]>(
            new BoundedChannelOptions(64)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false,
            }
        );

        lock (_gate)
        {
            if (Volatile.Read(ref _stopped) != 0)
            {
                channel.Writer.TryComplete();
                return;
            }

            _subscribers.Add(channel);
        }

        try
        {
            await ScopedServer.SendAsync(pipe, request with { Kind = FrameKind.Ready }, token);
            await foreach (var payload in channel.Reader.ReadAllAsync(token))
            {
                await ScopedServer.SendAsync(
                    pipe,
                    new(FrameKind.Event, "system", "events", payload),
                    token
                );
            }
        }
        finally
        {
            lock (_gate)
            {
                _subscribers.Remove(channel);
                channel.Writer.TryComplete();
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        Interlocked.Exchange(ref _subscription, null)?.Dispose();

        lock (_gate)
        {
            foreach (var channel in _subscribers)
            {
                channel.Writer.TryComplete();
            }

            _subscribers.Clear();
        }
    }
}
