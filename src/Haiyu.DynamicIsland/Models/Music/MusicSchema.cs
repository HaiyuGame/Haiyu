using System.Text.Json.Serialization;
using Waves.Core.Models;

namespace Haiyu.DynamicIsland.Models.Music;

/// <summary>
/// 音乐数据
/// </summary>
public class MusicSchema
{
    [JsonIgnore]
    public MusicSourceId Source { get; set; } = MusicSourceId.Wuwa;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("generatedAt")]
    public string GeneratedAt { get; set; } = string.Empty;

    [JsonPropertyName("baseUrl")]
    public string BaseUrl { get; set; } = string.Empty;

    [JsonPropertyName("format")]
    public string Format { get; set; } = string.Empty;

    [JsonPropertyName("mimeType")]
    public string MimeType { get; set; } = string.Empty;

    [JsonPropertyName("defaultAlbumId")]
    public int DefaultAlbumId { get; set; }

    [JsonPropertyName("totalCategories")]
    public int TotalCategories { get; set; }

    [JsonPropertyName("totalAlbums")]
    public int TotalAlbums { get; set; }

    [JsonPropertyName("totalTracks")]
    public int TotalTracks { get; set; }

    [JsonPropertyName("totalSizeBytes")]
    public long TotalSizeBytes { get; set; }

    [JsonPropertyName("categories")]
    public List<Category> Categories { get; set; } = new();

    [JsonPropertyName("albums")]
    public List<Album> Albums { get; set; } = new();

    [JsonPropertyName("tracks")]
    public List<MusicTrack> Tracks { get; set; } = new();

    [JsonPropertyName("languageFamilies")]
    public List<LanguageFamily> LanguageFamilies { get; set; } = new();
}

/// <summary>
/// 语言分类
/// </summary>
public class LanguageFamily
{
    [JsonPropertyName("baseTitle")]
    public string BaseTitle { get; set; } = string.Empty;

    [JsonPropertyName("members")]
    public List<LanguageFamilyMember> Members { get; set; } = new();
}

public class LanguageFamilyMember
{
    [JsonPropertyName("trackId")]
    public long TrackId { get; set; }

    [JsonPropertyName("language")]
    public string Language { get; set; } = string.Empty;

    [JsonPropertyName("languageLabel")]
    public string LanguageLabel { get; set; } = string.Empty;
}


/// <summary>
/// 曲目分类
/// </summary>
public class Category
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("accentColor")]
    public string AccentColor { get; set; } = string.Empty;

    [JsonPropertyName("albumIds")]
    public List<int> AlbumIds { get; set; } = new();

    [JsonPropertyName("trackCount")]
    public int TrackCount { get; set; }
}

/// <summary>
/// 专辑分类
/// </summary>
public class Album
{
    [JsonIgnore]
    public MusicSourceId Source { get; set; } = MusicSourceId.Wuwa;

    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("categoryId")]
    public string CategoryId { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("trackCount")]
    public int TrackCount { get; set; }

    [JsonPropertyName("totalDurationSeconds")]
    public double TotalDurationSeconds { get; set; }

    [JsonPropertyName("totalSizeBytes")]
    public long TotalSizeBytes { get; set; }

    [JsonPropertyName("accentColor")]
    public string AccentColor { get; set; } = string.Empty;

    [JsonPropertyName("coverPath")]
    public string? CoverPath { get; set; }

    [JsonPropertyName("coverAssetHint")]
    public string? CoverAssetHint { get; set; }
}

/// <summary>
/// 音乐路径
/// </summary>
public class MusicTrack
{
    [JsonIgnore]
    public MusicSourceId Source { get; set; } = MusicSourceId.Wuwa;

    [JsonIgnore]
    public string TrackKey => MusicSourceRegistry.BuildTrackKey(Source, Id);

    [JsonIgnore]
    public bool IsSelect { get; set; }

    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("albumId")]
    public int AlbumId { get; set; }

    [JsonPropertyName("categoryId")]
    public string CategoryId { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("baseTitle")]
    public string BaseTitle { get; set; } = string.Empty;

    [JsonPropertyName("language")]
    public string? Language { get; set; }

    [JsonPropertyName("languageLabel")]
    public string? LanguageLabel { get; set; }

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("durationSeconds")]
    public double DurationSeconds { get; set; }

    [JsonPropertyName("durationLabel")]
    public string DurationLabel { get; set; } = string.Empty;

    [JsonPropertyName("format")]
    public string Format { get; set; } = string.Empty;

    [JsonPropertyName("sizeBytes")]
    public long SizeBytes { get; set; }

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;
}

[JsonSerializable(typeof(MusicTrack))]
[JsonSerializable(typeof(Album))]
[JsonSerializable(typeof(Category))]
[JsonSerializable(typeof(LanguageFamilyMember))]
[JsonSerializable(typeof(LanguageFamily))]
[JsonSerializable(typeof(MusicSchema))]
public partial class MusicSchemaJsonContext:JsonSerializerContext
{

}
