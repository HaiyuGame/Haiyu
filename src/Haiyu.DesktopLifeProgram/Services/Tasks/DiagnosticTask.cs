using Waves.Core.Contracts.Tasks;
using Waves.Core.Services.Tasks;

namespace Haiyu.DesktopLifeProgram.Services.Tasks;

// 隔离实例只验证定时器和管道，不加载用户配置。
internal sealed class DiagnosticTask : TimedTaskServiceBase, ITaskName
{
    public DiagnosticTask()
        : base(new(), new())
    {
        TargetTime = new TimeOnly(8, 0);
    }

    public string Guid => "diagnostic";
    public string DisplayName => "调度自检";
    public string Description => "检查异步任务生命周期";
    public string Note => "Diagnostic";

    public override Task InvokeAsync(CancellationToken token = default) => Task.Delay(150, token);
}
