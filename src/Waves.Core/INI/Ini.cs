namespace Waves.Core.INI;

/// <summary>
/// Ini 读写类
/// </summary>
public partial class Ini
{
    [GeneratedRegex(@"\[(?<inner>[^\[\]]+)\]")]
    public static partial Regex Inner();

    private Dictionary<string, List<Tuple<string, string>>> _inis = new Dictionary<string, List<Tuple<string, string>>>();

    public string FilePath { get; private set; }
    public Encoding Encoding { get; private set; }

    private readonly ReaderWriterLockSlim _rwLock = new ReaderWriterLockSlim();

    public async Task FromFileAsync(string path, Encoding encoding, CancellationToken token = default)
    {
        this.FilePath = path;
        this.Encoding = encoding;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, true))
        {
            var dict = await ToDictionaryAsync(fs, encoding, token).ConfigureAwait(false);
            _rwLock.EnterWriteLock();
            try
            {
                _inis = dict;
            }
            finally
            {
                _rwLock.ExitWriteLock();
            }
        }
    }

    public async Task FromStreamAsync(Stream stream, Encoding encoding, CancellationToken token = default)
    {
        var dict = await ToDictionaryAsync(stream, encoding, token).ConfigureAwait(false);
        _rwLock.EnterWriteLock();
        try
        {
            _inis = dict;
        }
        finally
        {
            _rwLock.ExitWriteLock();
        }
    }

    private async Task<Dictionary<string, List<Tuple<string, string>>>> ToDictionaryAsync(Stream stream, Encoding encoding, CancellationToken token = default)
    {
        var keyPairs = new Dictionary<string, List<Tuple<string, string>>>();
        using (var reader = new StreamReader(stream, encoding: encoding))
        {
            string currentSection = string.Empty;
            string? line;
            while ((line = await reader.ReadLineAsync(token).ConfigureAwait(false)) is not null)
            {
                token.ThrowIfCancellationRequested();
                line = line.Trim();
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                if (line.StartsWith(";") || line.StartsWith("#"))
                    continue;
                if (line.StartsWith("["))
                {
                    var match = Ini.Inner().Match(line);
                    if (!match.Success)
                        throw new Exception("文件损坏！");
                    var sectionName = match.Groups["inner"].Value.Trim();
                    if (keyPairs.ContainsKey(sectionName))
                        throw new Exception("重复的Key");
                    keyPairs.Add(sectionName, new List<Tuple<string, string>>());
                    currentSection = sectionName;
                }
                else
                {
                    if (string.IsNullOrEmpty(currentSection))
                        throw new Exception("文件格式错误：在节之前存在键值对");
                    var idx = line.IndexOf('=');
                    if (idx < 0)
                    {
                        var prop = line.Trim();
                        keyPairs[currentSection].Add(new Tuple<string, string>(prop, string.Empty));
                    }
                    else
                    {
                        var property = line.Substring(0, idx).Trim();
                        var value = line.Substring(idx + 1).Trim();
                        keyPairs[currentSection].Add(new Tuple<string, string>(property, value));
                    }
                }
            }
        }
        return keyPairs;
    }

    public async Task<string> GetValueAsync(string section, string key)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (!_inis.ContainsKey(section))
                return null;
            var sectionList = _inis[section];
            foreach (var item in sectionList)
            {
                if (item.Item1 == key)
                    return item.Item2;
            }
            return null;
        }
        finally
        {
            _rwLock.ExitReadLock();
        }
    }

    public async Task SetValueAsync(string section, string key, string value)
    {
        string? filePathToSave = null;
        Encoding? encodingToSave = null;
        bool writeLockHeld = false;
        _rwLock.EnterWriteLock();
        writeLockHeld = true;
        try
        {
            if (!_inis.ContainsKey(section))
            {
                _inis[section] = new List<Tuple<string, string>>();
            }
            var list = _inis[section];
            bool updated = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Item1 == key)
                {
                    list[i] = new Tuple<string, string>(key, value);
                    updated = true;
                    break;
                }
            }
            if (!updated)
            {
                list.Add(new Tuple<string, string>(key, value));
            }

            if (!string.IsNullOrWhiteSpace(FilePath))
            {
                filePathToSave = FilePath;
                encodingToSave = Encoding ?? Encoding.UTF8;
            }
        }
        finally
        {
            if (writeLockHeld)
            {
                _rwLock.ExitWriteLock();
                writeLockHeld = false;
            }
        }

        if (filePathToSave is not null && encodingToSave is not null)
        {
            await SaveToFileAsync(filePathToSave, encodingToSave).ConfigureAwait(false);
        }
    }

    public async Task SaveToFileAsync(string path, Encoding encoding, CancellationToken token = default)
    {
        var dir = Path.GetDirectoryName(path) ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string content;
        _rwLock.EnterReadLock();
        try
        {
            content = ToIniString();
        }
        finally
        {
            _rwLock.ExitReadLock();
        }

        var tempPath = path + ".tmp";
        try
        {
            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, true))
            using (var writer = new StreamWriter(fs, encoding))
            {
                await writer.WriteAsync(content.AsMemory(), token).ConfigureAwait(false);
                await writer.FlushAsync(token).ConfigureAwait(false);
            }
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                }
            }
            throw;
        }
    }

    private string ToIniString()
    {
        var sb = new StringBuilder();
        foreach (var section in _inis)
        {
            sb.Append('[').Append(section.Key).Append(']').AppendLine();
            foreach (var kv in section.Value)
            {
                sb.Append(kv.Item1).Append('=').Append(kv.Item2 ?? string.Empty).AppendLine();
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
