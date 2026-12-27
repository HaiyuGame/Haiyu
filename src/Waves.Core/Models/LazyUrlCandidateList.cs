using System.Collections;

namespace Waves.Core.Models;

/// <summary>
/// 延迟拼接的只读 CDN 候选地址列表，避免为海量游戏文件预分配重复 URL 字符串。
/// </summary>
internal sealed class LazyUrlCandidateList : IList<string>
{
    private readonly string[] _prefixes;
    private readonly string _dest;

    public LazyUrlCandidateList(string[] prefixes, string dest)
    {
        _prefixes = prefixes ?? throw new ArgumentNullException(nameof(prefixes));
        _dest = dest ?? string.Empty;
    }

    public int Count => _prefixes.Length;

    public bool IsReadOnly => true;

    public string this[int index]
    {
        get => Combine(_prefixes[index], _dest);
        set => throw new NotSupportedException("只读候选地址列表不支持修改。");
    }

    /// <summary>
    /// 查找首个匹配指定 Authority（协议+主机+端口）的前缀索引，避免创建 Uri 或拼接 URL。
    /// </summary>
    internal int IndexOfAuthority(string authority)
    {
        if (string.IsNullOrEmpty(authority))
            return -1;
        for (var i = 0; i < _prefixes.Length; i++)
        {
            var prefix = _prefixes[i];
            if (
                prefix.StartsWith(authority, StringComparison.OrdinalIgnoreCase)
                && (prefix.Length == authority.Length || prefix[authority.Length] == '/')
            )
                return i;
        }
        return -1;
    }

    public bool Contains(string item) => IndexOf(item) >= 0;

    public void CopyTo(string[] array, int arrayIndex)
    {
        ArgumentNullException.ThrowIfNull(array);
        if (arrayIndex < 0 || arrayIndex + _prefixes.Length > array.Length)
            throw new ArgumentOutOfRangeException(nameof(arrayIndex));
        for (var i = 0; i < _prefixes.Length; i++)
            array[arrayIndex + i] = Combine(_prefixes[i], _dest);
    }

    public IEnumerator<string> GetEnumerator()
    {
        for (var i = 0; i < _prefixes.Length; i++)
            yield return Combine(_prefixes[i], _dest);
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public int IndexOf(string item)
    {
        for (var i = 0; i < _prefixes.Length; i++)
        {
            if (string.Equals(Combine(_prefixes[i], _dest), item, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    public void Add(string item) => throw new NotSupportedException("只读候选地址列表不支持修改。");

    public void Clear() => throw new NotSupportedException("只读候选地址列表不支持修改。");

    public void Insert(int index, string item) => throw new NotSupportedException("只读候选地址列表不支持修改。");

    public bool Remove(string item) => throw new NotSupportedException("只读候选地址列表不支持修改。");

    public void RemoveAt(int index) => throw new NotSupportedException("只读候选地址列表不支持修改。");

    private static string Combine(string prefix, string dest)
    {
        var left = prefix.TrimEnd('/');
        var right = dest.TrimStart('/');
        if (left.Length == 0)
            return right;
        if (right.Length == 0)
            return left;
        return string.Concat(left, "/", right);
    }
}
