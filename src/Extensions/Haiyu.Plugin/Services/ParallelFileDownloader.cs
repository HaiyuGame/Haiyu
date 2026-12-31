using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Haiyu.Plugin.Services;

public sealed class ParallelFileDownloader(HttpClient client, IProgress<double> progress)
{
    private const int PartSize = 4 * 1024 * 1024;
    private const int Workers = 4;
    private const int MaxRetries = 4;
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(30);

    private sealed class RangeUnsupportedException : Exception { }

    internal static byte[]? ParseHash(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            value = value[7..];
        if (value.Length != 64)
            throw new InvalidDataException("无效的 SHA-256。");
        return Convert.FromHexString(value);
    }

    public async Task<string> DownloadAsync(
        string url,
        string name,
        long? size,
        byte[]? hash,
        CancellationToken token
    )
    {
        token.ThrowIfCancellationRequested();
        if (
            name != Path.GetFileName(name)
            || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        )
            throw new ArgumentException("安装包名称无效。", nameof(name));
        return await DownloadCoreAsync(url, name, size ?? 0, hash, token).ConfigureAwait(false);
    }

    /// <summary>下载普通文件，不要求调用方提供大小或摘要。返回临时目录中的完整路径。</summary>
    public Task<string> DownloadAsync(string url, string name, CancellationToken token = default) =>
        DownloadCoreAsync(url, name, 0, null, token);

    private async Task<string> DownloadCoreAsync(
        string url, string name, long size, byte[]? hash, CancellationToken token
    )
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name)
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || name.EndsWith('.') || name.EndsWith(' '))
            throw new ArgumentException("请提供有效的文件名，不含目录。", nameof(name));

        var directory = Directory.CreateTempSubdirectory("Haiyu-");
        var path = Path.Combine(directory.FullName, name);
        var partial = path + ".part";
        try
        {
            await using (
                var file = new FileStream(
                    partial,
                    FileMode.CreateNew,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    1,
                    FileOptions.Asynchronous | FileOptions.RandomAccess
                )
            )
            {
                // Only combine responses when the entire result can be verified.
                try
                {
                    await TransferAsync(file, url, size, hash != null && size > PartSize, token)
                        .ConfigureAwait(false);
                }
                catch (RangeUnsupportedException)
                {
                    file.SetLength(0);
                    await TransferAsync(file, url, size, false, token).ConfigureAwait(false);
                }
                if (size > 0 && file.Length != size)
                    throw new InvalidDataException("文件大小不符。");
                if (hash != null)
                {
                    file.Position = 0;
                    var actual = await SHA256.HashDataAsync(file, token).ConfigureAwait(false);
                    if (!actual.SequenceEqual(hash))
                        throw new InvalidDataException("安装包 SHA-256 不符。");
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(partial, path);
            progress.Report(100);
            return path;
        }
        catch
        {
            File.Delete(partial);
            if (!File.Exists(path))
                directory.Delete();
            throw;
        }
    }

    private async Task TransferAsync(
        FileStream file,
        string url,
        long size,
        bool ranges,
        CancellationToken token
    )
    {
        long received = 0;
        int last = 0;
        var gate = new object();
        progress.Report(0);
        var handle = file.SafeFileHandle;

        async Task ReadPart(
            long start,
            long end,
            HttpResponseMessage? initial,
            CancellationToken ct
        )
        {
            var buffer = new byte[81920];
            long position = start;
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using var response =
                        attempt == 0 && initial != null
                            ? initial
                            : await RequestAsync(url, ranges, position, end, ct)
                                .ConfigureAwait(false);
                    if (
                        ranges
                        && response.StatusCode
                            is HttpStatusCode.OK
                                or HttpStatusCode.RequestedRangeNotSatisfiable
                    )
                        throw new RangeUnsupportedException();
                    response.EnsureSuccessStatusCode();
                    if (ranges)
                    {
                        var range = response.Content.Headers.ContentRange;
                        if (
                            response.StatusCode != HttpStatusCode.PartialContent
                            || range?.Unit != "bytes"
                            || range.From != position
                            || range.To != end
                            || range.Length != size
                        )
                            throw new RangeUnsupportedException();
                    }
                    else if (response.StatusCode != HttpStatusCode.OK)
                        throw new InvalidDataException("未返回完整文件。");

                    long expected =
                        ranges ? end + 1
                        : size > 0 ? size
                        : response.Content.Headers.ContentLength ?? -1;
                    await using var input = await response
                        .Content.ReadAsStreamAsync(ct)
                        .ConfigureAwait(false);
                    using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    while (true)
                    {
                        idle.CancelAfter(Idle);
                        int count = await input.ReadAsync(buffer, idle.Token).ConfigureAwait(false);
                        if (count == 0)
                            break;
                        if (expected >= 0 && position + count > expected)
                            throw new InvalidDataException();
                        await RandomAccess
                            .WriteAsync(handle, buffer.AsMemory(0, count), position, ct)
                            .ConfigureAwait(false);
                        position += count;
                        lock (gate)
                        {
                            received += count;
                            long total = size > 0 ? size : expected;
                            int percent = total > 0 ? (int)(received * 99d / total) : 0;
                            if (percent > last)
                                progress.Report(last = percent);
                        }
                    }
                    if (position == 0 || (expected >= 0 && position != expected))
                        throw new EndOfStreamException();
                    return;
                }
                catch (Exception ex)
                    when (ranges
                        && attempt < MaxRetries
                        && position <= end
                        && !ct.IsCancellationRequested
                        && ex
                            is IOException
                                or OperationCanceledException
                                or HttpRequestException
                                {
                                    StatusCode: null
                                        or HttpStatusCode.RequestTimeout
                                        or >= HttpStatusCode.InternalServerError
                                }
                    )
                {
                    await Task.Delay(250 << attempt, ct).ConfigureAwait(false);
                }
            }
        }

        if (!ranges)
        {
            await ReadPart(0, size - 1, null, token).ConfigureAwait(false);
            return;
        }

        // Reuse the first response if the server ignored Range, avoiding another full request.
        using var first = await RequestAsync(url, true, 0, PartSize - 1, token)
            .ConfigureAwait(false);
        if (first.StatusCode == HttpStatusCode.OK)
        {
            ranges = false;
            await ReadPart(0, size - 1, first, token).ConfigureAwait(false);
            return;
        }
        if (first.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            throw new RangeUnsupportedException();
        first.EnsureSuccessStatusCode();
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Workers,
            CancellationToken = token,
        };
        int parts = checked((int)((size - 1) / PartSize + 1));
        await Parallel
            .ForEachAsync(
                Enumerable.Range(0, parts),
                options,
                async (index, ct) =>
                {
                    long start = (long)index * PartSize;
                    await ReadPart(
                            start,
                            Math.Min(size, start + PartSize) - 1,
                            index == 0 ? first : null,
                            ct
                        )
                        .ConfigureAwait(false);
                }
            )
            .ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> RequestAsync(
        string url,
        bool ranges,
        long start,
        long end,
        CancellationToken token
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.AcceptEncoding.ParseAdd("identity");
        if (ranges)
            request.Headers.Range = new RangeHeaderValue(start, end);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(Idle);
        return await client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
            .ConfigureAwait(false);
    }
}
