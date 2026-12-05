using System.Numerics;
using ABI.Models;
using Haiyu.ABI.XBox;
using Haiyu.ABI.XBox.Commons;
using Waves.Settings;

namespace Haiyu.ABI.Services;


/*
    Xbox 增强
    1. 自定义按键，关闭当前活动游戏，按下对应一个按键时，触发手柄震动，直到全部按下之后，等待2秒杀死当前焦点窗口
    2. 自定义按键，启动鼠标模拟
 
 */
public class XBoxService : IDisposable
{
    public XBoxController Controller { get; private set; }

    private readonly CancellationTokenSource _cts = new();
    private int _disposed;
    private Task? _pollTask;

    private const float LeftThumbDeadZone = 0.15f;
    private const int MouseSensitivity = 18;
    private const float RightThumbDeadZone = 0.2f;
    private const float ScrollSensitivity = 1.0f;
    private const int PollIntervalMs = 12;

    private System.Threading.SemaphoreSlim _slim = new(1, 1);
    private bool _isRuning = false;

    private readonly object _mouseButtonGate = new();
    private bool _xPressed;
    private bool _bPressed;

    private readonly IXboxSessionSource _sessionSource;

    public XboxSession[] GetSessions() => _sessionSource.GetSessions();

    public XBoxService(XBoxController xBoxController, IXboxSessionSource sessionSource)
    {
        Controller = xBoxController;
        _sessionSource = sessionSource;
        var token = _cts.Token;
        _pollTask = Task.Run(() => PollLoopAsync(token));
    }

    public async Task<RunResult> SetModelAsync(bool model)
    {
        await _slim.WaitAsync();
        try
        {
            lock (_mouseButtonGate)
            {
                ObjectDisposedException.ThrowIf(_disposed != 0, this);
                _isRuning = model;
                if (!model)
                    ReleasePressedMouseButtons();
            }
            return RunResult.Success;
        }
        catch (Exception ex)
        {
            return new(-1, ex.Message);
        }
        finally
        {
            _slim.Release();
        }
    }

    private async Task PollLoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var delay = PollIntervalMs;
                lock (_mouseButtonGate)
                {
                    if (!_isRuning || _disposed != 0)
                    {
                        ReleasePressedMouseButtons();
                        delay = 3000;
                    }
                    else if (!Controller.BoxTrigger || !Controller.IsConnected)
                    {
                        ReleasePressedMouseButtons();
                        delay = 10;
                    }
                    else
                    {
                        Vector2 left = Controller.LeftThumbstick.Value;
                        if (
                            Math.Abs(left.X) > LeftThumbDeadZone
                            || Math.Abs(left.Y) > LeftThumbDeadZone
                        )
                        {
                            int dx = (int)(left.X * MouseSensitivity);
                            int dy = (int)(-left.Y * MouseSensitivity);
                            if (dx != 0 || dy != 0)
                            {
                                RealKey.SendMouseMove(dx, dy);
                            }
                        }
                        Vector2 right = Controller.RightThumbstick.Value;
                        if (Math.Abs(right.Y) > RightThumbDeadZone)
                        {
                            int wheel = (int)(right.Y * ScrollSensitivity * RealKey.WHEEL_DELTA);
                            if (wheel != 0)
                            {
                                RealKey.SendMouseWheel(wheel);
                            }
                        }
                        UpdateMouseButtonState(Controller.X.Value, Controller.B.Value);
                    }
                }
                await Task.Delay(delay, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
        finally
        {
            ReleasePressedMouseButtons();
        }
    }

    private void UpdateMouseButtonState(bool xState, bool bState)
    {
        lock (_mouseButtonGate)
        {
            // 拒绝关闭/释放前已采样但尚未发送的按钮状态。
            xState &= _isRuning && _disposed == 0;
            bState &= _isRuning && _disposed == 0;
            if (xState && !_xPressed)
            {
                RealKey.SendMouseLeftDown();
                _xPressed = true;
            }
            else if (!xState && _xPressed)
            {
                RealKey.SendMouseLeftUp();
                _xPressed = false;
            }
            if (bState && !_bPressed)
            {
                RealKey.SendMouseRightDown();
                _bPressed = true;
            }
            else if (!bState && _bPressed)
            {
                RealKey.SendMouseRightUp();
                _bPressed = false;
            }
        }
    }

    private void ReleasePressedMouseButtons()
    {
        lock (_mouseButtonGate)
        {
            if (_xPressed)
            {
                RealKey.SendMouseLeftUp();
                _xPressed = false;
            }
            if (_bPressed)
            {
                RealKey.SendMouseRightUp();
                _bPressed = false;
            }
        }
    }

    /// <summary>
    /// 停止轮询循环。轮询线程持有 XInput P/Invoke 资源，
    /// 宿主进程退出时若不停止，进程终止路径上的调用会触发 fail-fast（0xC0000409）。
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _cts.Cancel();
        try
        {
            _pollTask?.GetAwaiter().GetResult();
        }
        finally
        {
            _cts.Dispose();
            ReleasePressedMouseButtons();
        }
    }
}
