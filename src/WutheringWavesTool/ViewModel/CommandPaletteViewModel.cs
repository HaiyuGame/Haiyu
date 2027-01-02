using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Messages;
using Haiyu.DynamicIsland.ViewModels;
using Haiyu.DynamicIsland.Views.ServerSelect.Services;
using Haiyu.Models;
using Haiyu.ViewModel.GameViewModels;
using Haiyu.ViewModel.GameViewModels.GameContexts;
using Waves.Api.Models;
using Waves.Core.Helpers;
using Waves.Core.Models.Enums;
using Waves.Settings;
using Windows.ApplicationModel.DataTransfer;

namespace Haiyu.ViewModel;

/// <summary>
/// 全局快捷指令面板（Ctrl+K）ViewModel：提供零延迟同步指令索引、后台任务增量补充与 MRU 排序。
/// </summary>
public sealed partial class CommandPaletteViewModel : ObservableObject
{
    private const int MaxRecentItems = 6;
    private const string AllCategory = "全部";

    private readonly List<CommandPaletteItem> _allItems = new();
    private readonly List<string> _recentIds = new();
    private ShellViewModel? _shell;
    private CancellationTokenSource? _loadTasksCts;
    private bool _suppressFilter;

    public string[] Categories { get; } = [AllCategory, "导航", "游戏", "音乐", "工具", "系统"];

    public ObservableCollection<CommandPaletteItem> FilteredItems { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OverlayVisibility))]
    public partial bool IsOpen { get; set; }

    public Visibility OverlayVisibility => IsOpen ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClearQueryVisibility))]
    public partial string SearchQuery { get; set; } = string.Empty;

    public Visibility ClearQueryVisibility =>
        string.IsNullOrEmpty(SearchQuery) ? Visibility.Collapsed : Visibility.Visible;

    [ObservableProperty]
    public partial string SelectedCategory { get; set; } = AllCategory;

    [ObservableProperty]
    public partial int SelectedIndex { get; set; } = -1;

    [ObservableProperty]
    public partial string ResultCountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility EmptyVisibility { get; set; } = Visibility.Collapsed;

    public void Toggle(ShellViewModel shell)
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open(shell);
        }
    }

    public void Open(ShellViewModel shell)
    {
        _shell = shell;
        _loadTasksCts?.Cancel();
        _loadTasksCts?.Dispose();
        _loadTasksCts = new CancellationTokenSource();

        _suppressFilter = true;
        try
        {
            SearchQuery = string.Empty;
            SelectedCategory = AllCategory;
        }
        finally
        {
            _suppressFilter = false;
        }

        BuildCatalog(shell);
        ApplyFilter();
        IsOpen = true;
        _ = AppendScheduledTasksAsync(shell, _loadTasksCts.Token);
    }

    public void Close()
    {
        _loadTasksCts?.Cancel();
        _loadTasksCts?.Dispose();
        _loadTasksCts = null;
        if (IsOpen)
        {
            IsOpen = false;
        }
    }

    [RelayCommand]
    private void ClearQuery()
    {
        SearchQuery = string.Empty;
    }

    public void SelectCategory(string category)
    {
        if (!string.IsNullOrWhiteSpace(category))
        {
            SelectedCategory = category;
        }
    }

    public void MoveSelection(int delta)
    {
        if (FilteredItems.Count == 0)
        {
            SelectedIndex = -1;
            return;
        }

        int current = SelectedIndex < 0 ? 0 : SelectedIndex;
        int next = (current + delta + FilteredItems.Count) % FilteredItems.Count;
        SelectedIndex = next;
    }

    public Task ExecuteSelectedAsync()
    {
        if (SelectedIndex >= 0 && SelectedIndex < FilteredItems.Count)
        {
            return ExecuteItemAsync(FilteredItems[SelectedIndex]);
        }

        if (FilteredItems.Count > 0)
        {
            return ExecuteItemAsync(FilteredItems[0]);
        }

        return Task.CompletedTask;
    }

    public async Task ExecuteItemAsync(CommandPaletteItem? item)
    {
        if (item is null)
        {
            return;
        }

        RecordRecent(item.Id);
        Close();
        try
        {
            await item.ExecuteAsync();
        }
        catch (Exception ex)
        {
            _shell?.SystemEventPublisher.Publish(
                new SystemMessagerModel
                {
                    Title = "快捷指令",
                    Message = $"执行失败：{ex.Message}",
                    Level = SystemMessageLevel.Error,
                    Delay = 4,
                }
            );
        }
    }

    partial void OnSearchQueryChanged(string value)
    {
        if (!_suppressFilter)
        {
            ApplyFilter();
        }
    }

    partial void OnSelectedCategoryChanged(string value)
    {
        if (!_suppressFilter)
        {
            ApplyFilter();
        }
    }

    private void RecordRecent(string id)
    {
        _recentIds.Remove(id);
        _recentIds.Insert(0, id);
        while (_recentIds.Count > MaxRecentItems)
        {
            _recentIds.RemoveAt(_recentIds.Count - 1);
        }
    }

    private void ApplyFilter()
    {
        string category = string.IsNullOrWhiteSpace(SelectedCategory) ? AllCategory : SelectedCategory;
        bool allCategories = string.Equals(category, AllCategory, StringComparison.Ordinal);
        bool hasQuery = !string.IsNullOrWhiteSpace(SearchQuery);

        var ranked = new List<(CommandPaletteItem Item, int Score, int RecentRank)>(_allItems.Count);
        foreach (var item in _allItems)
        {
            if (!allCategories && !string.Equals(item.Category, category, StringComparison.Ordinal))
            {
                continue;
            }

            var match = CommandPaletteMatcher.Match(SearchQuery, item.Title, item.Subtitle, item.Keywords);
            if (!match.IsMatch)
            {
                continue;
            }

            int recentIndex = _recentIds.IndexOf(item.Id);
            int recentRank = recentIndex >= 0 ? recentIndex : int.MaxValue;
            ranked.Add((item, match.Score, recentRank));
        }

        IEnumerable<(CommandPaletteItem Item, int Score, int RecentRank)> ordered = hasQuery
            ? ranked
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Item.Priority)
                .ThenBy(x => x.RecentRank)
            : ranked
                .OrderBy(x => x.RecentRank)
                .ThenBy(x => x.Item.Priority)
                .ThenBy(x => x.Item.Category, StringComparer.Ordinal);

        FilteredItems.Clear();
        foreach (var entry in ordered)
        {
            FilteredItems.Add(entry.Item);
        }

        SelectedIndex = FilteredItems.Count > 0 ? 0 : -1;
        EmptyVisibility = FilteredItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ResultCountText = $"{FilteredItems.Count} 条指令";
    }

    private void BuildCatalog(ShellViewModel shell)
    {
        _allItems.Clear();
        var nav = shell.WindowManager.Shell.NavigationService;
        var themeService = Instance.Host.Services.GetRequiredService<IThemeService>();
        var musicSettings = Instance.Host.Services.GetRequiredService<MusicPlayerSettings>();

        // 导航
        Add("nav.home", "首页", "数据面板、活动日历与角色卡片", "导航", "\uEA8A", "home shouye dashboard 首页", 10, () =>
        {
            nav.NavigationTo<HomeViewModel>(null, new DrillInNavigationTransitionInfo());
            return Task.CompletedTask;
        });
        Add("nav.waves", "鸣潮 V2", "本地鸣潮客户端管理与启动", "导航", "\uE7FC", "waves mingchao wuwa 鸣潮", 11, () =>
        {
            nav.NavigationTo<WavesV2GameContextViewModel>(null, new DrillInNavigationTransitionInfo());
            return Task.CompletedTask;
        });
        Add("nav.cloud", "云鸣潮", "云游戏余额、节点与串流启动", "导航", "\uE753", "cloud yunmingchao 云鸣潮", 12, () =>
        {
            nav.NavigationTo<WavesCloudGameViewModel>(null, new DrillInNavigationTransitionInfo());
            return Task.CompletedTask;
        });
        Add("nav.punish", "战双 V2", "本地战双帕弥什客户端管理与启动", "导航", "\uE7FC", "punish zhanshuang pgr 战双", 13, () =>
        {
            nav.NavigationTo<PunishV2GameContextViewModel>(null, new DrillInNavigationTransitionInfo());
            return Task.CompletedTask;
        });
        Add("nav.toolkit", "工具箱", "Token 抓取、监控、日志解密与定时任务", "导航", "\uE90F", "toolkit gongju 工具箱", 14, () =>
        {
            nav.NavigationTo<ToolkitViewModel>(null, new DrillInNavigationTransitionInfo());
            return Task.CompletedTask;
        });
        Add("nav.settings", "应用设置", "外观主题、壁纸、代理与存储设置", "导航", "\uE713", "settings shezhi 设置", 15, () =>
        {
            shell.OpenSettingCommand.Execute(null);
            return Task.CompletedTask;
        });

        // 7 个游戏区服快速切换
        foreach (var server in ServerSelectService.GetWavesV2Games)
        {
            var target = server;
            Add(
                $"game.waves.{target.Key}",
                $"切换至鸣潮 · {target.Display}",
                "跳转到鸣潮 V2 并选中对应区服",
                "游戏",
                "\uE8AB",
                $"waves mingchao {target.Display} {target.Tag} {target.Key} 鸣潮 切换区服",
                20,
                () =>
                {
                    WeakReferenceMessenger.Default.Send(
                        new NavigateToGameTaskMessage(GameType.Waves, target.Key)
                    );
                    return Task.CompletedTask;
                }
            );
        }

        foreach (var server in ServerSelectService.GetPunishV2Games)
        {
            var target = server;
            Add(
                $"game.punish.{target.Key}",
                $"切换至战双 · {target.Display}",
                "跳转到战双 V2 并选中对应区服",
                "游戏",
                "\uE8AB",
                $"punish zhanshuang pgr {target.Display} {target.Tag} {target.Key} 战双 切换区服",
                21,
                () =>
                {
                    WeakReferenceMessenger.Default.Send(
                        new NavigateToGameTaskMessage(GameType.Punish, target.Key)
                    );
                    return Task.CompletedTask;
                }
            );
        }

        // 音乐控制
        Add("music.open", "打开灵动岛音乐", "展开鸣潮 / 战双原声播放器", "音乐", "\uE8D6", "music player yinye 音乐", 30, () =>
        {
            shell.DynamicIsland.OpenMusicCapsuleCommand.Execute(null);
            return Task.CompletedTask;
        });
        Add("music.toggle", "播放 / 暂停音乐", "切换灵动岛当前音乐播放状态", "音乐", "\uE768", "play pause bofang zanting 播放 暂停 音乐", 31, async () =>
        {
            var capsule = shell.DynamicIsland.Service.Acquire<MusicIslandItemViewModel>("music");
            if (capsule is null)
                return;
            if (capsule.PlayerService.IsPlaying)
                await capsule.PlayerService.PauseTask();
            else
                await capsule.PlayerService.PlayTask();
        });
        Add("music.next", "下一首", "切换至下一首曲目", "音乐", "\uE893", "next xiayishou 下一首 音乐", 32, async () =>
        {
            var capsule = shell.DynamicIsland.Service.GetLoaded<MusicIslandItemViewModel>("music");
            if (capsule is not null)
                await capsule.PlayerService.NextAsync();
        });
        Add("music.prev", "上一首", "切换至上一首曲目", "音乐", "\uE892", "prev previous shangyishou 上一首 音乐", 33, async () =>
        {
            var capsule = shell.DynamicIsland.Service.GetLoaded<MusicIslandItemViewModel>("music");
            if (capsule is not null)
                await capsule.PlayerService.PreviousAsync();
        });
        Add("music.copy", "复制当前播放曲目信息", "将曲名、作曲与来源复制到剪贴板", "音乐", "\uE8C8", "copy track song music fuzhi 复制 曲目 音乐", 34, () =>
        {
            var capsule = shell.DynamicIsland.Service.GetLoaded<MusicIslandItemViewModel>("music");
            if (capsule is null)
            {
                shell.SystemEventPublisher.Publish(new SystemMessagerModel
                {
                    Title = "灵动岛音乐",
                    Message = "当前未加载音乐胶囊",
                    Level = SystemMessageLevel.Info,
                    Delay = 3,
                });
                return Task.CompletedTask;
            }
            capsule.CopyCurrentTrackCommand.Execute(null);
            shell.SystemEventPublisher.Publish(new SystemMessagerModel
            {
                Title = "灵动岛音乐",
                Message = "已复制当前曲目信息",
                Level = SystemMessageLevel.Success,
                Delay = 3,
            });
            return Task.CompletedTask;
        });
        Add("music.autopause", "切换游戏启动自动暂停音乐", "启动游戏时自动暂停灵动岛音乐，退出后恢复", "音乐", "\uE74F", "auto pause ducking 音乐 自动暂停 游戏", 34, async () =>
        {
            bool current = await musicSettings.GetAutoPauseOnGameLaunchAsync();
            bool next = !current;
            await musicSettings.SetAutoPauseOnGameLaunchAsync(next);
            var capsule = shell.DynamicIsland.Service.GetLoaded<MusicIslandItemViewModel>("music");
            if (capsule is not null)
            {
                capsule.PlayerService.AutoPauseOnGameLaunch = next;
            }
            shell.SystemEventPublisher.Publish(
                new SystemMessagerModel
                {
                    Title = "灵动岛音乐",
                    Message = next ? "已开启游戏启动自动暂停音乐" : "已关闭游戏启动自动暂停音乐",
                    Level = SystemMessageLevel.Info,
                    Delay = 3,
                }
            );
        });
        Add("music.timer.15", "音乐睡眠定时 · 15 分钟", "15 分钟后自动暂停灵动岛音乐", "音乐", "\uE916", "sleep timer 15 定时 睡眠 暂停", 35, () =>
        {
            var capsule = shell.DynamicIsland.Service.Acquire<MusicIslandItemViewModel>("music");
            capsule?.PlayerService.SetSleepTimer(TimeSpan.FromMinutes(15));
            shell.SystemEventPublisher.Publish(new SystemMessagerModel
            {
                Title = "睡眠定时",
                Message = "已设置 15 分钟后自动暂停音乐",
                Level = SystemMessageLevel.Info,
                Delay = 3,
            });
            return Task.CompletedTask;
        });
        Add("music.timer.30", "音乐睡眠定时 · 30 分钟", "30 分钟后自动暂停灵动岛音乐", "音乐", "\uE916", "sleep timer 30 定时 睡眠 暂停", 36, () =>
        {
            var capsule = shell.DynamicIsland.Service.Acquire<MusicIslandItemViewModel>("music");
            capsule?.PlayerService.SetSleepTimer(TimeSpan.FromMinutes(30));
            shell.SystemEventPublisher.Publish(new SystemMessagerModel
            {
                Title = "睡眠定时",
                Message = "已设置 30 分钟后自动暂停音乐",
                Level = SystemMessageLevel.Info,
                Delay = 3,
            });
            return Task.CompletedTask;
        });
        Add("music.timer.60", "音乐睡眠定时 · 60 分钟", "60 分钟后自动暂停灵动岛音乐", "音乐", "\uE916", "sleep timer 60 定时 睡眠 暂停", 37, () =>
        {
            var capsule = shell.DynamicIsland.Service.Acquire<MusicIslandItemViewModel>("music");
            capsule?.PlayerService.SetSleepTimer(TimeSpan.FromMinutes(60));
            shell.SystemEventPublisher.Publish(new SystemMessagerModel
            {
                Title = "睡眠定时",
                Message = "已设置 60 分钟后自动暂停音乐",
                Level = SystemMessageLevel.Info,
                Delay = 3,
            });
            return Task.CompletedTask;
        });
        Add("music.timer.track", "音乐睡眠定时 · 播完本曲", "当前曲目播放结束后自动暂停", "音乐", "\uE916", "sleep timer track 播完 定时 睡眠", 38, () =>
        {
            var capsule = shell.DynamicIsland.Service.Acquire<MusicIslandItemViewModel>("music");
            capsule?.PlayerService.SetStopAfterCurrentTrack(true);
            shell.SystemEventPublisher.Publish(new SystemMessagerModel
            {
                Title = "睡眠定时",
                Message = "已设为播完当前曲目后自动暂停",
                Level = SystemMessageLevel.Info,
                Delay = 3,
            });
            return Task.CompletedTask;
        });
        Add("music.timer.cancel", "取消音乐睡眠定时", "清除当前已设置的睡眠倒计时或播完暂停", "音乐", "\uE916", "sleep timer cancel off 取消 关闭 定时", 39, () =>
        {
            var capsule = shell.DynamicIsland.Service.GetLoaded<MusicIslandItemViewModel>("music");
            capsule?.PlayerService.CancelSleepTimer();
            shell.SystemEventPublisher.Publish(new SystemMessagerModel
            {
                Title = "睡眠定时",
                Message = "已取消音乐睡眠定时",
                Level = SystemMessageLevel.Info,
                Delay = 3,
            });
            return Task.CompletedTask;
        });

        // 工具
        Add("tool.monitor", "打开 / 切换性能监控", "显示游戏帧率与硬件资源监控悬浮窗", "工具", "\uE977", "monitor fps 监控 帧率", 40, () =>
        {
            shell.ViewFactorys.ShowMonitorToolWindow();
            return Task.CompletedTask;
        });
        Add("tool.memory", "内存清理工具", "打开系统内存释放对话框", "工具", "\uE83D", "memory clean ram 内存 清理", 41, async () =>
        {
            await shell.WindowManager.Shell.DialogManager.ShowClearMemoryAsync();
        });
        Add("tool.record", "抽卡记录分析", "打开鸣潮唤取记录管理与统计窗口", "工具", "\uF272", "gacha record chouka 抽卡 记录", 42, () =>
        {
            shell.ViewFactorys.ShowWavesRecordManagerWindow();
            return Task.CompletedTask;
        });
        Add("tool.token", "库街区 Token 读取", "通过 ADB / CDP 获取登录凭证", "工具", "\uE72E", "token adb cdp 库街区", 43, () =>
        {
            shell.ViewFactorys.ShowAutoKruoTokenWindow();
            return Task.CompletedTask;
        });
        Add("tool.account", "本地账号管理", "管理与切换本地游戏账号", "工具", "\uEC7A", "account local zhanghao 账号", 44, async () =>
        {
            await shell.ShowOpenLocalUserCommand.ExecuteAsync(null);
        });
        Add("tool.qrlogin", "扫码登录游戏", "截取游戏窗口二维码并确认登录", "工具", "\uED14", "qr scan login saoma 扫码 登录 二维码", 45, async () =>
        {
            await shell.WindowManager.Shell.DialogManager.GetQRLoginResultAsync();
        });
        Add("tool.cloudaccount", "云鸣潮账号管理", "查看与切换云鸣潮登录账号", "工具", "\uE77B", "cloud account yunmingchao 云鸣潮 账号", 46, async () =>
        {
            await shell.WindowManager.Shell.DialogManager.ShowCloudUserManagerDialogAsync();
        });
        Add("tool.webview", "WebView 运行时管理", "管理与切换内置 WebView2 固定版本运行时", "工具", "\uE774", "webview runtime edge 运行时 浏览器", 47, async () =>
        {
            await shell.WindowManager.Shell.DialogManager.ShowWebViewCabManangerAsync();
        });

        // 系统
        Add("sys.refresh", "刷新当前页面", "重新拉取当前视图数据", "系统", "\uE72C", "refresh shuaxin 刷新", 50, () =>
        {
            shell.RefreshCurrentPageCommand.Execute(null);
            return Task.CompletedTask;
        });
        Add("sys.guide", "打开当前页面指引", "启动本页聚光灯操作指引", "系统", "\uE897", "guide help zhiyin 指引 帮助", 51, () =>
        {
            shell.Guide.ToggleCurrentScopeGuideCommand.Execute(null);
            return Task.CompletedTask;
        }, "F1");
        Add("sys.gc", "立即执行前后台 GC 回收", "释放主窗口与 DesktopLife 后台托管堆", "系统", "\uE74D", "gc collect memory 回收 垃圾回收", 52, async () =>
        {
            await shell.RuntimeStatus.CollectCommand.ExecuteAsync(null);
            shell.SystemEventPublisher.Publish(
                new SystemMessagerModel
                {
                    Title = "运行状态",
                    Message = "已完成前后台内存回收",
                    Level = SystemMessageLevel.Success,
                    Delay = 3,
                }
            );
        });
        Add("sys.theme.light", "切换浅色主题", "立即应用浅色外观", "系统", "\uE706", "theme light 主题 浅色", 53, async () =>
        {
            themeService.SetTheme(ElementTheme.Light);
            await shell.WindowManager.AppSettings.SetElementThemeAsync("Light");
        });
        Add("sys.theme.dark", "切换深色主题", "立即应用深色外观", "系统", "\uE708", "theme dark 主题 深色", 54, async () =>
        {
            themeService.SetTheme(ElementTheme.Dark);
            await shell.WindowManager.AppSettings.SetElementThemeAsync("Dark");
        });
        Add("sys.theme.default", "主题跟随系统", "根据 Windows 系统外观自动切换", "系统", "\uE793", "theme system default 主题 系统", 55, async () =>
        {
            themeService.SetTheme(ElementTheme.Default);
            await shell.WindowManager.AppSettings.SetElementThemeAsync("Default");
        });
        Add("sys.hide", "隐藏主窗口到托盘", "保持 DesktopLife 后台进程继续运行", "系统", "\uE921", "hide tray minimize 隐藏 托盘", 56, () =>
        {
            shell.AppContext.WindowManager.Shell.Hide();
            return Task.CompletedTask;
        });
        Add("sys.shutdown", "退出整个 Haiyu", "同时关闭主窗口与 DesktopLife 后台守护", "系统", "\uE7E8", "exit quit shutdown 退出 关闭", 57, () =>
            DesktopPages.ShutdownAllAsync()
        );
        Add("sys.notifications", "查看最近通知记录", "在灵动岛中回看最近的通知消息", "系统", "\uEA8F", "notification history xiaoxi 通知 消息 历史 记录", 58, () =>
        {
            if (!shell.DynamicIsland.OpenNotificationHistory())
            {
                shell.SystemEventPublisher.Publish(
                    new SystemMessagerModel
                    {
                        Title = "消息历史",
                        Message = "暂无历史通知记录",
                        Level = SystemMessageLevel.Info,
                        Delay = 3,
                    }
                );
            }
            return Task.CompletedTask;
        });
        Add("sys.diagnostic", "复制系统诊断报告", "收集环境、后台状态与缓存占用并自动脱敏", "系统", "\uE9D9", "diagnostic report zhenduan 诊断 报告 复制 脱敏", 59, async () =>
        {
            DesktopHealthSnapshot? health = null;
            try
            {
                using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                health = await DesktopPages.GetHealthAsync(timeoutCts.Token);
            }
            catch { }

            string musicFolder = await shell.WindowManager.AppSettings.GetEffectiveMusicCacheFolderAsync();
            string logsFolder = Path.Combine(AppSettings.BassFolder, "appLogs");
            var (web, music, wallpaper, logs) = await Task.Run(() => (
                StorageSizeHelper.MeasureDirectory(AppSettings.WebCacheFolder),
                StorageSizeHelper.MeasureDirectory(musicFolder),
                StorageSizeHelper.MeasureDirectory(AppSettings.WrallpaperFolder),
                StorageSizeHelper.MeasureDirectory(logsFolder)
            ));

            var input = new DiagnosticReportInput(
                AppVersion: App.AppVersion,
                OsDescription: RuntimeInformation.OSDescription,
                ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
                FrameworkDescription: RuntimeInformation.FrameworkDescription,
                WindowsAppSdkVersion: Microsoft.WindowsAppSDK.Runtime.Version.DotQuadString,
                RunType: RuntimeFeature.IsDynamicCodeCompiled ? "JIT" : "AOT",
                SatoriGc: GC.GetConfigurationVariables().ContainsKey("SatoriGC"),
                WebViewRuntime: "见设置 → 存储",
                DesktopLifeOnline: health is not null,
                DesktopLifePid: health?.ProcessId ?? 0,
                DesktopLifeUptimeSeconds: health?.UptimeSeconds ?? 0,
                DesktopLifeWorkingSetBytes: health?.WorkingSetBytes ?? 0,
                DesktopLifeManagedHeapBytes: health?.ManagedHeapBytes ?? 0,
                ActiveTransferCount: health?.ActiveTransferCount ?? 0,
                RunningGameCount: health?.RunningGameCount ?? 0,
                ActiveGameKeys: health?.ActiveGameKeys ?? [],
                ActiveTaskCount: health?.ActiveTaskCount ?? 0,
                IsCloudQueueing: health?.IsCloudQueueing ?? false,
                IsAbiRunning: health?.IsAbiRunning ?? false,
                WebCacheBytes: web.Bytes,
                MusicCacheBytes: music.Bytes,
                WallpaperCacheBytes: wallpaper.Bytes,
                AppLogsBytes: logs.Bytes
            );

            var package = new DataPackage();
            package.SetText(DiagnosticReportFormatter.BuildReport(input));
            Clipboard.SetContent(package);

            shell.SystemEventPublisher.Publish(
                new SystemMessagerModel
                {
                    Title = "诊断报告",
                    Message = "诊断报告已复制（已自动脱敏用户目录）",
                    Level = SystemMessageLevel.Success,
                    Delay = 4,
                }
            );
        });
    }

    private async Task AppendScheduledTasksAsync(ShellViewModel shell, CancellationToken token)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(1500));
            var tasks = await shell.TaskManager.GetTasksAsync();
            if (token.IsCancellationRequested || !IsOpen)
                return;

            bool addedAny = false;
            foreach (var task in tasks)
            {
                string id = $"task.invoke.{task.Guid}";
                if (_allItems.Any(x => string.Equals(x.Id, id, StringComparison.Ordinal)))
                    continue;
                string taskGuid = task.Guid;
                string header = string.IsNullOrWhiteSpace(task.Header) ? taskGuid : task.Header;
                Add(
                    id,
                    $"立即执行 · {header}",
                    task.Description ?? "通过 DesktopLife 后台执行一次定时任务",
                    "工具",
                    "\uE751",
                    $"task sign qiandao 执行 任务 {header}",
                    48,
                    () => shell.TaskManager.InvokeTaskAsync(taskGuid, CancellationToken.None)
                );
                addedAny = true;
            }

            if (addedAny && IsOpen)
            {
                ApplyFilter();
            }
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    private void Add(
        string id,
        string title,
        string subtitle,
        string category,
        string iconGlyph,
        string keywords,
        int priority,
        Func<Task> executeAsync,
        string? shortcutHint = null
    )
    {
        _allItems.Add(
            new CommandPaletteItem
            {
                Id = id,
                Title = title,
                Subtitle = subtitle,
                Category = category,
                IconGlyph = iconGlyph,
                Keywords = keywords,
                Priority = priority,
                ExecuteAsync = executeAsync,
                ShortcutHint = shortcutHint,
            }
        );
    }
}
