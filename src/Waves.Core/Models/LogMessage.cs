namespace Waves.Core.Models;

public partial class LogMessage
{
    public DateTime DateTime { get; set; }

    public string Message { get; set; }

    /// <summary>
    /// 仅查询用
    /// </summary>
    public string Type { get; set; }
}

public partial class LogFileHeader
{
    public string FileName { get; set; }

    public string FilePath { get; set; }
}
