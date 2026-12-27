using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Waves.Api.Models.Messanger;

namespace Waves.Api.Models;

public class SystemMessagerModel
{
    public SystemMessagerModel()
    {
        this.Time = DateTime.Now;
    }

    public DateTime Time
    {
        get => field;
        set
        {
            field = value;
            this.TimeString = value.ToString("HH:mm:ss");
        }
    }

    public string TimeString { get; set; }

    /// <summary>
    /// 可选消息标题，为空时按级别显示默认标题。
    /// </summary>
    public string? Title { get; set; }

    public string Message { get; set; }

    /// <summary>
    /// 消息严重级别，默认普通信息，兼容既有调用方。
    /// </summary>
    public SystemMessageLevel Level { get; set; } = SystemMessageLevel.Info;

    /// <summary>
    /// 延迟关闭，0为不关闭
    /// </summary>
    public double Delay { get; set; }

    public IRelayCommand RemoveCommand =>
        new RelayCommand(() => WeakReferenceMessenger.Default.Send<SystemMessageClose>(new(this)));
}
