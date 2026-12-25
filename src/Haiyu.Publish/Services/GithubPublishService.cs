using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

namespace Haiyu.Publish.Services;

internal sealed class GithubPublishService(HttpClient client)
{
    private const string Repo = "HaiyuGame/Haiyu";
    private const string Api = $"https://api.github.com/repos/{Repo}";

    public static string Url(string version) =>
        $"https://github.com/{Repo}/releases/download/Release-{version}/Haiyu{version}.exe";

    private async Task<JsonElement> SendAsync(HttpMethod method, string url, HttpContent? content,
        CancellationToken token, bool allowMissing = false)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        using var response = await client.SendAsync(request, token);
        if (allowMissing && response.StatusCode == HttpStatusCode.NotFound) return default;
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"GitHub 返回 {(int)response.StatusCode}，请检查令牌权限、目标分支和同名 Release。");
        return await response.Content.ReadFromJsonAsync<JsonElement>(token);
    }

    public static string ZipPath(string path)
    {
        var version = R2PublishService.ParseFile(path);
        var folder = Path.GetDirectoryName(path) ?? "";
        var build = Path.Combine(folder, $"Haiyu_{version}_win-x64.zip");
        var portable = Path.Combine(folder, $"Haiyu{version}.zip");
        return File.Exists(build) ? build : portable;
    }

    public async Task PublishAsync(string path, string target, string notes, string secret,
        IProgress<(int, string)> progress, CancellationToken token)
    {
        var version = R2PublishService.ParseFile(path) ?? throw new InvalidDataException("安装包名称无效。");
        var tag = $"Release-{version}";
        var zipPath = ZipPath(path);
        if (!File.Exists(zipPath))
            throw new InvalidDataException($"请同时构建 ZIP，或在 EXE 同目录放入 Haiyu{version}.zip。");
        await using var zip = File.OpenRead(zipPath);
        if (zip.Length == 0) throw new InvalidDataException("ZIP 文件为空。");
        using (var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Read, true))
            if (archive.Entries.Count == 0) throw new InvalidDataException("ZIP 中没有文件。");
        zip.Position = 0;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Haiyu.Publish/1.0");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        client.Timeout = TimeSpan.FromMinutes(30);
        await using var file = File.OpenRead(path);
        if (file.Length == 0) throw new InvalidDataException("安装包为空。");
        progress.Report((1, "正在核对目标提交和标签…"));
        var commit = await SendAsync(HttpMethod.Get, $"{Api}/commits/{Uri.EscapeDataString(target)}", null, token);
        var sha = commit.GetProperty("sha").GetString();
        var existing = await SendAsync(HttpMethod.Get, $"{Api}/git/ref/tags/{tag}", null, token, true);
        if (existing.ValueKind != JsonValueKind.Undefined)
            throw new InvalidOperationException($"{tag} 已存在，请到 GitHub 核对或使用新版本号。");
        var digest = "sha256:" + Convert.ToHexStringLower(await SHA256.HashDataAsync(file, token));
        file.Position = 0;
        var zipDigest = "sha256:" + Convert.ToHexStringLower(await SHA256.HashDataAsync(zip, token));
        zip.Position = 0;
        progress.Report((5, "正在创建 GitHub 草稿…"));
        var draft = await SendAsync(HttpMethod.Post, $"{Api}/releases", JsonContent.Create(new
        {
            tag_name = tag, target_commitish = sha, name = version, body = notes, draft = true
        }), token);
        long id = draft.GetProperty("id").GetInt64();
        try
        {
            async Task UploadAsync(Stream source, string extension, string expected, int offset)
            {
                var name = $"Haiyu{version}.{extension}";
                var asset = await SendAsync(HttpMethod.Post,
                    $"https://uploads.github.com/repos/{Repo}/releases/{id}/assets?name={name}",
                    new AssetContent(source, progress, name, offset), token);
                if (asset.GetProperty("state").GetString() != "uploaded" ||
                    asset.GetProperty("size").GetInt64() != source.Length ||
                    !asset.TryGetProperty("digest", out var actual) || actual.GetString() != expected)
                    throw new InvalidDataException("附件校验未通过。");
            }
            await UploadAsync(file, "exe", digest, 6);
            await UploadAsync(zip, "zip", zipDigest, 51);
            progress.Report((98, "正在公开 GitHub Release…"));
            var result = await SendAsync(HttpMethod.Patch, $"{Api}/releases/{id}",
                JsonContent.Create(new { draft = false }), token);
            if (result.GetProperty("draft").GetBoolean()) throw new InvalidOperationException();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"未确认发布成功。请在 GitHub Releases 中核对草稿 #{id} 和附件，再决定是否重试。", ex);
        }
    }

    private sealed class AssetContent : HttpContent
    {
        private readonly Stream _file;
        private readonly IProgress<(int, string)> _progress;

        private readonly string _name;
        private readonly int _offset;

        public AssetContent(Stream file, IProgress<(int, string)> progress, string name, int offset)
        {
            _name = name;
            _offset = offset;
            _file = file;
            _progress = progress;
            Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _file.Length;
            return true;
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken token)
        {
            var buffer = new byte[81920];
            int last = -1;
            while (await _file.ReadAsync(buffer, token) is int count && count > 0)
            {
                await stream.WriteAsync(buffer.AsMemory(0, count), token);
                int percent = (int)(_file.Position * 45 / _file.Length);
                if (last == percent) continue;
                last = percent;
                _progress.Report((_offset + percent, $"正在上传 {_name}   {_file.Position / 1048576d:F1} / {_file.Length / 1048576d:F1} MB"));
            }
        }
    }
}
