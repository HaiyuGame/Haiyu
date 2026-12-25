namespace Haiyu.DynamicIsland.Controls;

/// <summary>
/// 由 <see cref="CompositionTarget.Rendering"/> 驱动的三通道（宽度、高度、圆角）阻尼弹簧积分器。
/// 在动画中途更新目标值时会保留当前速度，使快速状态切换保持连贯顺滑。
/// </summary>
internal sealed class SpringMorphEngine
{
    private const double Stiffness = 300.0;
    private const double Damping = 24.5;
    private const double MaxDeltaSeconds = 1.0 / 30.0;
    private const double PositionEpsilon = 0.08;
    private const double VelocityEpsilon = 0.25;

    private double _width;
    private double _height;
    private double _cornerRadius;

    private double _targetWidth;
    private double _targetHeight;
    private double _targetCornerRadius;

    private double _velWidth;
    private double _velHeight;
    private double _velCornerRadius;

    private long _lastTimestamp;
    private bool _hasLastTime;
    private bool _isRunning;
    private bool _hasInitialized;

    public double CurrentWidth => _width;
    public double CurrentHeight => _height;
    public double CurrentCornerRadius => _cornerRadius;
    public double TargetWidth => _targetWidth;
    public double TargetHeight => _targetHeight;
    public double TargetCornerRadius => _targetCornerRadius;
    public bool IsRunning => _isRunning;

    public event Action<double, double, double>? Updated;
    public event Action? Settled;

    public void SetTarget(double width, double height, double cornerRadius, bool immediate = false)
    {
        width = Math.Max(0.0, width);
        height = Math.Max(0.0, height);
        cornerRadius = Math.Max(0.0, cornerRadius);

        _targetWidth = width;
        _targetHeight = height;
        _targetCornerRadius = cornerRadius;

        if (immediate || !_hasInitialized)
        {
            _hasInitialized = true;
            _width = width;
            _height = height;
            _cornerRadius = cornerRadius;
            _velWidth = 0.0;
            _velHeight = 0.0;
            _velCornerRadius = 0.0;
            StopLoop();
            Updated?.Invoke(_width, _height, _cornerRadius);
            Settled?.Invoke();
            return;
        }

        if (IsAtRest())
        {
            _width = _targetWidth;
            _height = _targetHeight;
            _cornerRadius = _targetCornerRadius;
            _velWidth = 0.0;
            _velHeight = 0.0;
            _velCornerRadius = 0.0;
            StopLoop();
            Updated?.Invoke(_width, _height, _cornerRadius);
            Settled?.Invoke();
            return;
        }

        StartLoop();
    }

    public void Stop()
    {
        StopLoop();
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
        // 禁止将 `e` 强转为 RenderingEventArgs：在 Native AOT + 裁剪模式下，
        // CsWinRT 的 EventHandler<object> 可能不保留该类型投影，会导致 `e is not RenderingEventArgs` 每帧静默返回。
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

        IntegrateChannel(ref _width, ref _velWidth, _targetWidth, dt);
        IntegrateChannel(ref _height, ref _velHeight, _targetHeight, dt);
        IntegrateChannel(ref _cornerRadius, ref _velCornerRadius, _targetCornerRadius, dt);

        if (_width < 0.0) _width = 0.0;
        if (_height < 0.0) _height = 0.0;
        if (_cornerRadius < 0.0) _cornerRadius = 0.0;

        Updated?.Invoke(_width, _height, _cornerRadius);

        if (IsAtRest())
        {
            _width = _targetWidth;
            _height = _targetHeight;
            _cornerRadius = _targetCornerRadius;
            _velWidth = 0.0;
            _velHeight = 0.0;
            _velCornerRadius = 0.0;
            StopLoop();
            Updated?.Invoke(_width, _height, _cornerRadius);
            Settled?.Invoke();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void IntegrateChannel(ref double value, ref double velocity, double target, double dt)
    {
        // 阻尼谐振子的半隐式欧拉积分。
        double displacement = target - value;
        double acceleration = displacement * Stiffness - velocity * Damping;
        velocity += acceleration * dt;
        value += velocity * dt;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsAtRest()
    {
        return Math.Abs(_targetWidth - _width) < PositionEpsilon
            && Math.Abs(_targetHeight - _height) < PositionEpsilon
            && Math.Abs(_targetCornerRadius - _cornerRadius) < PositionEpsilon
            && Math.Abs(_velWidth) < VelocityEpsilon
            && Math.Abs(_velHeight) < VelocityEpsilon
            && Math.Abs(_velCornerRadius) < VelocityEpsilon;
    }
}
