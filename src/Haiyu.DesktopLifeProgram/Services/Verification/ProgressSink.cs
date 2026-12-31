using Haiyu.IPC.Enums;
using Haiyu.IPC.Models;
using Waves.Core.Common;
using Waves.Core.Models.Enums;

namespace Haiyu.DesktopLifeProgram.Services.Verification;

internal sealed class ProgressSink(Action<long, long> report)
    : IProgress<(GameContextActionType, bool, long, string, long, long)>
{
    public void Report((GameContextActionType, bool, long, string, long, long) value) =>
        report(value.Item5, value.Item6);
}
