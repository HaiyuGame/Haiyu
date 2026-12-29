namespace Haiyu.Guide.Controls;

/// <summary>
/// 由 <see cref="CompositionTarget.Rendering"/> 驱动的 2 通道（X、Y）解析阻尼弹簧引擎，
/// 用于驱动指引浮窗卡片以略慢于聚光灯的阻尼节奏平滑跟随，营造细腻的视觉层次感。
/// </summary>
internal sealed class GuideCardSpringEngine
{
    private const double Stiffness = 240.0;
    private const double Damping = 25.0;
    private const double MaxDeltaSeconds = 1.0 / 30.0;
    private const double PositionEpsilon = 0.08;
    private const double VelocityEpsilon = 0.25;

    private double _x;
    private double _y;
    private double _targetX;
    private double _targetY;
    private double _velX;
    private double _velY;
    private long _lastTimestamp;
    private bool _hasLastTime;
    private bool _isRunning;
    private bool _hasInitialized;

    public event Action<double, double>? Updated;

    public void SetTarget(double x, double y, bool immediate = false)
    {
        _targetX = x;
        _targetY = y;

        if (immediate || !_hasInitialized)
        {
            _hasInitialized = true;
            _x = x;
            _y = y;
            _velX = _velY = 0.0;
            StopLoop();
            Updated?.Invoke(_x, _y);
            return;
        }

        if (IsAtRest())
        {
            _x = _targetX;
            _y = _targetY;
            _velX = _velY = 0.0;
            StopLoop();
            Updated?.Invoke(_x, _y);
            return;
        }

        StartLoop();
    }

    public void Stop()
    {
        StopLoop();
    }

    public void Reset()
    {
        StopLoop();
        _hasInitialized = false;
        _velX = _velY = 0.0;
    }

    private void StartLoop()
    {
        if (_isRunning)
        {
            return;
        }

        _isRunning = true;
        _hasLastTime = false;
        CompositionTarget.Rendering += OnRendering;
    }

    private void StopLoop()
    {
        if (!_isRunning)
        {
            return;
        }

        _isRunning = false;
        _hasLastTime = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, object e)
    {
        long now = Stopwatch.GetTimestamp();
        double dt;
        if (!_hasLastTime)
        {
            _hasLastTime = true;
            _lastTimestamp = now;
            dt = 1.0 / 60.0;
        }
        else
        {
            dt = (now - _lastTimestamp) / (double)Stopwatch.Frequency;
            _lastTimestamp = now;
            if (dt <= 0.0)
            {
                return;
            }
            if (dt > MaxDeltaSeconds)
            {
                dt = MaxDeltaSeconds;
            }
        }

        IntegrateChannel(ref _x, ref _velX, _targetX, dt);
        IntegrateChannel(ref _y, ref _velY, _targetY, dt);

        Updated?.Invoke(_x, _y);

        if (IsAtRest())
        {
            _x = _targetX;
            _y = _targetY;
            _velX = _velY = 0.0;
            StopLoop();
            Updated?.Invoke(_x, _y);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void IntegrateChannel(
        ref double value,
        ref double velocity,
        double target,
        double dt
    )
    {
        const double PositionEps = 1e-3;
        const double VelocityEps = 1e-2;

        double displacement = value - target;
        if (Math.Abs(displacement) <= PositionEps && Math.Abs(velocity) <= VelocityEps)
        {
            value = target;
            velocity = 0.0;
            return;
        }

        double omega = Math.Sqrt(Stiffness);
        double zeta = Damping / (2.0 * omega);
        double omegaD = omega * Math.Sqrt(Math.Max(1e-6, 1.0 - zeta * zeta));
        double exp = Math.Exp(-zeta * omega * dt);
        double sin = Math.Sin(omegaD * dt);
        double cos = Math.Cos(omegaD * dt);
        double b = (velocity + zeta * omega * displacement) / omegaD;

        double d1 = exp * (displacement * cos + b * sin);
        double v1 = exp
            * (
                velocity * cos
                - ((zeta * omega * velocity + Stiffness * displacement) / omegaD) * sin
            );

        if (Math.Abs(d1) <= PositionEps && Math.Abs(v1) <= VelocityEps)
        {
            value = target;
            velocity = 0.0;
        }
        else
        {
            value = target + d1;
            velocity = v1;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsAtRest()
    {
        return Math.Abs(_targetX - _x) < PositionEpsilon
            && Math.Abs(_targetY - _y) < PositionEpsilon
            && Math.Abs(_velX) < VelocityEpsilon
            && Math.Abs(_velY) < VelocityEpsilon;
    }
}
