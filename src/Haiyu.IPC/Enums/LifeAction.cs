namespace Haiyu.IPC.Enums;

public enum LifeAction : byte
{
    Snapshot = 0,
    Verify = 1,
    Pause = 2,
    Resume = 3,
    Cancel = 4,
    ExitIfIdle = 5,
    TaskStart = 6,
    TaskStop = 7,
    TaskInvoke = 8,
    TaskCancel = 9,
    TaskList = 10,
}
