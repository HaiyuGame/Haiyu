using System.Text.Json.Serialization;

namespace Waves.Settings;

[Settings<string>(Name = "WallpaperType", Nullable = true)]
[Settings<string>(Name = "AreaCounterPostion", Nullable = true)]
[Settings<bool>(Name = "AutoSignCommunity", Nullable = true, DefaultValue = "False")]
[Settings<bool>(Name = "AutoKuroTaskEnable", Nullable = true, DefaultValue = "False")]
[Settings<string>(Name = "LastSelectUser", Nullable = true)]
[Settings<string>(Name = "WallpaperPath", Nullable = true)]
[Settings<string>(Name = "CloseWindow", Nullable = true)]
[Settings<string>(Name = "SelectCursor", Nullable = true)]
[Settings<string>(Name = "CaptureModifierKey", Nullable = true)]
[Settings<string>(Name = "CaptureKey", Nullable = true)]
[Settings<string>(Name = "IsCapture", Nullable = true)]
[Settings<string>(Name = "Language", Nullable = true)]
[Settings<bool>(Name = "AutoOOBE", Nullable = true, DefaultValue = "True")]
[Settings<string>(Name = "ElementTheme")]
[Settings<string>(Name = "RpcToken", Nullable = true)]
[Settings<string>(Name = "WavesAutoOpenContext", Nullable = true)]
[Settings<string>(Name = "PunishAutoOpenContext", Nullable = true)]
[Settings<string>(Name = "UpdateType", Nullable = true, DefaultValue = "Github")]
[Settings<string>(Name = "SkipAppVersion", Nullable = true)]
[Settings<bool>(Name = "StartGameAllowCloseMain", Nullable = true, DefaultValue = "False")]
[Settings<string>(Name = "MirrorKey", Nullable = true)]
[Settings<string>(Name = "LauncheBth", Nullable = true, DefaultValue = "Home")]
[Settings<List<string>>(
    Name = "skipVerifyFiles",
    JsonTypeInfoContextType = typeof(AppSettingJsonContext),
    JsonTypeInfoPropertyName = nameof(AppSettingJsonContext.Default.ListString)
)]
[Settings<bool>(Name = "verifySkilDelete", Nullable = false, DefaultValue = "true")]
[Settings<string>(Name = "WebViewRuntimeMode", Nullable = true, DefaultValue = "Evergreen")]
[Settings<string>(Name = "SelectCloudUserID", Nullable = true)]
[Settings<MainWindowSetting>(
    Name = "MainWindowSettings",
    Nullable = true,
    JsonTypeInfoContextType = typeof(AppSettingJsonContext),
    JsonTypeInfoPropertyName = nameof(AppSettingJsonContext.Default.MainWindowSetting)
)]
[Settings<string>(Name = "ABIRuntimePackagePath", Nullable = true)]
[Settings<string>(Name = "MusicCachePath", Nullable = true)]
public partial class AppSettings : SettingBase
{
    public static string BassFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) + "\\Waves";

    public static string RecordFolder => BassFolder + "\\RecordCache";

    public static string WavesRecordFolder => BassFolder + "\\WavesRecordCache";
    public static string WavesRecordFolderV3 => BassFolder + "\\WavesRecordCacheV3";

    public static string WrallpaperFolder => BassFolder + "\\WallpaperImages";

    public static string ScreenCaptures => BassFolder + "\\ScreenCaptures";

    public static string WebCacheFolder => BassFolder + "\\WebCache";

    public static string MusicCacheFolder => Path.Combine(BassFolder, "MusicCache");

    public static string ColorGameFolder => BassFolder + "\\ColorGameFolder";

    public static string LocalUserFolder => BassFolder + "\\LocalUser";

    public string ToolsPosionFilePath => BassFolder + "\\ToolsPostion.json";

    public static string ABIRuntimeSavePath => BassFolder + "\\Haiyu.ABI";

    public static string GrayTestFile => BassFolder + "\\grayconfig.bat";

    private static readonly string SettingsFilePath = Path.Combine(BassFolder, "System.json");

    public static readonly string WebViewFixRuntime = Path.Combine(
        BassFolder,
        "WebView2FixedRuntime"
    );

    public static readonly string LogPath = BassFolder + "\\appLogs\\appLog.log";

    public static readonly string CloudFolderPath = BassFolder + "\\Cloud";

    public const string RpcVersion = "1.0";

    public AppSettings()
        : base(SettingsFilePath)
    {
        _ = LoadSettingsAsync();
    }

    public async Task<int> GetMaxIoConcurrentAsync(CancellationToken ct = default)
    {
        var val = await ReadAsync("MaxIoConcurrent", ct).ConfigureAwait(false);
        return int.TryParse(val, out var r) ? r : 1;
    }

    public async Task SetMaxIoConcurrentAsync(int value, CancellationToken ct = default)
    {
        await WriteAsync(Math.Clamp(value, 1, 4).ToString(), "MaxIoConcurrent", ct)
            .ConfigureAwait(false);
    }

    public async Task<string> GetEffectiveMusicCacheFolderAsync(CancellationToken ct = default)
    {
        var configured = await GetMusicCachePathAsync(ct).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(configured) ? MusicCacheFolder : configured.Trim();
    }

    /// <summary>
    /// 读取已完成或已查看的操作指引键列表（Native AOT 安全，复用现有 JsonContext）。
    /// </summary>
    public async Task<List<string>> GetCompletedGuideIdsAsync(CancellationToken ct = default)
    {
        var raw = await ReadAsync("CompletedGuideIds", ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new List<string>();
        }

        try
        {
            return System.Text.Json.JsonSerializer.Deserialize(
                raw,
                AppSettingJsonContext.Default.ListString
            ) ?? new List<string>();
        }
        catch
        {
            return new List<string>();
        }
    }

    /// <summary>
    /// 保存已完成或已查看的操作指引键列表（Native AOT 安全，复用现有 JsonContext）。
    /// </summary>
    public async Task SetCompletedGuideIdsAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken ct = default
    )
    {
        var list = ids is List<string> existing ? existing : ids.ToList();
        var raw = System.Text.Json.JsonSerializer.Serialize(
            list,
            AppSettingJsonContext.Default.ListString
        );
        await WriteAsync(raw, "CompletedGuideIds", ct).ConfigureAwait(false);
    }
}

public class MainWindowSetting
{
    /// <summary>
    /// 高度缩放比例
    /// </summary>
    [JsonPropertyName("heightRate")]
    public double HeightRate { get; set; }

    /// <summary>
    /// 宽度缩放比例
    /// </summary>
    [JsonPropertyName("widthRate")]
    public double WidthRate { get; set; }

    /// <summary>
    /// 是否允许调整窗口大小
    /// </summary>
    [JsonPropertyName("isResize")]
    public bool IsResize { get; set; }

    /// <summary>
    /// 上次窗口位置X坐标
    /// </summary>
    [JsonPropertyName("leftX")]
    public double? LeftX { get; set; }

    /// <summary>
    /// 上次窗口位置Y坐标
    /// </summary>
    [JsonPropertyName("leftY")]
    public double? LeftY { get; set; }

    public static MainWindowSetting Default =>
        new MainWindowSetting
        {
            HeightRate = 1.0,
            WidthRate = 1.0,
            IsResize = true,
            LeftX = null,
            LeftY = null,
        };
}

[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(MainWindowSetting))]
public partial class AppSettingJsonContext : JsonSerializerContext { }
