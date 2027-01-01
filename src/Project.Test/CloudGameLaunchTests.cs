using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Waves.Api.Models.CloudGame;
using Waves.Core;
using Waves.Core.Common;
using Waves.Core.Contracts;
using Waves.Core.Contracts.CloudGame;
using Waves.Core.GameContext;
using Waves.Core.Models;
using Waves.Core.Models.CloudGame;
using Waves.Core.Models.Enums;
using Waves.Core.Services;
using Waves.Core.Services.CloudGameServices;

namespace Project.Test;

[TestClass]
public sealed class CloudGameLaunchTests
{
    [TestMethod]
    [DoNotParallelize]
    public async Task AutoSelectionDefaultsOnAndRemembersAnExplicitOptOut()
    {
        var directory = Directory.CreateTempSubdirectory("haiyu-cloud-test-");
        var previousGamePath = GameContextFactory.GameBassPath;
        try
        {
            GameContextFactory.GameBassPath = directory.FullName;
            var config = new GameLocalConfig(
                Path.Combine(directory.FullName, "WavesCloudConfig", "Settings.bat")
            );
            Assert.IsTrue(await config.SaveConfigAsync(CloudGameLocalSettingName.Fps, "60"));

            await using var services = new ServiceCollection()
                .AddGameContext()
                .AddSingleton(new CloudConfigManager(directory.FullName))
                .AddSingleton<IWavesCloudGameService, WavesCloudGameService>()
                .BuildServiceProvider();
            var context = services.GetRequiredKeyedService<IKuroCloudGameContext>(
                nameof(KuroCloudGameContext)
            );
            try
            {
                await context.InitAsync();
                Assert.IsTrue(context.AutoSelectLowestLatencyNode);

                Assert.IsTrue(await context.SetAutoSelectLowestLatencyNodeAsync(false));
                await context.InitAsync();

                Assert.IsFalse(context.AutoSelectLowestLatencyNode);
                Assert.AreEqual(
                    "60",
                    await context.GameLocalConfig.GetConfigAsync(CloudGameLocalSettingName.Fps)
                );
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

    [TestMethod]
    public void StartTargetsTheFastestMeasuredNodeThatTheServerOffered()
    {
        CloudGameNode[] regions =
        [
            new() { RegionName = "Empty", NodeList = [] },
            new() { RegionName = "Unmeasured", NodeList = [new() { NodeId = "unknown" }] },
            new()
            {
                RegionName = "A",
                NodeList =
                [
                    new() { NodeId = "a-1", Delay = 1 },
                    new() { NodeId = "a-2", Delay = 120 },
                ],
            },
            new() { RegionName = "B", NodeList = [new() { NodeId = "b-1", Delay = 10 }] },
        ];
        var measurements = new Dictionary<string, int>
        {
            ["a-1"] = 90,
            ["a-2"] = 18,
            ["b-1"] = 25,
            ["not-offered"] = 2,
        };

        var selection = LauncheNodeConfig.SelectFastest(regions, measurements);

        Assert.IsNotNull(selection?.SelectNode);
        Assert.AreEqual("A", selection.SelectNode.RegionName);
        Assert.AreEqual("a-2", selection.SelectNode.NodeList.Single().NodeId);
        Assert.AreEqual(18, selection.SelectNode.Delay);
        CollectionAssert.AreEqual(
            new[] { "A", "B" },
            selection.Nodes.Select(node => node.RegionName).ToArray()
        );
    }

    [TestMethod]
    public void StartHasNoTargetWhenAllOfferedNodesFailedToMeasure()
    {
        CloudGameNode[] regions =
        [
            new() { NodeList = [] },
            new() { NodeList = [new() { NodeId = "unknown" }, new() { NodeId = "timed-out" }] },
        ];

        var selection = LauncheNodeConfig.SelectFastest(
            regions,
            new Dictionary<string, int> { ["timed-out"] = -1, ["not-offered"] = 5 }
        );

        Assert.IsNull(selection);
    }

    [TestMethod]
    public void DesktopJsonRoundTripsCloudStartAndOpeningWebWithFullStreamSession()
    {
        var node = new CloudGameNode
        {
            RegionName = "华东",
            RegionDelay = 12,
            RegionScore = 99,
            RegionState = 1,
            FastWaiting = 0,
            SlowWaiting = 5,
            NodeList = [new NodeList { NodeId = "node-sh-1", Delay = 12 }],
        };
        var session = new CloudGameLoginSession
        {
            OrginData = new CloudGameLoginData
            {
                Username = "test_user",
                Sdkuserid = "sdk-1",
                Id = 1001,
                LoginType = 1,
                Code = "code-1",
                IdStat = 1,
                Age = 22,
                Cuid = "cuid-1",
                ShowPaw = false,
                BindDevStat = 1,
                AutoToken = "auto-1",
                AutoTokenStatus = true,
                FirstLgn = 0,
                PhoneCheck = 1,
                Phone = "13800000000",
                PhoneToken = "phone-tok-1",
                LoginDid = "did-1",
            },
            PhoneToken = new PhoneTokenData
            {
                Username = "test_user",
                Sdkuserid = "sdk-1",
                Id = 1001,
                LoginType = 1,
                Code = "code-2",
                IdStat = 1,
                Age = 22,
                Cuid = "cuid-1",
                ShowPaw = false,
                BindDevStat = 1,
                AutoToken = "auto-2",
                AutoTokenStatus = true,
                FirstLgn = 0,
                PhoneCheck = 1,
                Phone = "13800000000",
                PhoneToken = "phone-tok-2",
            },
            AccessData = new AccessData { AccessToken = "access-tok-1", ExpiresIn = 3600 },
            EndLoginData = new EndLoginData
            {
                Token = "cloud-tok-1",
                UniqueId = "uniq-1",
                WalletData = new WalletData
                {
                    FreeTimeInfo = new FreeTimeInfo { LeftSeconds = 600 },
                    PayTimeInfo = new PayTimeInfo { LeftSeconds = 1200 },
                    TimeCardInfo = new TimeCardInfo { ExpireTimeSeconds = 1800000000 },
                    ExperienceCardInfo = new ExperienceCardInfo { Day = 1, Hour = 2, Minute = 3, Second = 4 },
                    Coin = 88,
                },
                HsstsToken = new HsstsToken
                {
                    Ak = "ak-1",
                    Sk = "sk-1",
                    Token = "sts-tok-1",
                },
            },
            TraceId = "trace-123",
            SaveTime = new DateTime(2027, 1, 1, 12, 0, 0),
        };
        var options = new StreamQualityOptions(
            BitRate: 25000,
            BitRateMin: 10000,
            Fps: 60,
            Width: 1920,
            Height: 1080,
            CodecType: 18,
            StreamStrategy: "0",
            EnableImageEnhancement: true,
            DPI: 120,
            Type: CloudQualityType.Clarity
        );

        // 验证 CloudStart 源生成序列化与反序列化完整性。
        var start = new CloudStart(session, [node], node, options, (uint)CloudPayType.Pay);
        var startBytes = JsonSerializer.SerializeToUtf8Bytes(start, DesktopJson.Default.CloudStart);
        var restoredStart = JsonSerializer.Deserialize(startBytes, DesktopJson.Default.CloudStart);

        Assert.IsNotNull(restoredStart);
        Assert.AreEqual(session.OrginData.Username, restoredStart.Session.OrginData.Username);
        Assert.AreEqual(session.PhoneToken.Phone, restoredStart.Session.PhoneToken.Phone);
        Assert.AreEqual(session.AccessData.AccessToken, restoredStart.Session.AccessData.AccessToken);
        Assert.AreEqual(session.EndLoginData.Token, restoredStart.Session.EndLoginData.Token);
        Assert.AreEqual(session.EndLoginData.UniqueId, restoredStart.Session.EndLoginData.UniqueId);
        Assert.AreEqual(session.TraceId, restoredStart.Session.TraceId);
        Assert.AreEqual(node.RegionName, restoredStart.Node.RegionName);
        Assert.AreEqual(node.Delay, restoredStart.Node.Delay);
        Assert.AreEqual(options.Width, restoredStart.Options.Width);
        Assert.AreEqual(start.PayType, restoredStart.PayType);

        // 验证排队成功后发往前端的 OpeningWeb 完整串流会话往返。
        var launchOption = CloudGameDataHelper.BuildLaunchOption(session, options);
        var welinkParams = CloudGameDataHelper.CreateWebLinkParameters(
            options.DPI,
            options.Width,
            options.Height,
            options.BitRateMax,
            options.Fps,
            options.CodecType,
            "{}",
            [node],
            node
        );
        launchOption.IsComplete = true;
        launchOption.StreamOptions = new CloudGameStreamSession
        {
            TenantKey = CloudGameDataHelper.WelinkTenantKey,
            ProviderType = 1,
            ScriptUrl = CloudGameMethod.WelinkScriptUrl,
            GameId = CloudGameDataHelper.WelinkGameId,
            StartParameters = welinkParams,
            RegionName = node.RegionName,
            DispatchMessage = "dispatch-msg-1",
            TencentUserKey = "t-user-1",
            TencentDeviceId = "t-dev-1",
            TencentAllocRespJson = "{\"ok\":true}",
            TencentToken = "t-tok-1",
            SessionKey = "1-",
        };
        var openingMsg = new CloudMessageArgs(CloudCoreType.OpeningWeb)
        {
            QueueResult = launchOption,
        };
        var msgBytes = JsonSerializer.SerializeToUtf8Bytes(
            openingMsg,
            DesktopJson.Default.CloudMessageArgs
        );
        var restoredMsg = JsonSerializer.Deserialize(msgBytes, DesktopJson.Default.CloudMessageArgs);

        Assert.IsNotNull(restoredMsg);
        Assert.AreEqual(CloudCoreType.OpeningWeb, restoredMsg.Type);
        Assert.IsNotNull(restoredMsg.QueueResult);
        Assert.IsTrue(restoredMsg.QueueResult.IsComplete);
        Assert.IsNotNull(restoredMsg.QueueResult.StreamOptions);
        Assert.IsNotNull(restoredMsg.QueueResult.StreamOptions.StartParameters);
        Assert.AreEqual(
            node.RegionName,
            restoredMsg.QueueResult.StreamOptions.StartParameters.Node.RegionName
        );
        Assert.AreEqual("dispatch-msg-1", restoredMsg.QueueResult.StreamOptions.DispatchMessage);
        Assert.AreEqual("cloud-tok-1", restoredMsg.QueueResult.Cookies["token"]);
        Assert.AreEqual("cloud-tok-1", restoredMsg.QueueResult.StorageItems["token"]);
    }

    [TestMethod]
    public async Task CloudGameProcessTrackerPreservesMessageAndOpeningWeb()
    {
        var tracker = new CloudGameProcessTracker();

        await tracker.HandleEventAsync(
            new CloudMessageArgs(CloudCoreType.QueueUp)
            {
                IsQueue = true,
                QueueQty = 10,
                QueueTime = 30,
                CurrentRegion = "华东",
            }
        );
        Assert.AreEqual(CloudCoreType.QueueUp, tracker.CoreType);
        Assert.IsTrue(tracker.IsQueue);

        await Task.Delay(15);
        await tracker.HandleEventAsync(
            new CloudMessageArgs(CloudCoreType.Message)
            {
                Message = "排队异常，请重试",
            }
        );
        Assert.AreEqual(CloudCoreType.Message, tracker.CoreType);
        Assert.AreEqual("排队异常，请重试", tracker.Message);

        await Task.Delay(15);
        var launchOption = new BrowserSessionLaunchOptions { IsComplete = true };
        await tracker.HandleEventAsync(
            new CloudMessageArgs(CloudCoreType.OpeningWeb)
            {
                QueueResult = launchOption,
            }
        );
        Assert.AreEqual(CloudCoreType.OpeningWeb, tracker.CoreType);
        Assert.IsNotNull(tracker.QueueResult);
        Assert.IsTrue(tracker.QueueResult.IsComplete);
    }
}
