namespace Haiyu.Guide.Controls;

/// <summary>
/// 由 <see cref="CompositionTarget.Rendering"/> 驱动的 5 通道（X、Y、Width、Height、CornerRadius）解析阻尼弹簧引擎。
/// 在动画中途快速切换步骤时保留当前速度，使聚光灯挖孔滑行与形变连贯顺滑；
/// 所有通道静止后立即自动解绑渲染回调，实现闲置 0% CPU/GPU 开销。
/// </summary>
internal sealed class GuideSpotlightSpringEngine
{
    private const double Stiffness = 280.0;
    private const double Damping = 26.0;
    private const double MaxDeltaSeconds = 1.0 / 30.0;
    private const double PositionEpsilon = 0.08;
    private const double VelocityEpsilon = 0.25;

    private double _x;
    private double _y;
    private double _width;
    private double _height;
    private double _cornerRadius;

    private double _targetX;
    private double _targetY;
    private double _targetWidth;
    private double _targetHeight;
    private double _targetCornerRadius;

    private double _velX;
    private double _velY;
    private double _velWidth;
    private double _velHeight;
    private double _velCornerRadius;

    private long _lastTimestamp;
    private bool _hasLastTime;
    private bool _isRunning;
    private bool _hasInitialized;

    public Rect CurrentRect => new(_x, _y, Math.Max(0.0, _width), Math.Max(0.0, _height));

    public double CurrentCornerRadius => _cornerRadius;

    public bool IsRunning => _isRunning;

    public event Action<Rect, double>? Updated;

    public event Action? Settled;

    public void SetTarget(Rect target, double cornerRadius, bool immediate = false)
    {
        double w = Math.Max(0.0, target.Width);
        double h = Math.Max(0.0, target.Height);
        double r = Math.Max(0.0, cornerRadius);

        _targetX = target.X;
        _targetY = target.Y;
        _targetWidth = w;
        _targetHeight = h;
        _targetCornerRadius = r;

        if (immediate || !_hasInitialized)
        {
            _hasInitialized = true;
            _x = _targetX;
            _y = _targetY;
            _width = w;
            _height = h;
            _cornerRadius = r;
            _velX = _velY = _velWidth = _velHeight = _velCornerRadius = 0.0;
            StopLoop();
            Updated?.Invoke(CurrentRect, _cornerRadius);
            Settled?.Invoke();
            return;
        }

        if (IsAtRest())
        {
            _x = _targetX;
            _y = _targetY;
            _width = _targetWidth;
            _height = _targetHeight;
            _cornerRadius = _targetCornerRadius;
            _velX = _velY = _velWidth = _velHeight = _velCornerRadius = 0.0;
            StopLoop();
            Updated?.Invoke(CurrentRect, _cornerRadius);
            Settled?.Invoke();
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
        _velX = _velY = _velWidth = _velHeight = _velCornerRadius = 0.0;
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
        IntegrateChannel(ref _width, ref _velWidth, _targetWidth, dt);
        IntegrateChannel(ref _height, ref _velHeight, _targetHeight, dt);
        IntegrateChannel(ref _cornerRadius, ref _velCornerRadius, _targetCornerRadius, dt);

        if (_width < 0.0) _width = 0.0;
        if (_height < 0.0) _height = 0.0;
        if (_cornerRadius < 0.0) _cornerRadius = 0.0;

        Updated?.Invoke(CurrentRect, _cornerRadius);

        if (IsAtRest())
        {
            _x = _targetX;
            _y = _targetY;
            _width = _targetWidth;
            _height = _targetHeight;
            _cornerRadius = _targetCornerRadius;
            _velX = _velY = _velWidth = _velHeight = _velCornerRadius = 0.0;
            StopLoop();
            Updated?.Invoke(CurrentRect, _cornerRadius);
            Settled?.Invoke();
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

        double d1;
        double v1;

        if (Math.Abs(zeta - 1.0) < 1e-4)
        {
            double exp = Math.Exp(-omega * dt);
            double a = velocity + omega * displacement;
            d1 = (displacement + a * dt) * exp;
            v1 = (velocity - omega * a * dt) * exp;
        }
        else if (zeta < 1.0)
        {
            double omegaD = omega * Math.Sqrt(1.0 - zeta * zeta);
            double exp = Math.Exp(-zeta * omega * dt);
            double sin = Math.Sin(omegaD * dt);
            double cos = Math.Cos(omegaD * dt);
            double b = (velocity + zeta * omega * displacement) / omegaD;

            d1 = exp * (displacement * cos + b * sin);
            v1 = exp
                * (
                    velocity * cos
                    - ((zeta * omega * velocity + Stiffness * displacement) / omegaD) * sin
                );
        }
        else
        {
            double root = omega * Math.Sqrt(zeta * zeta - 1.0);
            double r1 = -zeta * omega + root;
            double r2 = -zeta * omega - root;
            double c1 = (velocity - r2 * displacement) / (r1 - r2);
            double c2 = displacement - c1;
            double e1 = Math.Exp(r1 * dt);
            double e2 = Math.Exp(r2 * dt);

            d1 = c1 * e1 + c2 * e2;
            v1 = c1 * r1 * e1 + c2 * r2 * e2;
        }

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
            && Math.Abs(_targetWidth - _width) < PositionEpsilon
            && Math.Abs(_targetHeight - _height) < PositionEpsilon
            && Math.Abs(_targetCornerRadius - _cornerRadius) < PositionEpsilon
            && Math.Abs(_velX) < VelocityEpsilon
            && Math.Abs(_velY) < VelocityEpsilon
            && Math.Abs(_velWidth) < VelocityEpsilon
            && Math.Abs(_velHeight) < VelocityEpsilon
            && Math.Abs(_velCornerRadius) < VelocityEpsilon;
    }
}
