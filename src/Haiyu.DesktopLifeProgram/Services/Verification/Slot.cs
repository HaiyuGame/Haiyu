using Haiyu.IPC.Enums;
using Haiyu.IPC.Models;
using Waves.Core.Common;
using Waves.Core.Models.Enums;

namespace Haiyu.DesktopLifeProgram.Services.Verification;

internal sealed class Slot(string key)
{
    public JobState Status = new(key, Guid.Empty, JobPhase.Idle, 0, 0);
    public DownloadState? Control;
    public Task Worker = Task.CompletedTask;
}
