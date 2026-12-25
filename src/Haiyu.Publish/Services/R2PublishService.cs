using Amazon.S3;
using Amazon.S3.Model;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Haiyu.Publish.Services;

internal sealed class R2PublishService(IAmazonS3 client)
{
    private const string Bucket = "wuwa-resource";
    private const string Index = "version/latest.json";
    private const string Number = @"(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){2,3}";
    private static readonly Regex Remote = new(@"^version/Haiyu(" + Number + @")\.exe\z");
    public static string? ParseFile(string path)
    {
        var match = Regex.Match(Path.GetFileName(path),
            @"^Haiyu(?:-(" + Number + @")-win-x64|(" + Number + @"))\.exe\z");
        var value = match.Groups[1].Value + match.Groups[2].Value;
        return Version.TryParse(value, out _) ? value : null;
    }

    public static string Url(string version) => $"https://cdn.haiyu.party/version/Haiyu{version}.exe";

    private async Task<List<(Version Version, string Key)>> ListAsync(CancellationToken token)
    {
        var files = new List<(Version, string)>();
        string? next = null;
        do
        {
            var page = await client.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = Bucket, Prefix = "version/Haiyu", ContinuationToken = next
            }, token);
            foreach (var item in page.S3Objects ?? [])
                if (Version.TryParse(Remote.Match(item.Key).Groups[1].Value, out var v))
                    files.Add((v, item.Key));
            next = page.NextContinuationToken;
        } while (!string.IsNullOrEmpty(next));
        return files;
    }

    private async Task<GetObjectMetadataResponse?> HeadAsync(string key, CancellationToken token)
    {
        try
        {
            return await client.GetObjectMetadataAsync(new GetObjectMetadataRequest
                { BucketName = Bucket, Key = key }, token);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    private static PutObjectRequest CreatePut(string key) => new()
    {
        BucketName = Bucket, Key = key, UseChunkEncoding = false,
        DisablePayloadSigning = true, DisableDefaultChecksumValidation = true
    };

    public async Task<string> PublishAsync(string path, IProgress<(int Percent, string Text)> progress,
        CancellationToken token, string changelog = "")
    {
        var version = ParseFile(path) ?? throw new InvalidDataException("安装包文件名无效。");
        var current = Version.Parse(version);
        var key = $"version/Haiyu{version}.exe";
        await using var file = File.OpenRead(path);
        if (file.Length == 0) throw new InvalidDataException("安装包为空。");
        progress.Report((0, "正在检查远端版本…"));
        var index = await HeadAsync(Index, token);
        var files = await ListAsync(token);
        if (files.Any(x => x.Version > current))
            throw new InvalidOperationException("已有更高版本，已停止发布以避免回退。");

        progress.Report((2, "正在计算 SHA-256…"));
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, token));
        file.Position = 0;
        var size = file.Length;
        var existing = await HeadAsync(key, token);
        bool Matches(GetObjectMetadataResponse? obj) =>
            obj?.ContentLength == size && obj.Metadata["x-amz-meta-sha256"] == hash;
        if (existing == null)
        {
            var upload = CreatePut(key);
            upload.InputStream = file;
            upload.AutoCloseStream = false;
            upload.IfNoneMatch = "*";
            upload.ContentType = "application/octet-stream";
            upload.Metadata["x-amz-meta-sha256"] = hash;
            upload.StreamTransferProgress += (_, e) => progress.Report(
                (5 + e.PercentDone * 85 / 100, $"正在上传 {e.TransferredBytes / 1048576d:F1} / {size / 1048576d:F1} MB"));
            await client.PutObjectAsync(upload, token);
            if (!Matches(await HeadAsync(key, token)))
                throw new InvalidDataException("远端大小或摘要元数据不匹配，未更新版本清单。");
        }
        else if (!Matches(existing))
            throw new InvalidOperationException("同版本文件已存在且内容不同或缺少摘要，请提高版本号。");

        progress.Report((93, "正在发布版本清单…"));
        var manifest = CreatePut(Index);
        manifest.ContentType = "application/json";
        manifest.Headers.CacheControl = "no-store";
        if (index == null) manifest.IfNoneMatch = "*";
        else manifest.IfMatch = index.ETag;
        manifest.ContentBody = JsonSerializer.Serialize(new
        {
            version, changelog = changelog.Trim(), fileName = Path.GetFileName(key), size, sha256 = hash,
            downloadUrl = Url(version), alternateUrl = $"https://fast.haiyu.party/{key}"
        });
        var published = await client.PutObjectAsync(manifest, token);
        // Only prune the original snapshot after confirming the manifest write.
        try
        {
            progress.Report((98, "正在保留最近两个版本…"));
            if (string.IsNullOrEmpty(published.ETag) || (await HeadAsync(Index, token))?.ETag != published.ETag)
                return "清单已提交，但无法确认当前版本。未清理旧包，请检查 R2。";
            var obsolete = files.Where(x => x.Version < current).OrderByDescending(x => x.Version).Skip(1);
            foreach (var item in obsolete)
                await client.DeleteObjectAsync(new DeleteObjectRequest { BucketName = Bucket, Key = item.Key }, token);
            return $"已发布 Haiyu {version}，已保留最近两个版本（如有）。";
        }
        catch (Exception)
        {
            return "发布已完成，旧包清理未完成。可重新上传同一文件重试。";
        }
    }
}
