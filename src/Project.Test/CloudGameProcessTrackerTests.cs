using Microsoft.Extensions.DependencyInjection;
using Waves.Core;
using Waves.Core.Common;
using Waves.Core.Contracts.CloudGame;
using Waves.Core.GameContext;
using Waves.Core.Models.CloudGame;
using Waves.Core.Models.Enums;
using Waves.Core.Services;
using Waves.Core.Services.CloudGameServices;

namespace Project.Test;

[TestClass]
public class CloudGameProcessTrackerTests
{
    [TestMethod]
    public async Task HandleEventAsync_NewerTimestamp_UpdatesState()
    {
        var tracker = new CloudGameProcessTracker();
        var t1 = new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc);
        var t2 = t1.AddSeconds(5);

        await tracker.HandleEventAsync(new CloudMessageArgs(CloudCoreType.QueueUp, t1)
        {
            Message = "first",
            IsQueue = true,
            QueueQty = 42,
            CurrentRegion = "华东",
        });

        await tracker.HandleEventAsync(new CloudMessageArgs(CloudCoreType.QueueUp, t2)
        {
            Message = "second",
            IsQueue = true,
            QueueQty = 12,
            CurrentRegion = "华南",
        });

        Assert.AreEqual("second", tracker.Message);
        Assert.AreEqual(12, tracker.QueueQty);
        Assert.IsTrue(tracker.IsQueue);
        Assert.AreEqual(CloudCoreType.QueueUp, tracker.CoreType);
        Assert.AreEqual("华南", tracker.CurrentRegion);
    }

    [TestMethod]
    public async Task HandleEventAsync_OlderTimestamp_DoesNotOverwriteNewerState()
    {
        var tracker = new CloudGameProcessTracker();
        var newer = new DateTime(2027, 1, 2, 12, 0, 10, DateTimeKind.Utc);
        var older = newer.AddSeconds(-8);

        await tracker.HandleEventAsync(new CloudMessageArgs(CloudCoreType.QueueUp, newer)
        {
            Message = "latest",
            IsQueue = true,
            QueueQty = 3,
            CurrentRegion = "华北",
        });

        await tracker.HandleEventAsync(new CloudMessageArgs(CloudCoreType.QueueUp, older)
        {
            Message = "stale",
            IsQueue = false,
            QueueQty = 999,
            CurrentRegion = "旧区",
        });

        Assert.AreEqual("latest", tracker.Message);
        Assert.AreEqual(3, tracker.QueueQty);
        Assert.IsTrue(tracker.IsQueue);
        Assert.AreEqual("华北", tracker.CurrentRegion);
    }

    [TestMethod]
    public async Task HandleEventAsync_NullArgs_DoesNotThrowOrMutate()
    {
        var tracker = new CloudGameProcessTracker();
        await tracker.HandleEventAsync(null!);

        Assert.AreEqual(string.Empty, tracker.Message);
        Assert.IsFalse(tracker.IsQueue);
        Assert.AreEqual(0, tracker.QueueQty);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task KuroCloudGameContext_ExposesTrackerBeforeInit_AndPreservesInstanceAcrossInit()
    {
        var directory = Directory.CreateTempSubdirectory("haiyu-cloud-tracker-test-");
        var previousGamePath = GameContextFactory.GameBassPath;
        try
        {
            GameContextFactory.GameBassPath = directory.FullName;
            await using var services = new ServiceCollection()
                .AddGameContext()
                .AddSingleton(new CloudConfigManager(directory.FullName))
                .AddSingleton<IWavesCloudGameService, WavesCloudGameService>()
                .BuildServiceProvider();

            var context = services.GetRequiredKeyedService<IKuroCloudGameContext>(
                nameof(KuroCloudGameContext)
            );
            var initialTracker = context.CloudGameProcessTracker;
            Assert.IsNotNull(initialTracker);

            try
            {
                await context.InitAsync();
                Assert.AreSame(initialTracker, context.CloudGameProcessTracker);
            }
            finally
            {
                await context.CloudGameProcessTracker.DisposeAsync();
            }
        }
        finally
        {
            GameContextFactory.GameBassPath = previousGamePath;
            directory.Delete(recursive: true);
        }
    }
}
