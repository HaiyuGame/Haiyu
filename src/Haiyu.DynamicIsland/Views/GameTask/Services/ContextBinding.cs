using Waves.Core.Contracts;
using Waves.Core.Contracts.Events;
using Waves.Core.Models;
using Waves.Core.Services;

namespace Haiyu.DynamicIsland.Views.GameTask.Services;
public sealed class ContextBinding
{
    public required IGameContextV2 Context { get; init; }
    public required ServerDisplay Server { get; init; }
    public required string GameName { get; init; }
    public required string IconUri { get; init; }
    public OnTrakcerChanged<GameProgressTracker>? Handler { get; set; }
    public int IsDirty;
    public bool IsActiveTask;
    public bool LastPaused;
    public long LastDownloadTickMs;
}
