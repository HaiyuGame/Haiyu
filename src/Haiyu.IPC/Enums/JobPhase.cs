namespace Haiyu.IPC.Enums;

public enum JobPhase : byte
{
    Idle = 0,
    Running = 1,
    Paused = 2,
    Cancelling = 3,
    Cancelled = 4,
    Verified = 5,
    NeedsRepair = 6,
    Failed = 7,
}
