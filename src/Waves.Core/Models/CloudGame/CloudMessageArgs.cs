namespace Waves.Core.Models.CloudGame;

public class CloudMessageArgs
{
    internal CloudMessageArgs() { }

    public CloudCoreType Type { get; }
    
    [System.Text.Json.Serialization.JsonInclude]
    public string Message { get; internal set; }
    
    public DateTime Time { get; }
    
    [System.Text.Json.Serialization.JsonInclude]
    public BrowserSessionLaunchOptions QueueResult { get; internal set; }

    [System.Text.Json.Serialization.JsonInclude]
    public bool IsLaunched { get;internal set;  }

    /// <summary>
    /// 是否排队
    /// </summary>
    [System.Text.Json.Serialization.JsonInclude]
    public bool IsQueue { get; internal set; }

    /// <summary>
    /// 排队人数
    /// </summary>
    [System.Text.Json.Serialization.JsonInclude]
    public int QueueQty { get; internal set; }

    /// <summary>
    /// 预计排队时间
    /// </summary>
    [System.Text.Json.Serialization.JsonInclude]
    public double QueueTime { get; internal set; }



    /// <summary>
    /// 当前使用节点
    /// </summary>
    [System.Text.Json.Serialization.JsonInclude]
    public string CurrentRegion { get; internal set; }

    /// <summary>
    /// 当前排队通道
    /// </summary>
    [System.Text.Json.Serialization.JsonInclude]
    public uint PayType { get; internal set; }

    [System.Text.Json.Serialization.JsonConstructor]
    public CloudMessageArgs(CloudCoreType type)
    {
        Type = type;
        Time = DateTime.Now;
    }

    internal CloudMessageArgs(CloudCoreType type, DateTime time)
    {
        Type = type;
        Time = time;
    }

    /// <summary>创建仅携带提示文本的云游戏消息事件。</summary>
    public static CloudMessageArgs CreateMessage(string message) =>
        new(CloudCoreType.Message) { Message = message };
}