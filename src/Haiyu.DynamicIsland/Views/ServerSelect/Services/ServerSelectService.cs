using Haiyu.Controls;
using Haiyu.DynamicIsland.Contracts;
using Waves.Core.Contracts;
using Waves.Core.GameContext.ContextsV2.Punish;
using Waves.Core.GameContext.ContextsV2.Waves;
using Waves.Core.Models;
using Waves.Core.Models.Enums;

namespace Haiyu.DynamicIsland.Views.ServerSelect.Services;

/// <summary>
/// 区服选择灵动岛卡片的默认服务实现（随懒加载胶囊子作用域创建与销毁）。
/// 同时提供鸣潮 V2 与战双 V2 的统一区服目录数据源。
/// </summary>
public sealed class ServerSelectService : IServerSelectService, IDisposable
{
    private readonly Dictionary<string, string> _previewUrlCache = new(StringComparer.Ordinal);
    private readonly IServiceProvider _serviceProvider;
    private bool _disposed;

    public ServerSelectService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
    }

    public static ObservableCollection<ServerDisplay> GetPunishV2Games =>
        [
            new ServerDisplay
            {
                Display = LanguageService.GetStringByText("官服"),
                Key = nameof(PunishMainGameContextV2),
                Tag = "Main",
                ShowCard = true,
            },
            new ServerDisplay
            {
                Display = "BiliBili",
                Key = nameof(PunishBiliBiliGameContextV2),
                Tag = "BiliBili",
                ShowCard = false,
            },
            new ServerDisplay
            {
                Display = LanguageService.GetStringByText("国际服"),
                Key = nameof(PunishGlobalGameContextV2),
                Tag = "Global",
                ShowCard = true,
            },
            new ServerDisplay
            {
                Display = LanguageService.GetStringByText("台服"),
                Key = nameof(PunishTwGameContextV2),
                Tag = "Tw",
                ShowCard = true,
            },
        ];

    public static ObservableCollection<ServerDisplay> GetWavesV2Games =>
        [
            new ServerDisplay
            {
                Display = LanguageService.GetStringByText("官服"),
                Key = nameof(WavesMainGameContextV2),
                Tag = "Main",
                ShowCard = true,
            },
            new ServerDisplay
            {
                Display = LanguageService.GetStringByText("B服"),
                Key = nameof(WavesBiliBiliGameContextV2),
                Tag = "BiliBili",
                ShowCard = false,
            },
            new ServerDisplay
            {
                Display = LanguageService.GetStringByText("国际服"),
                Key = nameof(WavesGlobalGameContextV2),
                Tag = "Global",
                ShowCard = true,
            },
        ];

    public IReadOnlyList<ServerDisplay> GetServers(GameType gameType) =>
        gameType switch
        {
            GameType.Waves => GetWavesV2Games,
            GameType.Punish => GetPunishV2Games,
            _ => [],
        };

    public string GetGameDisplayName(GameType gameType) =>
        gameType switch
        {
            GameType.Waves => ResolveLocalized("Shell_NavigationWaves", "鸣潮"),
            GameType.Punish => ResolveLocalized("Shell_NavigationPunish", "战双帕弥什"),
            _ => gameType.ToString(),
        };

    public string GetRegionSubtitle(ServerDisplay server) =>
        server.Tag switch
        {
            "Main" => ResolveLocalized("Game_OfficialSubtitle", "官服"),
            "BiliBili" => ResolveLocalized("Game_BiliBiliSubtitle", "Bilibili"),
            "Global" => ResolveLocalized("Game_GlobalSubtitle", "国际服"),
            "Tw" => ResolveLocalized("Game_TwOfficialSubtitle", "台服"),
            _ => server.Display,
        };

    public string GetGameIconUri(GameType gameType, ServerDisplay? server) =>
        gameType switch
        {
            GameType.Waves when string.Equals(server?.Tag, "BiliBili", StringComparison.OrdinalIgnoreCase)
                => "ms-appx:///Assets/GameIcons/bilibili.ico",
            GameType.Waves => "ms-appx:///Assets/GameIcons/global.ico",
            GameType.Punish => "ms-appx:///Assets/GameIcons/pgr.ico",
            _ => "ms-appx:///Assets/applogo.png",
        };

    public async Task<string?> GetPreviewImageUrlAsync(
        ServerDisplay server,
        CancellationToken cancellationToken = default
    )
    {
        if (_disposed || string.IsNullOrWhiteSpace(server.Key))
        {
            return null;
        }

        if (_previewUrlCache.TryGetValue(server.Key, out var cached))
        {
            return cached;
        }

        var context = _serviceProvider.GetKeyedService<IGameContextV2>(server.Key);
        if (context is null)
        {
            return null;
        }

        var index = await context.GetDefaultLauncherValue(cancellationToken);
        if (index is null)
        {
            return null;
        }

        var background = await context.GetLauncherBackgroundDataAsync(
            index.FunctionCode.Background,
            cancellationToken
        );
        var imageUrl = background?.FirstFrameImage;
        if (!_disposed && !string.IsNullOrWhiteSpace(imageUrl) && Uri.TryCreate(imageUrl, UriKind.Absolute, out _))
        {
            _previewUrlCache[server.Key] = imageUrl;
            return imageUrl;
        }

        return null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _previewUrlCache.Clear();
    }

    private static string ResolveLocalized(string key, string fallback)
    {
        var value = LanguageService.GetString(key);
        return string.IsNullOrWhiteSpace(value) || value == key ? fallback : value;
    }
}
