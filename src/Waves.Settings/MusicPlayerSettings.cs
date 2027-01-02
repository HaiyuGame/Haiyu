using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Serialization;

namespace Waves.Settings;

/// <summary>
/// 音乐播放器设置
/// </summary>
[Settings<List<long>>(
    Name = "LikeSongList",
    Nullable = true,
    JsonTypeInfoContextType = typeof(MusicPlayerSettingsJsonContext),
    JsonTypeInfoPropertyName = nameof(MusicPlayerSettingsJsonContext.Default.ListInt64)
)]
[Settings<List<string>>(
    Name = "LikeTrackKeys",
    Nullable = true,
    JsonTypeInfoContextType = typeof(MusicPlayerSettingsJsonContext),
    JsonTypeInfoPropertyName = nameof(MusicPlayerSettingsJsonContext.Default.ListString)
)]
[Settings<double>(Name = "Volume", DefaultValue = "0.72")]
[Settings<bool>(Name = "IsMuted", DefaultValue = "false")]
[Settings<string>(Name = "PlaybackMode", DefaultValue = "Sequence")]
[Settings<string>(Name = "VisualizerMode", DefaultValue = "MirrorBars")]
[Settings<string>(Name = "LastSource", DefaultValue = "wuwa")]
[Settings<long>(Name = "LastTrackId", DefaultValue = "0")]
[Settings<int>(Name = "LastAlbumId", DefaultValue = "0")]
[Settings<bool>(Name = "AutoPauseOnGameLaunch", DefaultValue = "true")]
public partial class MusicPlayerSettings : SettingBase
{
    public MusicPlayerSettings()
        : this(Path.Combine(AppSettings.BassFolder, "musicPlayer.json")) { }

    public MusicPlayerSettings(string configPath)
        : base(configPath) { }
}

[JsonSerializable(typeof(List<long>))]
[JsonSerializable(typeof(List<string>))]
public partial class MusicPlayerSettingsJsonContext : JsonSerializerContext { }
