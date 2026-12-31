using System.Text.Json;
using GrayExtension;
using Waves.Core.Contracts;
using Waves.Core.GameContext;
using Waves.Core.Models;
using Waves.Core.Models.CoreApi;
using Waves.Core.Models.Enums;
using Waves.Core.Services;

namespace Project.Test;

/// <summary>
/// 验证多进程桌面状态快照同步时，进度事件按版本号去重及首帧旧终态过滤逻辑。
/// </summary>
[TestClass]
public class DesktopStateSyncTests
{
    private sealed class NoOpIoCircuitBreaker : IIoCircuitBreaker
    {
        public bool TryAcquire() => true;

        public void Release() { }
    }

    private sealed class TestKuroGameContext()
        : KuroGameContextBaseV2(
            new KuroGameApiConfig(),
            "TestContext",
            "测试上下文",
            new NoOpIoCircuitBreaker(),
            new GrayOpenService()
        )
    {
        public override bool IsBunle => false;
        public override bool SupportsPackageType => false;
        public override string GameContextNameKey => "TestContext";
        public override GameType GameType => GameType.Waves;
        public override Type ContextType => typeof(TestKuroGameContext);
    }

    private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 1000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            if (condition())
                return;
            await Task.Delay(20);
        }
    }

    [TestMethod]
    public async Task RuntimeTicksWithSameProgressVersionDoNotRetriggerProgress()
    {
        using var context = new TestKuroGameContext();
        await context.ProgressState.StartTrackingAsync(new GameEventPublisher());
        try
        {
            int progressEvents = 0;
            int runtimeEvents = 0;
            context.ProgressState.OnProgressChanged += _ => Interlocked.Increment(ref progressEvents);
            context.RuntimeStateChanged += (_, _) => Interlocked.Increment(ref runtimeEvents);

            var hostId = Guid.NewGuid();
            var noneArgs = new GameContextOutputArgs { Type = GameContextActionType.None };

            await context.ApplyDesktopStateAsync(
                new DesktopState(
                    new GameRuntimeState(true, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3)),
                    noneArgs,
                    null,
                    null,
                    ProgressVersion: 1
                ),
                hostId,
                isInitialSnapshot: false
            );

            await WaitForAsync(() => Volatile.Read(ref progressEvents) >= 1);
            Assert.AreEqual(1, Volatile.Read(ref runtimeEvents));
            Assert.AreEqual(1, Volatile.Read(ref progressEvents));

            // 模拟游戏运行期间每隔 3 秒推送一次新的游玩时长，但后台未产生新的进度事件（ProgressVersion 保持为 1）。
            foreach (var seconds in new[] { 6, 9, 12 })
            {
                await context.ApplyDesktopStateAsync(
                    new DesktopState(
                        new GameRuntimeState(
                            true,
                            TimeSpan.FromSeconds(seconds),
                            TimeSpan.FromSeconds(seconds)
                        ),
                        noneArgs,
                        null,
                        null,
                        ProgressVersion: 1
                    ),
                    hostId,
                    isInitialSnapshot: false
                );
            }

            await Task.Delay(150);
            Assert.AreEqual(4, Volatile.Read(ref runtimeEvents));
            Assert.AreEqual(1, Volatile.Read(ref progressEvents));

            // 当后台真正发出 GameExit 事件并递增版本号时，前端应正常收到一次新的进度通知。
            await context.ApplyDesktopStateAsync(
                new DesktopState(
                    new GameRuntimeState(false, TimeSpan.Zero, TimeSpan.FromSeconds(12)),
                    new GameContextOutputArgs { Type = GameContextActionType.GameExit },
                    null,
                    null,
                    ProgressVersion: 2
                ),
                hostId,
                isInitialSnapshot: false
            );

            await WaitForAsync(() => Volatile.Read(ref progressEvents) >= 2);
            Assert.AreEqual(5, Volatile.Read(ref runtimeEvents));
            Assert.AreEqual(2, Volatile.Read(ref progressEvents));
        }
        finally
        {
            await context.ProgressState.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task InitialSnapshotSkipsStaleTerminalProgressButAppliesActiveProgress()
    {
        var staleTypes = new[]
        {
            GameContextActionType.None,
            GameContextActionType.GameExit,
            GameContextActionType.TipMessage,
        };

        foreach (var staleType in staleTypes)
        {
            using var context = new TestKuroGameContext();
            await context.ProgressState.StartTrackingAsync(new GameEventPublisher());
            try
            {
                int progressEvents = 0;
                context.ProgressState.OnProgressChanged += _ => Interlocked.Increment(ref progressEvents);

                await context.ApplyDesktopStateAsync(
                    new DesktopState(
                        new GameRuntimeState(false, TimeSpan.Zero, TimeSpan.Zero),
                        new GameContextOutputArgs { Type = staleType },
                        null,
                        null,
                        ProgressVersion: 5
                    ),
                    Guid.NewGuid(),
                    isInitialSnapshot: true
                );

                await Task.Delay(150);
                Assert.AreEqual(
                    0,
                    Volatile.Read(ref progressEvents),
                    $"首次快照不应重放旧事件：{staleType}"
                );
            }
            finally
            {
                await context.ProgressState.DisposeAsync();
            }
        }

        using var activeContext = new TestKuroGameContext();
        await activeContext.ProgressState.StartTrackingAsync(new GameEventPublisher());
        try
        {
            int progressEvents = 0;
            activeContext.ProgressState.OnProgressChanged += _ =>
                Interlocked.Increment(ref progressEvents);

            await activeContext.ApplyDesktopStateAsync(
                new DesktopState(
                    new GameRuntimeState(false, TimeSpan.Zero, TimeSpan.Zero),
                    new GameContextOutputArgs
                    {
                        Type = GameContextActionType.Download,
                        IsAction = true,
                    },
                    null,
                    null,
                    ProgressVersion: 5
                ),
                Guid.NewGuid(),
                isInitialSnapshot: true
            );

            await WaitForAsync(() => Volatile.Read(ref progressEvents) >= 1);
            Assert.AreEqual(1, Volatile.Read(ref progressEvents));
        }
        finally
        {
            await activeContext.ProgressState.DisposeAsync();
        }
    }

    [TestMethod]
    public void DesktopStateSourceGenRoundTripPreservesProgressVersion()
    {
        var original = new DesktopState(
            new GameRuntimeState(true, TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(2)),
            new GameContextOutputArgs { Type = GameContextActionType.None },
            new TransferState(true, false, false),
            null,
            ProgressVersion: 42
        );

        var bytes = JsonSerializer.SerializeToUtf8Bytes(original, DesktopJson.Default.DesktopState);
        var restored = JsonSerializer.Deserialize(bytes, DesktopJson.Default.DesktopState);

        Assert.IsNotNull(restored);
        Assert.AreEqual(original.ProgressVersion, restored.ProgressVersion);
        Assert.AreEqual(original.Runtime, restored.Runtime);
        Assert.AreEqual(original.Download, restored.Download);
        Assert.IsNull(restored.Preload);
    }
}
