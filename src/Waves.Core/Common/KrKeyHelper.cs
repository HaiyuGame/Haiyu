namespace Waves.Core.Common;

public static class KrKeyHelper
{
    /// <summary>
    /// 异或加密，key99
    /// </summary>
    /// <param name="data"></param>
    /// <param name="xorKey"></param>
    /// <returns></returns>
    public static byte[]? Xor(byte[] data, byte xorKey)
    {
        if (data == null)
        {
            return null;
        }
        if (data.Length == 0)
        {
            return data;
        }
        byte[] array = new byte[data.Length];
        for (int i = 0; i < array.Length; i++)
        {
            array[i] = (byte)(data[i] ^ xorKey);
        }
        return array;
    }

    /// <summary>
    /// 网页密钥异或加密
    /// </summary>
    /// <param name="data"></param>
    /// <param name="xorKey"></param>
    /// <returns></returns>
    public static string Xor(string data, int xorKey)
    {
        StringBuilder decryptedCode = new StringBuilder();

        foreach (char c in data)
        {
            char decryptedChar = (char)((int)c ^ xorKey);
            decryptedCode.Append(decryptedChar);
        }

        return decryptedCode.ToString();
    }

    /// <summary>
    /// 鸣潮 ELog 日志加密的双字节 key：
    /// 写入时按明文字节奇偶选择 key 异或；两个 key 均为奇数，XOR 必然翻转字节奇偶，
    /// 因此解密时按密文字节奇偶反查即可与加密互逆。
    /// </summary>
    private const byte ELogKeyEven = 0xA5; // 明文偶数字节使用的 key
    private const byte ELogKeyOdd = 0xEF;  // 明文奇数字节使用的 key

    /// <summary>
    /// 判断是否以 UTF-8 BOM（EF BB BF）开头。
    /// </summary>
    private static bool HasUtf8Bom(ReadOnlySpan<byte> data) =>
        data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF;

    /// <summary>
    /// 判断前 3 字节是否为鸣潮 ELog 轮转加密可能产生的 4 种 BOM 头：
    /// 游戏在日志轮转时会对 3 字节 UTF-8 BOM 缓冲区原地重复加密，产生 4 周期循环：
    /// 1x: 00 54 50, 2x: A5 F1 F5, 3x: 4A 1E 1A, 4x: EF BB BF（与明文 BOM 碰撞）。
    /// </summary>
    private static bool IsKnownELogBomHeader(ReadOnlySpan<byte> data) =>
        data.Length >= 3 && (
            (data[0] == 0x00 && data[1] == 0x54 && data[2] == 0x50) ||
            (data[0] == 0xA5 && data[1] == 0xF1 && data[2] == 0xF5) ||
            (data[0] == 0x4A && data[1] == 0x1E && data[2] == 0x1A) ||
            (data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
        );

    /// <summary>
    /// 检查 BOM 之后的首行（最多 256 字节，截断至首个 \r 或 \n）是否包含有效的 Log file open 标记：
    /// 非轮转日志以 "Log file open" 开头；轮转日志以时间戳/线程前缀 "[" 开头并包含 "Log file open"。
    /// </summary>
    private static bool HasValidLogOpenHeader(ReadOnlySpan<byte> body)
    {
        var maxLen = Math.Min(body.Length, 256);
        var line = body[..maxLen];
        var newlineIdx = line.IndexOfAny((byte)'\r', (byte)'\n');
        if (newlineIdx >= 0)
        {
            line = line[..newlineIdx];
        }
        return line.StartsWith("Log file open"u8) ||
               (line.Length > 0 && line[0] == (byte)'[' && line.IndexOf("Log file open"u8) >= 0);
    }

    /// <summary>
    /// 判断 Client*.log 内容是否为 ELog 加密状态：
    /// 明文日志以 UTF-8 BOM（EF BB BF）开头且首行包含有效的 Log file open 标记；
    /// 轮转第 4 次时加密后的 BOM 头也会碰撞为 EF BB BF，因此必须同时校验首行正文。
    /// </summary>
    /// <param name="data">日志文件头部字节（至少 3 字节）</param>
    public static bool IsELogEncrypted(ReadOnlySpan<byte> data)
    {
        if (data.Length < 3)
        {
            return false;
        }
        if (HasUtf8Bom(data))
        {
            return data.Length > 3 && !HasValidLogOpenHeader(data[3..]);
        }
        return true;
    }

    /// <summary>
    /// 解密鸣潮 ELog 日志内容（加密时必须按明文字节奇偶使用相反的 key 表）：
    /// 密文偶数字节（含 0x00）对应明文奇数字节，使用 0xEF；密文奇数字节使用 0xA5。
    /// 若前 3 字节命中轮转产生的 4 种已知 BOM 头，则直接规范化还原为 UTF-8 BOM，
    /// 并仅对第 3 字节起的正文执行异或解密。
    /// </summary>
    /// <remarks>
    /// key 变更后的定位方式：
    /// 加密函数的代码特征码（Operand 通配）为
    /// <c>48 85 D2 0F 84 ? ? ? ? 55 56 41 56 48 83 EC 20 49 8B E8</c>，
    /// 在新版本二进制中用该特征码定位加密函数，函数体内形如
    /// <c>xor al, byte_xxx[reg &amp; 1]</c> 的查表异或所引用的两个常量即为新 key：
    /// 表首项作用于明文偶数字节，第二项作用于明文奇数字节。
    /// </remarks>
    public static byte[] TransformELog(ReadOnlySpan<byte> data)
    {
        var result = new byte[data.Length];
        var startIndex = 0;
        if (IsKnownELogBomHeader(data))
        {
            result[0] = 0xEF;
            result[1] = 0xBB;
            result[2] = 0xBF;
            startIndex = 3;
        }
        for (var i = startIndex; i < data.Length; i++)
        {
            var b = data[i];
            result[i] = (byte)(b ^ ((b & 1) == 0 ? ELogKeyOdd : ELogKeyEven));
        }
        return result;
    }

    /// <summary>
    /// 校验解密结果是否为有效的明文日志：
    /// 明文日志必须以 UTF-8 BOM 开头，且 BOM 之后的全部内容为合法 UTF-8 文本。
    /// 同时校验客户端首行包含 Log file open 标记（兼容带时间戳/线程前缀的轮转日志）；
    /// 仅有 BOM 和合法 UTF-8 无法排除错误 key 恰好把纯 ASCII 日志转换成另一段合法 UTF-8 的情况。
    /// </summary>
    /// <param name="decrypted">解密后的完整内容</param>
    /// <returns>true = 有效明文；false = key 不匹配或内容损坏</returns>
    public static bool IsValidDecryptedLog(ReadOnlySpan<byte> decrypted)
    {
        if (decrypted.Length < 4)
        {
            return false;
        }
        if (!HasUtf8Bom(decrypted))
        {
            return false;
        }
        if (!HasValidLogOpenHeader(decrypted[3..]))
            return false;
        try
        {
            // 严格模式：任何非法 UTF-8 序列（延续字节缺失/超长编码/孤立续字节）都抛异常
            _ = StrictUtf8.GetCharCount(decrypted[3..]);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    /// <summary>严格 UTF-8 解码器（非法序列抛异常而非替换）</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
}
