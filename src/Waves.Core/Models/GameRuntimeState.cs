namespace Waves.Core.Models;

/// <summary>本地游戏运行快照，不依赖资源接口或下载进度。</summary>
public sealed record GameRuntimeState(bool IsRunning, TimeSpan SessionTime, TimeSpan TotalTime);
