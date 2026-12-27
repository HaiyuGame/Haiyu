using Haiyu.Controls;
using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Models;
using Microsoft.UI.Xaml.Media.Imaging;
using Waves.Core.Models;
using Waves.Core.Models.Enums;
using Waves.Core.Models.Messanger;

namespace Haiyu.DynamicIsland.ViewModels;

/// <summary>
/// 灵动岛区服选择胶囊 ViewModel（懒加载模式）。
/// 仅在进入游戏页面时由协调器按需创建，离开页面时通过 <c>Release</c> 彻底移除并释放内存。
/// 继承 <see cref="DynamicIslandCapsuleViewModelBase{TService}"/>，自动获得
/// <see cref="IDynamicIslandService"/> 与 <see cref="IServerSelectService"/> 实例注入。
/// </summary>
public sealed partial class ServerSelectIslandItemViewModel
    : DynamicIslandCapsuleViewModelBase<IServerSelectService>
{
    private CancellationTokenSource? _previewCts;
    private string? _lastIconUri;

    public ServerSelectIslandItemViewModel(
        IDynamicIslandService islandService,
        IServerSelectService service
    )
        : base(islandService, service)
    {
    }

    public override string Id => "server-select";

    public override string Kind => "server-select";

    public override DynamicIslandPriority Priority => DynamicIslandPriority.Context;

    public override bool CanExtend => false;

    /// <summary>
    /// 仅在进入支持区服切换的游戏页面时按需懒加载创建，不挂入待机圆点预载列表。
    /// </summary>
    public override bool IsPreloaded => false;

    [ObservableProperty]
    public partial GameType? CurrentGameType { get; private set; }

    [ObservableProperty]
    public partial string GameTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial ServerDisplay? CurrentServer { get; private set; }

    [ObservableProperty]
    public partial string CurrentServerDisplay { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial ImageSource? GameIconSource { get; private set; }

    public ObservableCollection<ServerSelectOptionItem> ServerOptions { get; } = new();

    /// <summary>
    /// 应用由协调器转发过来的游戏页面区服上下文快照。
    /// </summary>
    internal void ApplyContext(GamePageServerContextChangedMessage message)
    {
        if (IsDisposed || message.GameType is not { } gameType)
        {
            return;
        }

        var servers = message.Servers ?? Service.GetServers(gameType);
        bool gameChanged = CurrentGameType != gameType;
        bool listChanged = gameChanged || !HasSameServerKeys(servers);

        CurrentGameType = gameType;
        GameTitle = Service.GetGameDisplayName(gameType);

        if (listChanged)
        {
            ClearServerOptions();
            foreach (var server in servers)
            {
                ServerOptions.Add(
                    new ServerSelectOptionItem(server, Service.GetRegionSubtitle(server))
                );
            }
        }

        var targetServer = message.CurrentServer ?? servers.FirstOrDefault();
        if (targetServer is not null)
        {
            ApplyCurrentServerSelection(gameType, targetServer);
        }

        if (IslandService.CurrentState == DynamicIslandState.Expanded
            && ReferenceEquals(IslandService.CurrentItem, this))
        {
            _ = EnsureServerPreviewsLoadedAsync();
        }
    }

    protected override void OnStateChanged(DynamicIslandState state)
    {
        if (state == DynamicIslandState.Expanded)
        {
            _ = EnsureServerPreviewsLoadedAsync();
        }
        else
        {
            // 收起或隐藏时立即释放远程区服背景纹理，避免常驻 GPU/RAM 内存。
            ReleasePreviewBitmaps();
        }
    }

    [RelayCommand]
    private void SelectServer(ServerSelectOptionItem? option)
    {
        if (option is null || CurrentGameType is not { } gameType)
        {
            return;
        }

        ApplyCurrentServerSelection(gameType, option.Server);

        // 通过弱引用消息通知活跃游戏页面切换区服，保持灵动岛与业务 ViewModel 完全解耦。
        Messenger.Send(new SwitchGameServerRequestMessage(gameType, option.Server));

        // 选中区服后自动收起为紧凑胶囊。
        Collapse();
    }

    private void ApplyCurrentServerSelection(GameType gameType, ServerDisplay server)
    {
        CurrentServer = server;
        CurrentServerDisplay = server.Display;

        string iconUri = Service.GetGameIconUri(gameType, server);
        if (!string.Equals(_lastIconUri, iconUri, StringComparison.Ordinal))
        {
            _lastIconUri = iconUri;
            ReleaseBitmapImage(GameIconSource);
            GameIconSource = new BitmapImage
            {
                DecodePixelWidth = 48,
                DecodePixelType = DecodePixelType.Physical,
                UriSource = new Uri(iconUri),
            };
        }

        foreach (var option in ServerOptions)
        {
            option.IsCurrent = string.Equals(
                option.Server.Key,
                server.Key,
                StringComparison.Ordinal
            );
        }
    }

    private bool HasSameServerKeys(IReadOnlyList<ServerDisplay> servers)
    {
        if (ServerOptions.Count != servers.Count)
        {
            return false;
        }

        for (int i = 0; i < servers.Count; i++)
        {
            if (!string.Equals(ServerOptions[i].Server.Key, servers[i].Key, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private async Task EnsureServerPreviewsLoadedAsync()
    {
        if (IsDisposed
            || IslandService.CurrentState != DynamicIslandState.Expanded
            || !ReferenceEquals(IslandService.CurrentItem, this))
        {
            return;
        }

        if (_previewCts is { IsCancellationRequested: false })
        {
            return;
        }

        var pending = ServerOptions.Where(x => x.Background is null).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        CancelPreviews();
        var cts = new CancellationTokenSource();
        _previewCts = cts;
        var token = cts.Token;

        await Task.WhenAll(
            pending.Select(async option =>
            {
                try
                {
                    var imageUrl = await Service.GetPreviewImageUrlAsync(option.Server, token);
                    if (token.IsCancellationRequested || IsDisposed)
                    {
                        return;
                    }

                    if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri))
                    {
                        RunOnUIThread(() => option.Status = LanguageService.GetString("MusicCapsules_NoBackground"));
                        return;
                    }

                    RunOnUIThread(() =>
                    {
                        if (token.IsCancellationRequested || IsDisposed)
                        {
                            return;
                        }

                        var bitmap = new BitmapImage
                        {
                            DecodePixelWidth = 288,
                            DecodePixelType = DecodePixelType.Physical,
                        };
                        bitmap.ImageFailed += (_, _) => option.Status = LanguageService.GetString("MusicCapsules_LoadBackgroundError");
                        bitmap.UriSource = uri;
                        option.Background = bitmap;
                        option.Status = string.Empty;
                    });
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    if (!token.IsCancellationRequested && !IsDisposed)
                    {
                        RunOnUIThread(() => option.Status = LanguageService.GetString("MusicCapsules_LoadBackgroundError"));
                    }
                    Debug.WriteLine($"ServerSelect preview {option.Server.Key}: {ex.Message}");
                }
            })
        );
    }

    private void ReleasePreviewBitmaps()
    {
        CancelPreviews();
        foreach (var option in ServerOptions)
        {
            ReleaseBitmapImage(option.Background);
            option.Background = null;
        }
    }

    private void ClearServerOptions()
    {
        ReleasePreviewBitmaps();
        ServerOptions.Clear();
    }

    private static void ReleaseBitmapImage(ImageSource? source)
    {
        if (source is BitmapImage bitmap)
        {
            bitmap.UriSource = null;
        }
    }

    private void CancelPreviews()
    {
        var cts = Interlocked.Exchange(ref _previewCts, null);
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException) { }
        cts.Dispose();
    }

    protected override void OnDisposing()
    {
        ClearServerOptions();
        ReleaseBitmapImage(GameIconSource);
        _lastIconUri = null;
        GameIconSource = null;
        CurrentServer = null;
        CurrentServerDisplay = string.Empty;
        GameTitle = string.Empty;
        CurrentGameType = null;
    }
}
