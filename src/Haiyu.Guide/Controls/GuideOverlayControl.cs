using Haiyu.Guide.Models;
using Haiyu.Guide.Services;

namespace Haiyu.Guide.Controls;

/// <summary>
/// 旗舰级全窗口聚光灯操作指引覆盖层控件。
/// 使用预分配的 <see cref="PathGeometry"/>（<see cref="FillRule.EvenOdd"/>）配合 5 通道解析阻尼弹簧引擎
/// 驱动圆角/胶囊/圆形挖孔的零 GC 平滑形变，并通过 2 通道弹簧与 Composition 光晕/涟漪呈现精致交互。
/// 控件本身零业务逻辑依赖，关闭或卸载时立即释放全部动画与事件订阅。
/// </summary>
[TemplatePart(Name = PartRootGrid, Type = typeof(Grid))]
[TemplatePart(Name = PartScrimPath, Type = typeof(Microsoft.UI.Xaml.Shapes.Path))]
[TemplatePart(Name = PartHaloRing, Type = typeof(Border))]
[TemplatePart(Name = PartFocusRing, Type = typeof(Border))]
[TemplatePart(Name = PartRippleRing, Type = typeof(Border))]
[TemplatePart(Name = PartCardShadowHost, Type = typeof(Grid))]
[TemplatePart(Name = PartCardSurface, Type = typeof(Grid))]
[TemplatePart(Name = PartStepsListView, Type = typeof(ListView))]
[TemplatePart(Name = PartFlowTabsListView, Type = typeof(ListViewBase))]
public sealed partial class GuideOverlayControl : Control
{
    private const string PartRootGrid = "PART_RootGrid";
    private const string PartScrimPath = "PART_ScrimPath";
    private const string PartHaloRing = "PART_HaloRing";
    private const string PartFocusRing = "PART_FocusRing";
    private const string PartRippleRing = "PART_RippleRing";
    private const string PartCardShadowHost = "PART_CardShadowHost";
    private const string PartCardSurface = "PART_CardSurface";
    private const string PartStepsListView = "PART_StepsListView";
    private const string PartFlowTabsListView = "PART_FlowTabsListView";

    private const double SafeHorizontalMargin = 16.0;
    private const double SafeTopMargin = 58.0; // 避让顶部 48px 标题栏拖动区
    private const double SafeBottomMargin = 16.0;
    private const double CardGap = 16.0;
    private const double HaloOutset = 3.0;

    private readonly GuideSpotlightSpringEngine _spotlightSpring = new();
    private readonly GuideCardSpringEngine _cardSpring = new();

    private Grid? _rootGrid;
    private Microsoft.UI.Xaml.Shapes.Path? _scrimPath;
    private Border? _haloRing;
    private Border? _focusRing;
    private Border? _rippleRing;
    private Grid? _cardShadowHost;
    private Grid? _cardSurface;
    private ListView? _stepsListView;
    private ListViewBase? _flowTabsListView;

    // 预分配的挖孔几何对象，动画帧内仅原地修改坐标与圆弧半径，零 GC 分配。
    private PathGeometry? _scrimGeometry;
    private PathFigure? _outerFigure;
    private LineSegment? _outerTopRight;
    private LineSegment? _outerBottomRight;
    private LineSegment? _outerBottomLeft;
    private LineSegment? _outerTopLeft;

    private PathFigure? _holeFigure;
    private LineSegment? _holeTop;
    private ArcSegment? _holeTopRightArc;
    private LineSegment? _holeRight;
    private ArcSegment? _holeBottomRightArc;
    private LineSegment? _holeBottom;
    private ArcSegment? _holeBottomLeftArc;
    private LineSegment? _holeLeft;
    private ArcSegment? _holeTopLeftArc;

    private FrameworkElement? _trackedAnchor;
    private Rect _lastAnchorBounds;
    private Rect _currentTargetRect;
    private double _currentTargetCornerRadius;
    private bool _hasTargetHighlight;
    private bool _isHaloAnimating;
    private bool _suppressArrivalRipple;
    private bool _isSyncingFlowTab;
    private bool _isSyncingStep;
    private long _transitionVersion;

    #region DependencyProperties

    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(
        nameof(IsOpen),
        typeof(bool),
        typeof(GuideOverlayControl),
        new PropertyMetadata(false, OnIsOpenChanged)
    );

    public bool IsOverviewExpanded
    {
        get => (bool)GetValue(IsOverviewExpandedProperty);
        set => SetValue(IsOverviewExpandedProperty, value);
    }

    public static readonly DependencyProperty IsOverviewExpandedProperty =
        DependencyProperty.Register(
            nameof(IsOverviewExpanded),
            typeof(bool),
            typeof(GuideOverlayControl),
            new PropertyMetadata(false, OnOverviewExpandedChanged)
        );

    public Visibility OverviewExpandedVisibility
    {
        get => (Visibility)GetValue(OverviewExpandedVisibilityProperty);
        private set => SetValue(OverviewExpandedVisibilityProperty, value);
    }

    public static readonly DependencyProperty OverviewExpandedVisibilityProperty =
        DependencyProperty.Register(
            nameof(OverviewExpandedVisibility),
            typeof(Visibility),
            typeof(GuideOverlayControl),
            new PropertyMetadata(Visibility.Collapsed)
        );

    public string? CurrentAnchorId
    {
        get => (string?)GetValue(CurrentAnchorIdProperty);
        set => SetValue(CurrentAnchorIdProperty, value);
    }

    public static readonly DependencyProperty CurrentAnchorIdProperty = DependencyProperty.Register(
        nameof(CurrentAnchorId),
        typeof(string),
        typeof(GuideOverlayControl),
        new PropertyMetadata(null, OnStepTargetChanged)
    );

    public GuidePlacement PreferredPlacement
    {
        get => (GuidePlacement)GetValue(PreferredPlacementProperty);
        set => SetValue(PreferredPlacementProperty, value);
    }

    public static readonly DependencyProperty PreferredPlacementProperty =
        DependencyProperty.Register(
            nameof(PreferredPlacement),
            typeof(GuidePlacement),
            typeof(GuideOverlayControl),
            new PropertyMetadata(GuidePlacement.Auto, OnStepTargetChanged)
        );

    public double HighlightPadding
    {
        get => (double)GetValue(HighlightPaddingProperty);
        set => SetValue(HighlightPaddingProperty, value);
    }

    public static readonly DependencyProperty HighlightPaddingProperty =
        DependencyProperty.Register(
            nameof(HighlightPadding),
            typeof(double),
            typeof(GuideOverlayControl),
            new PropertyMetadata(8.0, OnStepTargetChanged)
        );

    public double HighlightCornerRadius
    {
        get => (double)GetValue(HighlightCornerRadiusProperty);
        set => SetValue(HighlightCornerRadiusProperty, value);
    }

    public static readonly DependencyProperty HighlightCornerRadiusProperty =
        DependencyProperty.Register(
            nameof(HighlightCornerRadius),
            typeof(double),
            typeof(GuideOverlayControl),
            new PropertyMetadata(10.0, OnStepTargetChanged)
        );

    public GuideHighlightShape HighlightShape
    {
        get => (GuideHighlightShape)GetValue(HighlightShapeProperty);
        set => SetValue(HighlightShapeProperty, value);
    }

    public static readonly DependencyProperty HighlightShapeProperty = DependencyProperty.Register(
        nameof(HighlightShape),
        typeof(GuideHighlightShape),
        typeof(GuideOverlayControl),
        new PropertyMetadata(GuideHighlightShape.RoundedRectangle, OnStepTargetChanged)
    );

    public string FlowTitle
    {
        get => (string)GetValue(FlowTitleProperty);
        set => SetValue(FlowTitleProperty, value);
    }

    public static readonly DependencyProperty FlowTitleProperty = DependencyProperty.Register(
        nameof(FlowTitle),
        typeof(string),
        typeof(GuideOverlayControl),
        new PropertyMetadata(string.Empty)
    );

    public string StepBadgeText
    {
        get => (string)GetValue(StepBadgeTextProperty);
        set => SetValue(StepBadgeTextProperty, value);
    }

    public static readonly DependencyProperty StepBadgeTextProperty = DependencyProperty.Register(
        nameof(StepBadgeText),
        typeof(string),
        typeof(GuideOverlayControl),
        new PropertyMetadata("00 / 00")
    );

    public string StepTitle
    {
        get => (string)GetValue(StepTitleProperty);
        set => SetValue(StepTitleProperty, value);
    }

    public static readonly DependencyProperty StepTitleProperty = DependencyProperty.Register(
        nameof(StepTitle),
        typeof(string),
        typeof(GuideOverlayControl),
        new PropertyMetadata(string.Empty, OnCardLayoutPropertyChanged)
    );

    public string StepDescription
    {
        get => (string)GetValue(StepDescriptionProperty);
        set => SetValue(StepDescriptionProperty, value);
    }

    public static readonly DependencyProperty StepDescriptionProperty = DependencyProperty.Register(
        nameof(StepDescription),
        typeof(string),
        typeof(GuideOverlayControl),
        new PropertyMetadata(string.Empty, OnCardLayoutPropertyChanged)
    );

    public string StepTip
    {
        get => (string)GetValue(StepTipProperty);
        set => SetValue(StepTipProperty, value);
    }

    public static readonly DependencyProperty StepTipProperty = DependencyProperty.Register(
        nameof(StepTip),
        typeof(string),
        typeof(GuideOverlayControl),
        new PropertyMetadata(string.Empty, OnCardLayoutPropertyChanged)
    );

    public bool HasStepTip
    {
        get => (bool)GetValue(HasStepTipProperty);
        set => SetValue(HasStepTipProperty, value);
    }

    public static readonly DependencyProperty HasStepTipProperty = DependencyProperty.Register(
        nameof(HasStepTip),
        typeof(bool),
        typeof(GuideOverlayControl),
        new PropertyMetadata(false, OnHasStepTipChanged)
    );

    public Visibility HasStepTipVisibility
    {
        get => (Visibility)GetValue(HasStepTipVisibilityProperty);
        private set => SetValue(HasStepTipVisibilityProperty, value);
    }

    public static readonly DependencyProperty HasStepTipVisibilityProperty =
        DependencyProperty.Register(
            nameof(HasStepTipVisibility),
            typeof(Visibility),
            typeof(GuideOverlayControl),
            new PropertyMetadata(Visibility.Collapsed)
        );

    public string StepIconGlyph
    {
        get => (string)GetValue(StepIconGlyphProperty);
        set => SetValue(StepIconGlyphProperty, value);
    }

    public static readonly DependencyProperty StepIconGlyphProperty = DependencyProperty.Register(
        nameof(StepIconGlyph),
        typeof(string),
        typeof(GuideOverlayControl),
        new PropertyMetadata("\uE946")
    );

    public bool CanGoPrevious
    {
        get => (bool)GetValue(CanGoPreviousProperty);
        set => SetValue(CanGoPreviousProperty, value);
    }

    public static readonly DependencyProperty CanGoPreviousProperty = DependencyProperty.Register(
        nameof(CanGoPrevious),
        typeof(bool),
        typeof(GuideOverlayControl),
        new PropertyMetadata(false)
    );

    public bool HasMultipleFlows
    {
        get => (bool)GetValue(HasMultipleFlowsProperty);
        set => SetValue(HasMultipleFlowsProperty, value);
    }

    public static readonly DependencyProperty HasMultipleFlowsProperty =
        DependencyProperty.Register(
            nameof(HasMultipleFlows),
            typeof(bool),
            typeof(GuideOverlayControl),
            new PropertyMetadata(false, OnHasMultipleFlowsChanged)
        );

    public Visibility MultipleFlowsVisibility
    {
        get => (Visibility)GetValue(MultipleFlowsVisibilityProperty);
        private set => SetValue(MultipleFlowsVisibilityProperty, value);
    }

    public static readonly DependencyProperty MultipleFlowsVisibilityProperty =
        DependencyProperty.Register(
            nameof(MultipleFlowsVisibility),
            typeof(Visibility),
            typeof(GuideOverlayControl),
            new PropertyMetadata(Visibility.Collapsed)
        );

    public string PrimaryActionText
    {
        get => (string)GetValue(PrimaryActionTextProperty);
        set => SetValue(PrimaryActionTextProperty, value);
    }

    public static readonly DependencyProperty PrimaryActionTextProperty =
        DependencyProperty.Register(
            nameof(PrimaryActionText),
            typeof(string),
            typeof(GuideOverlayControl),
            new PropertyMetadata("下一步")
        );

    public string OverviewToggleText
    {
        get => (string)GetValue(OverviewToggleTextProperty);
        set => SetValue(OverviewToggleTextProperty, value);
    }

    public static readonly DependencyProperty OverviewToggleTextProperty =
        DependencyProperty.Register(
            nameof(OverviewToggleText),
            typeof(string),
            typeof(GuideOverlayControl),
            new PropertyMetadata("步骤总览")
        );

    public IEnumerable? StepsSource
    {
        get => (IEnumerable?)GetValue(StepsSourceProperty);
        set => SetValue(StepsSourceProperty, value);
    }

    public static readonly DependencyProperty StepsSourceProperty = DependencyProperty.Register(
        nameof(StepsSource),
        typeof(IEnumerable),
        typeof(GuideOverlayControl),
        new PropertyMetadata(null)
    );

    public IEnumerable? FlowTabsSource
    {
        get => (IEnumerable?)GetValue(FlowTabsSourceProperty);
        set => SetValue(FlowTabsSourceProperty, value);
    }

    public static readonly DependencyProperty FlowTabsSourceProperty = DependencyProperty.Register(
        nameof(FlowTabsSource),
        typeof(IEnumerable),
        typeof(GuideOverlayControl),
        new PropertyMetadata(null)
    );

    public object? SelectedFlowTab
    {
        get => GetValue(SelectedFlowTabProperty);
        set => SetValue(SelectedFlowTabProperty, value);
    }

    public static readonly DependencyProperty SelectedFlowTabProperty = DependencyProperty.Register(
        nameof(SelectedFlowTab),
        typeof(object),
        typeof(GuideOverlayControl),
        new PropertyMetadata(null, OnSelectedFlowTabChanged)
    );

    public object? SelectedStep
    {
        get => GetValue(SelectedStepProperty);
        set => SetValue(SelectedStepProperty, value);
    }

    public static readonly DependencyProperty SelectedStepProperty = DependencyProperty.Register(
        nameof(SelectedStep),
        typeof(object),
        typeof(GuideOverlayControl),
        new PropertyMetadata(null, OnSelectedStepChanged)
    );

    public ICommand? NextStepCommand
    {
        get => (ICommand?)GetValue(NextStepCommandProperty);
        set => SetValue(NextStepCommandProperty, value);
    }

    public static readonly DependencyProperty NextStepCommandProperty = DependencyProperty.Register(
        nameof(NextStepCommand),
        typeof(ICommand),
        typeof(GuideOverlayControl),
        new PropertyMetadata(null)
    );

    public ICommand? PreviousStepCommand
    {
        get => (ICommand?)GetValue(PreviousStepCommandProperty);
        set => SetValue(PreviousStepCommandProperty, value);
    }

    public static readonly DependencyProperty PreviousStepCommandProperty =
        DependencyProperty.Register(
            nameof(PreviousStepCommand),
            typeof(ICommand),
            typeof(GuideOverlayControl),
            new PropertyMetadata(null)
        );

    public ICommand? JumpToStepCommand
    {
        get => (ICommand?)GetValue(JumpToStepCommandProperty);
        set => SetValue(JumpToStepCommandProperty, value);
    }

    public static readonly DependencyProperty JumpToStepCommandProperty =
        DependencyProperty.Register(
            nameof(JumpToStepCommand),
            typeof(ICommand),
            typeof(GuideOverlayControl),
            new PropertyMetadata(null)
        );

    public ICommand? SwitchFlowCommand
    {
        get => (ICommand?)GetValue(SwitchFlowCommandProperty);
        set => SetValue(SwitchFlowCommandProperty, value);
    }

    public static readonly DependencyProperty SwitchFlowCommandProperty =
        DependencyProperty.Register(
            nameof(SwitchFlowCommand),
            typeof(ICommand),
            typeof(GuideOverlayControl),
            new PropertyMetadata(null)
        );

    public ICommand? ToggleOverviewCommand
    {
        get => (ICommand?)GetValue(ToggleOverviewCommandProperty);
        set => SetValue(ToggleOverviewCommandProperty, value);
    }

    public static readonly DependencyProperty ToggleOverviewCommandProperty =
        DependencyProperty.Register(
            nameof(ToggleOverviewCommand),
            typeof(ICommand),
            typeof(GuideOverlayControl),
            new PropertyMetadata(null)
        );

    public ICommand? DismissCommand
    {
        get => (ICommand?)GetValue(DismissCommandProperty);
        set => SetValue(DismissCommandProperty, value);
    }

    public static readonly DependencyProperty DismissCommandProperty = DependencyProperty.Register(
        nameof(DismissCommand),
        typeof(ICommand),
        typeof(GuideOverlayControl),
        new PropertyMetadata(null)
    );

    #endregion

    public GuideOverlayControl()
    {
        DefaultStyleKey = typeof(GuideOverlayControl);
        IsTabStop = false;
        IsHitTestVisible = false;
        Visibility = Visibility.Collapsed;

        _spotlightSpring.Updated += OnSpotlightSpringUpdated;
        _spotlightSpring.Settled += OnSpotlightSpringSettled;
        _cardSpring.Updated += OnCardSpringUpdated;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    protected override void OnApplyTemplate()
    {
        DetachTemplateEvents();
        base.OnApplyTemplate();

        _rootGrid = GetTemplateChild(PartRootGrid) as Grid;
        _scrimPath = GetTemplateChild(PartScrimPath) as Microsoft.UI.Xaml.Shapes.Path;
        _haloRing = GetTemplateChild(PartHaloRing) as Border;
        _focusRing = GetTemplateChild(PartFocusRing) as Border;
        _rippleRing = GetTemplateChild(PartRippleRing) as Border;
        _cardShadowHost = GetTemplateChild(PartCardShadowHost) as Grid;
        _cardSurface = GetTemplateChild(PartCardSurface) as Grid;
        _stepsListView = GetTemplateChild(PartStepsListView) as ListView;
        _flowTabsListView = GetTemplateChild(PartFlowTabsListView) as ListViewBase;

        if (_cardShadowHost is not null)
        {
            ElementCompositionPreview.SetIsTranslationEnabled(_cardShadowHost, true);
        }

        BuildScrimGeometry();
        AttachTemplateEvents();
        SyncSelectedFlowTab();
        SyncSelectedStep();

        if (IsOpen)
        {
            ApplyOpenState(immediate: true);
        }
        else
        {
            ApplyClosedStateImmediate();
        }
    }

    private void AttachTemplateEvents()
    {
        if (_scrimPath is not null)
        {
            _scrimPath.PointerPressed += OnScrimPointerPressed;
        }

        if (_cardSurface is not null)
        {
            _cardSurface.SizeChanged += OnCardSurfaceSizeChanged;
        }

        if (_stepsListView is not null)
        {
            _stepsListView.SelectionChanged += OnStepsSelectionChanged;
        }

        if (_flowTabsListView is not null)
        {
            _flowTabsListView.SelectionChanged += OnFlowTabsSelectionChanged;
        }
    }

    private void DetachTemplateEvents()
    {
        if (_scrimPath is not null)
        {
            _scrimPath.PointerPressed -= OnScrimPointerPressed;
        }

        if (_cardSurface is not null)
        {
            _cardSurface.SizeChanged -= OnCardSurfaceSizeChanged;
        }

        if (_stepsListView is not null)
        {
            _stepsListView.SelectionChanged -= OnStepsSelectionChanged;
        }

        if (_flowTabsListView is not null)
        {
            _flowTabsListView.SelectionChanged -= OnFlowTabsSelectionChanged;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        DetachTemplateEvents();
        AttachTemplateEvents();
        SyncSelectedFlowTab();
        SyncSelectedStep();

        if (IsOpen)
        {
            ApplyOpenState(immediate: true);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        StopAllRuntimeWork();
        DetachTemplateEvents();
    }

    private void StopAllRuntimeWork()
    {
        _transitionVersion++;
        SizeChanged -= OnOverlaySizeChanged;
        GuideAnchorRegistry.Shared.AnchorsChanged -= OnAnchorsChanged;
        DetachTrackedAnchor();
        _spotlightSpring.Reset();
        _cardSpring.Reset();
        StopHaloBreathing();
        StopRippleAnimation();
    }

    private static void OnIsOpenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not GuideOverlayControl control)
        {
            return;
        }

        if (e.NewValue is true)
        {
            control.ApplyOpenState(immediate: false);
        }
        else
        {
            control.ApplyClosedState();
        }
    }

    private static void OnStepTargetChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is GuideOverlayControl control && control.IsOpen)
        {
            control.UpdateTargetAndCard(immediate: false, triggerBringIntoView: true);
        }
    }

    private static void OnCardLayoutPropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is GuideOverlayControl control && control.IsOpen)
        {
            control.ScheduleCardReposition(immediate: false);
        }
    }

    private static void OnOverviewExpandedChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is not GuideOverlayControl control)
        {
            return;
        }

        control.OverviewExpandedVisibility =
            e.NewValue is true ? Visibility.Visible : Visibility.Collapsed;
        if (control.IsOpen)
        {
            control.ScheduleCardReposition(immediate: false);
        }
    }

    private static void OnHasStepTipChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is not GuideOverlayControl control)
        {
            return;
        }

        control.HasStepTipVisibility =
            e.NewValue is true ? Visibility.Visible : Visibility.Collapsed;
        if (control.IsOpen)
        {
            control.ScheduleCardReposition(immediate: false);
        }
    }

    private static void OnHasMultipleFlowsChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is not GuideOverlayControl control)
        {
            return;
        }

        control.MultipleFlowsVisibility =
            e.NewValue is true ? Visibility.Visible : Visibility.Collapsed;
        if (control.IsOpen)
        {
            control.ScheduleCardReposition(immediate: false);
        }
    }

    private void OnOverlaySizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!IsOpen)
        {
            return;
        }

        UpdateTargetAndCard(immediate: true, triggerBringIntoView: false);
    }

    private void OnCardSurfaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!IsOpen)
        {
            return;
        }

        UpdateCardTargetPosition(immediate: false);
    }

    private void OnAnchorsChanged(object? sender, EventArgs e)
    {
        if (!IsOpen)
        {
            return;
        }

        DispatcherQueue?.TryEnqueue(() =>
        {
            if (IsOpen)
            {
                UpdateTargetAndCard(immediate: false, triggerBringIntoView: false);
            }
        });
    }

    private void OnScrimPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        // 点击半透明暗幕空白区域时优雅关闭指引。
        if (DismissCommand is { } command && command.CanExecute(null))
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    private static void OnSelectedFlowTabChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is GuideOverlayControl control)
        {
            control.SyncSelectedFlowTab();
        }
    }

    private static void OnSelectedStepChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is GuideOverlayControl control)
        {
            control.SyncSelectedStep();
        }
    }

    private void SyncSelectedFlowTab()
    {
        if (_flowTabsListView is null)
        {
            return;
        }

        _isSyncingFlowTab = true;
        try
        {
            if (!ReferenceEquals(_flowTabsListView.SelectedItem, SelectedFlowTab))
            {
                _flowTabsListView.SelectedItem = SelectedFlowTab;
            }
        }
        finally
        {
            _isSyncingFlowTab = false;
        }
    }

    private void SyncSelectedStep()
    {
        if (_stepsListView is null)
        {
            return;
        }

        _isSyncingStep = true;
        try
        {
            if (!ReferenceEquals(_stepsListView.SelectedItem, SelectedStep))
            {
                _stepsListView.SelectedItem = SelectedStep;
            }
        }
        finally
        {
            _isSyncingStep = false;
        }
    }

    private void OnStepsSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingStep || _stepsListView is null)
        {
            return;
        }

        var selected = _stepsListView.SelectedItem;
        if (selected is not null && JumpToStepCommand is { } command && command.CanExecute(selected))
        {
            command.Execute(selected);
        }
    }

    private void OnFlowTabsSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingFlowTab || _flowTabsListView is null)
        {
            return;
        }

        var selected = _flowTabsListView.SelectedItem;
        if (selected is not null && SwitchFlowCommand is { } command && command.CanExecute(selected))
        {
            command.Execute(selected);
        }
    }

    private void ApplyOpenState(bool immediate)
    {
        long version = ++_transitionVersion;
        Visibility = Visibility.Visible;
        IsHitTestVisible = true;

        SizeChanged -= OnOverlaySizeChanged;
        SizeChanged += OnOverlaySizeChanged;
        GuideAnchorRegistry.Shared.AnchorsChanged -= OnAnchorsChanged;
        GuideAnchorRegistry.Shared.AnchorsChanged += OnAnchorsChanged;

        _suppressArrivalRipple = false;
        UpdateTargetAndCard(immediate: immediate, triggerBringIntoView: true);

        if (_rootGrid is not null)
        {
            var rootVisual = ElementCompositionPreview.GetElementVisual(_rootGrid);
            if (immediate)
            {
                rootVisual.StopAnimation("Opacity");
                rootVisual.Opacity = 1f;
            }
            else
            {
                var compositor = rootVisual.Compositor;
                var fade = compositor.CreateScalarKeyFrameAnimation();
                fade.InsertKeyFrame(0f, 0f);
                fade.InsertKeyFrame(
                    1f,
                    1f,
                    compositor.CreateCubicBezierEasingFunction(
                        new Vector2(0.16f, 1f),
                        new Vector2(0.3f, 1f)
                    )
                );
                fade.Duration = TimeSpan.FromMilliseconds(220);
                rootVisual.StartAnimation("Opacity", fade);
            }
        }

        if (_cardShadowHost is not null && !immediate)
        {
            var cardVisual = ElementCompositionPreview.GetElementVisual(_cardShadowHost);
            var compositor = cardVisual.Compositor;

            var opacityAnim = compositor.CreateScalarKeyFrameAnimation();
            opacityAnim.InsertKeyFrame(0f, 0f);
            opacityAnim.InsertKeyFrame(1f, 1f);
            opacityAnim.Duration = TimeSpan.FromMilliseconds(260);
            cardVisual.StartAnimation("Opacity", opacityAnim);

            var translateAnim = compositor.CreateVector3KeyFrameAnimation();
            translateAnim.InsertKeyFrame(0f, new Vector3(0f, 14f, 0f));
            translateAnim.InsertKeyFrame(
                1f,
                Vector3.Zero,
                compositor.CreateCubicBezierEasingFunction(
                    new Vector2(0.16f, 1f),
                    new Vector2(0.3f, 1f)
                )
            );
            translateAnim.Duration = TimeSpan.FromMilliseconds(320);
            cardVisual.StartAnimation("Translation", translateAnim);
        }
        else if (_cardShadowHost is not null)
        {
            var cardVisual = ElementCompositionPreview.GetElementVisual(_cardShadowHost);
            cardVisual.StopAnimation("Opacity");
            cardVisual.StopAnimation("Translation");
            cardVisual.Opacity = 1f;
            cardVisual.Properties.InsertVector3("Translation", Vector3.Zero);
        }

        // 确保首次排版测量完成后二次校对目标坐标与卡片位置。
        DispatcherQueue?.TryEnqueue(
            DispatcherQueuePriority.Low,
            () =>
            {
                if (version == _transitionVersion && IsOpen)
                {
                    UpdateTargetAndCard(immediate: false, triggerBringIntoView: false);
                }
            }
        );
    }

    private void ApplyClosedState()
    {
        long version = ++_transitionVersion;
        SizeChanged -= OnOverlaySizeChanged;
        GuideAnchorRegistry.Shared.AnchorsChanged -= OnAnchorsChanged;
        DetachTrackedAnchor();
        StopHaloBreathing();
        StopRippleAnimation();
        IsHitTestVisible = false;

        if (_rootGrid is null)
        {
            ApplyClosedStateImmediate();
            return;
        }

        var rootVisual = ElementCompositionPreview.GetElementVisual(_rootGrid);
        var compositor = rootVisual.Compositor;
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        batch.Completed += (_, _) =>
        {
            DispatcherQueue?.TryEnqueue(() =>
            {
                if (version == _transitionVersion && !IsOpen)
                {
                    ApplyClosedStateImmediate();
                }
            });
        };

        var fadeOut = compositor.CreateScalarKeyFrameAnimation();
        fadeOut.InsertKeyFrame(1f, 0f);
        fadeOut.Duration = TimeSpan.FromMilliseconds(160);
        rootVisual.StartAnimation("Opacity", fadeOut);
        batch.End();
    }

    private void ApplyClosedStateImmediate()
    {
        _spotlightSpring.Reset();
        _cardSpring.Reset();
        StopHaloBreathing();
        StopRippleAnimation();
        DetachTrackedAnchor();
        HideHighlightRings();
        IsHitTestVisible = false;
        Visibility = Visibility.Collapsed;
    }

    private void UpdateTargetAndCard(bool immediate, bool triggerBringIntoView)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 1.0 || h <= 1.0)
        {
            return;
        }

        string? anchorId = CurrentAnchorId;
        if (
            !string.IsNullOrWhiteSpace(anchorId)
            && GuideAnchorRegistry.Shared.TryResolve(
                anchorId,
                this,
                HighlightPadding,
                HighlightCornerRadius,
                HighlightShape,
                out var snapshot
            )
            && snapshot.IsAvailable
        )
        {
            AttachTrackedAnchor(snapshot.Element);

            // 若目标位于滚动容器之外，自动滚入舒适视野后再校对坐标。
            if (
                triggerBringIntoView
                && snapshot.Element is not null
                && (snapshot.Bounds.Top < SafeTopMargin || snapshot.Bounds.Bottom > h - SafeBottomMargin)
            )
            {
                snapshot.Element.StartBringIntoView(
                    new BringIntoViewOptions
                    {
                        AnimationDesired = true,
                        VerticalAlignmentRatio = 0.35,
                    }
                );

                long version = _transitionVersion;
                DispatcherQueue?.TryEnqueue(
                    DispatcherQueuePriority.Low,
                    () =>
                    {
                        if (version == _transitionVersion && IsOpen)
                        {
                            UpdateTargetAndCard(immediate: false, triggerBringIntoView: false);
                        }
                    }
                );
            }

            _hasTargetHighlight = true;
            _lastAnchorBounds = snapshot.Bounds;
            _currentTargetRect = ClampToViewport(snapshot.Bounds, w, h);
            _currentTargetCornerRadius = snapshot.CornerRadius;

            _spotlightSpring.SetTarget(_currentTargetRect, _currentTargetCornerRadius, immediate);
            StartHaloBreathing();
        }
        else
        {
            DetachTrackedAnchor();
            _hasTargetHighlight = false;
            _lastAnchorBounds = Rect.Empty;
            var collapsed = new Rect(w * 0.5, h * 0.5, 0.0, 0.0);
            _currentTargetRect = collapsed;
            _currentTargetCornerRadius = 0.0;
            _spotlightSpring.SetTarget(collapsed, 0.0, immediate);
            StopHaloBreathing();
            HideHighlightRings();
        }

        UpdateCardTargetPosition(immediate);
    }

    private void AttachTrackedAnchor(FrameworkElement? element)
    {
        if (ReferenceEquals(_trackedAnchor, element))
        {
            return;
        }

        DetachTrackedAnchor();
        _trackedAnchor = element;
        if (_trackedAnchor is not null)
        {
            _trackedAnchor.LayoutUpdated += OnTrackedAnchorLayoutUpdated;
        }
    }

    private void DetachTrackedAnchor()
    {
        if (_trackedAnchor is not null)
        {
            _trackedAnchor.LayoutUpdated -= OnTrackedAnchorLayoutUpdated;
            _trackedAnchor = null;
        }
    }

    private void OnTrackedAnchorLayoutUpdated(object? sender, object e)
    {
        if (!IsOpen || string.IsNullOrWhiteSpace(CurrentAnchorId))
        {
            return;
        }

        if (
            !GuideAnchorRegistry.Shared.TryResolve(
                CurrentAnchorId,
                this,
                HighlightPadding,
                HighlightCornerRadius,
                HighlightShape,
                out var snapshot
            )
            || !snapshot.IsAvailable
        )
        {
            return;
        }

        // 以 0.5px 阈值防抖，避免无意义的重复弹簧启动。
        if (
            Math.Abs(snapshot.Bounds.X - _lastAnchorBounds.X) < 0.5
            && Math.Abs(snapshot.Bounds.Y - _lastAnchorBounds.Y) < 0.5
            && Math.Abs(snapshot.Bounds.Width - _lastAnchorBounds.Width) < 0.5
            && Math.Abs(snapshot.Bounds.Height - _lastAnchorBounds.Height) < 0.5
        )
        {
            return;
        }

        _suppressArrivalRipple = true;
        _lastAnchorBounds = snapshot.Bounds;
        _currentTargetRect = ClampToViewport(snapshot.Bounds, ActualWidth, ActualHeight);
        _currentTargetCornerRadius = snapshot.CornerRadius;
        _spotlightSpring.SetTarget(_currentTargetRect, _currentTargetCornerRadius, immediate: false);
        UpdateCardTargetPosition(immediate: false);
    }

    private void OnSpotlightSpringUpdated(Rect rect, double cornerRadius)
    {
        UpdateScrimGeometry(ActualWidth, ActualHeight, rect, cornerRadius);
        UpdateHighlightRings(rect, cornerRadius);
    }

    private void OnSpotlightSpringSettled()
    {
        if (IsOpen && _hasTargetHighlight && !_suppressArrivalRipple)
        {
            TriggerRippleAnimation();
        }

        _suppressArrivalRipple = false;
    }

    private void OnCardSpringUpdated(double x, double y)
    {
        if (_cardShadowHost is null)
        {
            return;
        }

        Canvas.SetLeft(_cardShadowHost, x);
        Canvas.SetTop(_cardShadowHost, y);
    }

    private void ScheduleCardReposition(bool immediate)
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (IsOpen)
            {
                UpdateCardTargetPosition(immediate);
            }
        });
    }

    private void UpdateCardTargetPosition(bool immediate)
    {
        if (_cardShadowHost is null || _cardSurface is null)
        {
            return;
        }

        double viewportW = ActualWidth;
        double viewportH = ActualHeight;
        if (viewportW <= 1.0 || viewportH <= 1.0)
        {
            return;
        }

        double cardW = _cardSurface.ActualWidth > 1.0 ? _cardSurface.ActualWidth : 364.0;
        double cardH = _cardSurface.ActualHeight > 1.0 ? _cardSurface.ActualHeight : 230.0;

        var pos = ComputeCardPosition(
            viewportW,
            viewportH,
            cardW,
            cardH,
            _hasTargetHighlight ? _currentTargetRect : Rect.Empty,
            PreferredPlacement
        );

        _cardSpring.SetTarget(pos.X, pos.Y, immediate);
    }

    private static Point ComputeCardPosition(
        double viewportW,
        double viewportH,
        double cardW,
        double cardH,
        Rect target,
        GuidePlacement preferred
    )
    {
        double minX = SafeHorizontalMargin;
        double maxX = Math.Max(minX, viewportW - SafeHorizontalMargin - cardW);
        double minY = SafeTopMargin;
        double maxY = Math.Max(minY, viewportH - SafeBottomMargin - cardH);

        if (target.IsEmpty || target.Width <= 0.5 || target.Height <= 0.5 || preferred == GuidePlacement.Center)
        {
            return new Point(
                Math.Clamp((viewportW - cardW) * 0.5, minX, maxX),
                Math.Clamp((viewportH - cardH) * 0.5, minY, maxY)
            );
        }

        double targetCenterX = target.X + target.Width * 0.5;
        double targetCenterY = target.Y + target.Height * 0.5;

        GuidePlacement[] candidates = preferred switch
        {
            GuidePlacement.Bottom => [GuidePlacement.Bottom, GuidePlacement.Top, GuidePlacement.Right, GuidePlacement.Left],
            GuidePlacement.Top => [GuidePlacement.Top, GuidePlacement.Bottom, GuidePlacement.Right, GuidePlacement.Left],
            GuidePlacement.Right => [GuidePlacement.Right, GuidePlacement.Left, GuidePlacement.Bottom, GuidePlacement.Top],
            GuidePlacement.Left => [GuidePlacement.Left, GuidePlacement.Right, GuidePlacement.Bottom, GuidePlacement.Top],
            _ => [GuidePlacement.Bottom, GuidePlacement.Right, GuidePlacement.Left, GuidePlacement.Top],
        };

        foreach (var placement in candidates)
        {
            double x;
            double y;
            switch (placement)
            {
                case GuidePlacement.Bottom:
                    y = target.Bottom + CardGap;
                    if (y + cardH > viewportH - SafeBottomMargin) continue;
                    x = Math.Clamp(targetCenterX - cardW * 0.5, minX, maxX);
                    return new Point(x, y);

                case GuidePlacement.Top:
                    y = target.Top - CardGap - cardH;
                    if (y < SafeTopMargin) continue;
                    x = Math.Clamp(targetCenterX - cardW * 0.5, minX, maxX);
                    return new Point(x, y);

                case GuidePlacement.Right:
                    x = target.Right + CardGap;
                    if (x + cardW > viewportW - SafeHorizontalMargin) continue;
                    y = Math.Clamp(targetCenterY - cardH * 0.5, minY, maxY);
                    return new Point(x, y);

                case GuidePlacement.Left:
                    x = target.Left - CardGap - cardW;
                    if (x < SafeHorizontalMargin) continue;
                    y = Math.Clamp(targetCenterY - cardH * 0.5, minY, maxY);
                    return new Point(x, y);
            }
        }

        // 所有候选方向均无法完全避开时，选择剩余空间最大的一侧并安全钳制至视口内。
        double spaceBottom = viewportH - SafeBottomMargin - target.Bottom;
        double spaceTop = target.Top - SafeTopMargin;
        double spaceRight = viewportW - SafeHorizontalMargin - target.Right;
        double spaceLeft = target.Left - SafeHorizontalMargin;

        double maxSpace = Math.Max(Math.Max(spaceBottom, spaceTop), Math.Max(spaceRight, spaceLeft));
        if (maxSpace == spaceRight)
        {
            return new Point(
                Math.Clamp(target.Right + CardGap, minX, maxX),
                Math.Clamp(targetCenterY - cardH * 0.5, minY, maxY)
            );
        }

        if (maxSpace == spaceLeft)
        {
            return new Point(
                Math.Clamp(target.Left - CardGap - cardW, minX, maxX),
                Math.Clamp(targetCenterY - cardH * 0.5, minY, maxY)
            );
        }

        if (maxSpace == spaceTop)
        {
            return new Point(
                Math.Clamp(targetCenterX - cardW * 0.5, minX, maxX),
                Math.Clamp(target.Top - CardGap - cardH, minY, maxY)
            );
        }

        return new Point(
            Math.Clamp(targetCenterX - cardW * 0.5, minX, maxX),
            Math.Clamp(target.Bottom + CardGap, minY, maxY)
        );
    }

    private static Rect ClampToViewport(Rect rect, double viewportW, double viewportH)
    {
        double left = Math.Max(0.0, rect.Left);
        double top = Math.Max(0.0, rect.Top);
        double right = Math.Min(viewportW, rect.Right);
        double bottom = Math.Min(viewportH, rect.Bottom);
        return new Rect(left, top, Math.Max(0.0, right - left), Math.Max(0.0, bottom - top));
    }

    private void BuildScrimGeometry()
    {
        _outerTopRight = new LineSegment();
        _outerBottomRight = new LineSegment();
        _outerBottomLeft = new LineSegment();
        _outerTopLeft = new LineSegment();

        _outerFigure = new PathFigure
        {
            IsClosed = true,
            IsFilled = true,
            StartPoint = new Point(0, 0),
            Segments = { _outerTopRight, _outerBottomRight, _outerBottomLeft, _outerTopLeft },
        };

        _holeTop = new LineSegment();
        _holeTopRightArc = new ArcSegment { SweepDirection = SweepDirection.Clockwise };
        _holeRight = new LineSegment();
        _holeBottomRightArc = new ArcSegment { SweepDirection = SweepDirection.Clockwise };
        _holeBottom = new LineSegment();
        _holeBottomLeftArc = new ArcSegment { SweepDirection = SweepDirection.Clockwise };
        _holeLeft = new LineSegment();
        _holeTopLeftArc = new ArcSegment { SweepDirection = SweepDirection.Clockwise };

        _holeFigure = new PathFigure
        {
            IsClosed = true,
            IsFilled = true,
            StartPoint = new Point(0, 0),
            Segments =
            {
                _holeTop,
                _holeTopRightArc,
                _holeRight,
                _holeBottomRightArc,
                _holeBottom,
                _holeBottomLeftArc,
                _holeLeft,
                _holeTopLeftArc,
            },
        };

        _scrimGeometry = new PathGeometry
        {
            FillRule = FillRule.EvenOdd,
            Figures = { _outerFigure, _holeFigure },
        };

        if (_scrimPath is not null)
        {
            _scrimPath.Data = _scrimGeometry;
        }
    }

    private void UpdateScrimGeometry(double width, double height, Rect hole, double radius)
    {
        if (
            _outerFigure is null
            || _outerTopRight is null
            || _outerBottomRight is null
            || _outerBottomLeft is null
            || _outerTopLeft is null
            || _holeFigure is null
            || _holeTop is null
            || _holeTopRightArc is null
            || _holeRight is null
            || _holeBottomRightArc is null
            || _holeBottom is null
            || _holeBottomLeftArc is null
            || _holeLeft is null
            || _holeTopLeftArc is null
        )
        {
            return;
        }

        double w = Math.Max(0.0, width);
        double h = Math.Max(0.0, height);
        _outerFigure.StartPoint = new Point(0, 0);
        _outerTopRight.Point = new Point(w, 0);
        _outerBottomRight.Point = new Point(w, h);
        _outerBottomLeft.Point = new Point(0, h);
        _outerTopLeft.Point = new Point(0, 0);

        if (hole.Width <= 0.5 || hole.Height <= 0.5)
        {
            var zero = new Point(0, 0);
            var zeroSize = new Size(0, 0);
            _holeFigure.StartPoint = zero;
            _holeTop.Point = zero;
            _holeTopRightArc.Point = zero;
            _holeTopRightArc.Size = zeroSize;
            _holeRight.Point = zero;
            _holeBottomRightArc.Point = zero;
            _holeBottomRightArc.Size = zeroSize;
            _holeBottom.Point = zero;
            _holeBottomLeftArc.Point = zero;
            _holeBottomLeftArc.Size = zeroSize;
            _holeLeft.Point = zero;
            _holeTopLeftArc.Point = zero;
            _holeTopLeftArc.Size = zeroSize;
            return;
        }

        double x = hole.X;
        double y = hole.Y;
        double hw = hole.Width;
        double hh = hole.Height;
        double r = Math.Clamp(radius, 0.0, Math.Min(hw, hh) * 0.5);
        var arcSize = new Size(r, r);

        _holeFigure.StartPoint = new Point(x + r, y);
        _holeTop.Point = new Point(x + hw - r, y);
        _holeTopRightArc.Point = new Point(x + hw, y + r);
        _holeTopRightArc.Size = arcSize;

        _holeRight.Point = new Point(x + hw, y + hh - r);
        _holeBottomRightArc.Point = new Point(x + hw - r, y + hh);
        _holeBottomRightArc.Size = arcSize;

        _holeBottom.Point = new Point(x + r, y + hh);
        _holeBottomLeftArc.Point = new Point(x, y + hh - r);
        _holeBottomLeftArc.Size = arcSize;

        _holeLeft.Point = new Point(x, y + r);
        _holeTopLeftArc.Point = new Point(x + r, y);
        _holeTopLeftArc.Size = arcSize;
    }

    private void UpdateHighlightRings(Rect rect, double cornerRadius)
    {
        bool show = _hasTargetHighlight && rect.Width > 1.0 && rect.Height > 1.0;
        if (!show)
        {
            HideHighlightRings();
            return;
        }

        double clampedRadius = Math.Clamp(cornerRadius, 0.0, Math.Min(rect.Width, rect.Height) * 0.5);

        if (_focusRing is not null)
        {
            _focusRing.Visibility = Visibility.Visible;
            Canvas.SetLeft(_focusRing, rect.X);
            Canvas.SetTop(_focusRing, rect.Y);
            _focusRing.Width = rect.Width;
            _focusRing.Height = rect.Height;
            _focusRing.CornerRadius = new CornerRadius(clampedRadius);
        }

        if (_haloRing is not null)
        {
            _haloRing.Visibility = Visibility.Visible;
            Canvas.SetLeft(_haloRing, rect.X - HaloOutset);
            Canvas.SetTop(_haloRing, rect.Y - HaloOutset);
            _haloRing.Width = rect.Width + HaloOutset * 2.0;
            _haloRing.Height = rect.Height + HaloOutset * 2.0;
            _haloRing.CornerRadius = new CornerRadius(clampedRadius + HaloOutset);
        }

        if (_rippleRing is not null)
        {
            Canvas.SetLeft(_rippleRing, rect.X);
            Canvas.SetTop(_rippleRing, rect.Y);
            _rippleRing.Width = rect.Width;
            _rippleRing.Height = rect.Height;
            _rippleRing.CornerRadius = new CornerRadius(clampedRadius);
        }
    }

    private void HideHighlightRings()
    {
        if (_focusRing is not null) _focusRing.Visibility = Visibility.Collapsed;
        if (_haloRing is not null) _haloRing.Visibility = Visibility.Collapsed;
        if (_rippleRing is not null) _rippleRing.Visibility = Visibility.Collapsed;
    }

    private void StartHaloBreathing()
    {
        if (_isHaloAnimating || _haloRing is null)
        {
            return;
        }

        _isHaloAnimating = true;
        var visual = ElementCompositionPreview.GetElementVisual(_haloRing);
        var compositor = visual.Compositor;

        var pulse = compositor.CreateScalarKeyFrameAnimation();
        pulse.InsertKeyFrame(0f, 0.35f);
        pulse.InsertKeyFrame(
            0.5f,
            0.85f,
            compositor.CreateCubicBezierEasingFunction(
                new Vector2(0.4f, 0f),
                new Vector2(0.6f, 1f)
            )
        );
        pulse.InsertKeyFrame(
            1f,
            0.35f,
            compositor.CreateCubicBezierEasingFunction(
                new Vector2(0.4f, 0f),
                new Vector2(0.6f, 1f)
            )
        );
        pulse.Duration = TimeSpan.FromMilliseconds(2100);
        pulse.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.StartAnimation("Opacity", pulse);
    }

    private void StopHaloBreathing()
    {
        if (!_isHaloAnimating)
        {
            return;
        }

        _isHaloAnimating = false;
        if (_haloRing is null)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(_haloRing);
        visual.StopAnimation("Opacity");
        visual.Opacity = 0f;
    }

    private void TriggerRippleAnimation()
    {
        if (_rippleRing is null || !_hasTargetHighlight)
        {
            return;
        }

        _rippleRing.Visibility = Visibility.Visible;
        var visual = ElementCompositionPreview.GetElementVisual(_rippleRing);
        visual.CenterPoint = new Vector3(
            (float)(_rippleRing.Width * 0.5),
            (float)(_rippleRing.Height * 0.5),
            0f
        );

        var compositor = visual.Compositor;
        var easeOut = compositor.CreateCubicBezierEasingFunction(
            new Vector2(0.16f, 1f),
            new Vector2(0.3f, 1f)
        );

        var scaleAnim = compositor.CreateVector3KeyFrameAnimation();
        scaleAnim.InsertKeyFrame(0f, new Vector3(1f, 1f, 1f));
        scaleAnim.InsertKeyFrame(1f, new Vector3(1.065f, 1.065f, 1f), easeOut);
        scaleAnim.Duration = TimeSpan.FromMilliseconds(520);

        var opacityAnim = compositor.CreateScalarKeyFrameAnimation();
        opacityAnim.InsertKeyFrame(0f, 0.72f);
        opacityAnim.InsertKeyFrame(1f, 0f, easeOut);
        opacityAnim.Duration = TimeSpan.FromMilliseconds(520);

        visual.StartAnimation("Scale", scaleAnim);
        visual.StartAnimation("Opacity", opacityAnim);
    }

    private void StopRippleAnimation()
    {
        if (_rippleRing is null)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(_rippleRing);
        visual.StopAnimation("Scale");
        visual.StopAnimation("Opacity");
        visual.Opacity = 0f;
        visual.Scale = Vector3.One;
    }
}
