using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;
var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    "SilverPalaceLauncherCN", "template");
var path = Path.Combine(dir, "manifest.json");
var metadata = Path.Combine(dir, "version.json");
if (args.Length > 1 || args.Length == 1 && args[0] != "--json")
{
    Console.Error.WriteLine("Usage: SilverPalace.StartupData [--json]");
    return 2;
}

try
{
    var before = File.ReadAllBytes(metadata);
    using var version = JsonDocument.Parse(before);
    using var manifest = JsonDocument.Parse(File.ReadAllBytes(path));
    var v = version.RootElement;
    var m = manifest.RootElement;
    // The launcher may be replacing its template directory during a read.
    if (!before.AsSpan().SequenceEqual(File.ReadAllBytes(metadata))
        || v.GetProperty("templateId").GetInt64() != m.GetProperty("templateId").GetInt64()
        || v.GetProperty("templateVersion").GetString() != m.GetProperty("version").GetString())
        throw new InvalidDataException("模板版本不一致，请等启动器更新完毕后重试。");

    var modules = m.GetProperty("modules");
    var extracted = DateTimeOffset.FromUnixTimeMilliseconds(v.GetProperty("extractedAt").GetInt64());
    if (args.Length == 1)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { origin = "local-cache", version = v, manifest = m }));
        return 0;
    }

    Console.WriteLine($"本地缓存（非实时响应）：{path}");
    Console.WriteLine($"启动器 {v.GetProperty("launcherVersion")} | 来源标记 {v.GetProperty("source")} | 解包时间 {extracted.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}");
    Console.WriteLine($"模板 {m.GetProperty("templateId")} | {m.GetProperty("version")}");
    foreach (var module in modules.EnumerateObject())
    {
        if (module.Value.ValueKind != JsonValueKind.Array)
        {
            Console.WriteLine($"{module.Name}: {module.Value.ValueKind}");
            continue;
        }
        Console.WriteLine($"{module.Name}: {module.Value.GetArrayLength()}");
        foreach (var item in module.Value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("langs", out var langs)
                && langs.ValueKind == JsonValueKind.Object && langs.TryGetProperty("zh_CN", out var lang)
                && lang.ValueKind == JsonValueKind.Object && lang.TryGetProperty("content", out var title)
                && title.ValueKind == JsonValueKind.String)
                Console.WriteLine("  " + new string(title.GetString()!.Where(c => !char.IsControl(c)).Take(120).ToArray()));
        }
    }
    return 0;
}
catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
    or JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentOutOfRangeException)
{
    Console.Error.WriteLine($"读取官方启动器模板失败：{ex.Message}");
    return 1;
}
