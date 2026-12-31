using System.Collections;

using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Media;
using Haiyu.Controls;
using Haiyu.DynamicIsland.Helpers;

namespace Haiyu.DynamicIsland.Controls;

/// <summary>
/// 可复用的仿苹果灵动岛容器控件，支持纯自动尺寸感知与阻尼弹簧形变，
/// 提供 <see cref="CompactContent"/>、<see cref="ExpandedContent"/>、<see cref="ExtendedContent"/> 三个泛型内容槽位。
/// 控件本身零业务逻辑、零具体数据类型依赖。
/// </summary>
[TemplatePart(Name = PartLightDismissLayer, Type = typeof(Border))]
[TemplatePart(Name = PartIdleDot, Type = typeof(Grid))]
[TemplatePart(Name = PartIdleHalo, Type = typeof(Ellipse))]
[TemplatePart(Name = PartIdleRipple, Type = typeof(Ellipse))]
[TemplatePart(Name = PartIdleOuterRing, Type = typeof(Grid))]
[TemplatePart(Name = PartIdleInnerDot, Type = typeof(Ellipse))]
[TemplatePart(Name = PartPipsHost, Type = typeof(Grid))]
[TemplatePart(Name = PartPipsPager, Type = typeof(PipsPager))]
[TemplatePart(Name = PartShadowHost, Type = typeof(Grid))]
[TemplatePart(Name = PartShell, Type = typeof(Grid))]
[TemplatePart(Name = PartBackdrop, Type = typeof(InAppAcrylicVisual))]
[TemplatePart(Name = PartTintLayer, Type = typeof(Border))]
[TemplatePart(Name = PartShellBorder, Type = typeof(Border))]
[TemplatePart(Name = PartAuraOverlay, Type = typeof(Border))]
[TemplatePart(Name = PartContentPanel, Type = typeof(UnconstrainedCenterPanel))]
[TemplatePart(Name = PartCompactHost, Type = typeof(ContentPresenter))]
[TemplatePart(Name = PartExpandedHost, Type = typeof(ContentPresenter))]
[TemplatePart(Name = PartExtendedHost, Type = typeof(ContentPresenter))]
public partial class DynamicIslandControl : Control
{
    private const string PartLightDismissLayer = "PART_LightDismissLayer";
    private const string PartIdleDot = "PART_IdleDot";
    private const string PartIdleHalo = "PART_IdleHalo";
    private const string PartIdleRipple = "PART_IdleRipple";
    private const string PartIdleOuterRing = "PART_IdleOuterRing";
    private const string PartIdleInnerDot = "PART_IdleInnerDot";
    private const string PartPipsHost = "PART_PipsHost";
    private const string PartPipsPager = "PART_PipsPager";
    private const string PartShadowHost = "PART_ShadowHost";
    private const string PartShell = "PART_Shell";
    private const string PartBackdrop = "PART_Backdrop";
    private const string PartTintLayer = "PART_TintLayer";
    private const string PartShellBorder = "PART_ShellBorder";
    private const string PartAuraOverlay = "PART_AuraOverlay";
    private const string PartContentPanel = "PART_ContentPanel";
    private const string PartCompactHost = "PART_CompactHost";
    private const string PartExpandedHost = "PART_ExpandedHost";
    private const string PartExtendedHost = "PART_ExtendedHost";

    private readonly SpringMorphEngine _spring = new();

    private Border? _lightDismissLayer;
    private Grid? _idleDot;
    private Ellipse? _idleHalo;
    private Ellipse? _idleRipple;
    private Grid? _idleOuterRing;
    private Ellipse? _idleInnerDot;
    private Grid? _pipsHost;
    private PipsPager? _pipsPager;
    private Grid? _shadowHost;
    private Grid? _shell;
    private InAppAcrylicVisual? _backdrop;
    private Border? _tintLayer;
    private Border? _shellBorder;
    private Border? _auraOverlay;
    private UnconstrainedCenterPanel? _contentPanel;
    private ContentPresenter? _compactHost;
    private ContentPresenter? _expandedHost;
    private ContentPresenter? _extendedHost;

    private CompositionRoundedRectangleGeometry? _clipGeometry;
    private CompositionGeometricClip? _contentClip;
    private CompositionGeometricClip? _auraClip;
    private CompositionRadialGradientBrush? _auraBrush;
    private SpriteVisual? _auraVisual;

    private bool _isPointerOver;
    private bool _isShellPressed;
    private bool _pendingCompactExpand;
    private bool _isIdleHovered;
    private bool _isIdlePressed;
    private bool _isSyncingPips;
    private bool _isSyncingSelection;
    private bool _isHiding;
    private readonly List<object> _items = new();
    private INotifyCollectionChanged? _subscribedCollection;
    private long _lastWheelSwitchTicks;
    private long _pipsVisibilityVersion;
    private long _idleVisibilityVersion;
    private Size _lastMeasuredSize = Size.Empty;
    private DynamicIslandState _appliedState = DynamicIslandState.Hidden;
    private double _lastInteractiveWidth;
    private long _slotTransitionVersion;
    private long _shellVisibilityVersion;

    #region DependencyProperties

    public DynamicIslandState State
    {
        get => (DynamicIslandState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public static readonly DependencyProperty StateProperty =
        DependencyProperty.Register(
            nameof(State),
            typeof(DynamicIslandState),
            typeof(DynamicIslandControl),
            new PropertyMetadata(DynamicIslandState.Hidden, OnStateChanged)
        );

    public object? CompactContent
    {
        get => GetValue(CompactContentProperty);
        set => SetValue(CompactContentProperty, value);
    }

    public static readonly DependencyProperty CompactContentProperty =
        DependencyProperty.Register(
            nameof(CompactContent),
            typeof(object),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnSlotContentChanged)
        );

    public DataTemplate? CompactTemplate
    {
        get => (DataTemplate?)GetValue(CompactTemplateProperty);
        set => SetValue(CompactTemplateProperty, value);
    }

    public static readonly DependencyProperty CompactTemplateProperty =
        DependencyProperty.Register(
            nameof(CompactTemplate),
            typeof(DataTemplate),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnSlotTemplateChanged)
        );

    public DataTemplateSelector? CompactTemplateSelector
    {
        get => (DataTemplateSelector?)GetValue(CompactTemplateSelectorProperty);
        set => SetValue(CompactTemplateSelectorProperty, value);
    }

    public static readonly DependencyProperty CompactTemplateSelectorProperty =
        DependencyProperty.Register(
            nameof(CompactTemplateSelector),
            typeof(DataTemplateSelector),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnSlotTemplateChanged)
        );

    public object? ExpandedContent
    {
        get => GetValue(ExpandedContentProperty);
        set => SetValue(ExpandedContentProperty, value);
    }

    public static readonly DependencyProperty ExpandedContentProperty =
        DependencyProperty.Register(
            nameof(ExpandedContent),
            typeof(object),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnSlotContentChanged)
        );

    public DataTemplate? ExpandedTemplate
    {
        get => (DataTemplate?)GetValue(ExpandedTemplateProperty);
        set => SetValue(ExpandedTemplateProperty, value);
    }

    public static readonly DependencyProperty ExpandedTemplateProperty =
        DependencyProperty.Register(
            nameof(ExpandedTemplate),
            typeof(DataTemplate),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnSlotTemplateChanged)
        );

    public DataTemplateSelector? ExpandedTemplateSelector
    {
        get => (DataTemplateSelector?)GetValue(ExpandedTemplateSelectorProperty);
        set => SetValue(ExpandedTemplateSelectorProperty, value);
    }

    public static readonly DependencyProperty ExpandedTemplateSelectorProperty =
        DependencyProperty.Register(
            nameof(ExpandedTemplateSelector),
            typeof(DataTemplateSelector),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnSlotTemplateChanged)
        );

    public object? ExtendedContent
    {
        get => GetValue(ExtendedContentProperty);
        set => SetValue(ExtendedContentProperty, value);
    }

    public static readonly DependencyProperty ExtendedContentProperty =
        DependencyProperty.Register(
            nameof(ExtendedContent),
            typeof(object),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnSlotContentChanged)
        );

    public DataTemplate? ExtendedTemplate
    {
        get => (DataTemplate?)GetValue(ExtendedTemplateProperty);
        set => SetValue(ExtendedTemplateProperty, value);
    }

    public static readonly DependencyProperty ExtendedTemplateProperty =
        DependencyProperty.Register(
            nameof(ExtendedTemplate),
            typeof(DataTemplate),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnSlotTemplateChanged)
        );

    public DataTemplateSelector? ExtendedTemplateSelector
    {
        get => (DataTemplateSelector?)GetValue(ExtendedTemplateSelectorProperty);
        set => SetValue(ExtendedTemplateSelectorProperty, value);
    }

    public static readonly DependencyProperty ExtendedTemplateSelectorProperty =
        DependencyProperty.Register(
            nameof(ExtendedTemplateSelector),
            typeof(DataTemplateSelector),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnSlotTemplateChanged)
        );

    public Color? AccentColor
    {
        get => (Color?)GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    public static readonly DependencyProperty AccentColorProperty =
        DependencyProperty.Register(
            nameof(AccentColor),
            typeof(Color?),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnAuraPropertyChanged)
        );

    public double ExpandedCornerRadius
    {
        get => (double)GetValue(ExpandedCornerRadiusProperty);
        set => SetValue(ExpandedCornerRadiusProperty, value);
    }

    public static readonly DependencyProperty ExpandedCornerRadiusProperty =
        DependencyProperty.Register(
            nameof(ExpandedCornerRadius),
            typeof(double),
            typeof(DynamicIslandControl),
            new PropertyMetadata(12.0, OnGeometryPropertyChanged)
        );

    public double ExtendedCornerRadius
    {
        get => (double)GetValue(ExtendedCornerRadiusProperty);
        set => SetValue(ExtendedCornerRadiusProperty, value);
    }

    public static readonly DependencyProperty ExtendedCornerRadiusProperty =
        DependencyProperty.Register(
            nameof(ExtendedCornerRadius),
            typeof(double),
            typeof(DynamicIslandControl),
            new PropertyMetadata(12.0, OnGeometryPropertyChanged)
        );

    public double CompactMaxCornerRadius
    {
        get => (double)GetValue(CompactMaxCornerRadiusProperty);
        set => SetValue(CompactMaxCornerRadiusProperty, value);
    }

    public static readonly DependencyProperty CompactMaxCornerRadiusProperty =
        DependencyProperty.Register(
            nameof(CompactMaxCornerRadius),
            typeof(double),
            typeof(DynamicIslandControl),
            new PropertyMetadata(22.0, OnGeometryPropertyChanged)
        );

    public double HoverWidthExpansion
    {
        get => (double)GetValue(HoverWidthExpansionProperty);
        set => SetValue(HoverWidthExpansionProperty, value);
    }

    public static readonly DependencyProperty HoverWidthExpansionProperty =
        DependencyProperty.Register(
            nameof(HoverWidthExpansion),
            typeof(double),
            typeof(DynamicIslandControl),
            new PropertyMetadata(14.0, OnGeometryPropertyChanged)
        );

    public double MinCompactWidth
    {
        get => (double)GetValue(MinCompactWidthProperty);
        set => SetValue(MinCompactWidthProperty, value);
    }

    public static readonly DependencyProperty MinCompactWidthProperty =
        DependencyProperty.Register(
            nameof(MinCompactWidth),
            typeof(double),
            typeof(DynamicIslandControl),
            new PropertyMetadata(120.0, OnGeometryPropertyChanged)
        );

    public double MinCompactHeight
    {
        get => (double)GetValue(MinCompactHeightProperty);
        set => SetValue(MinCompactHeightProperty, value);
    }

    public static readonly DependencyProperty MinCompactHeightProperty =
        DependencyProperty.Register(
            nameof(MinCompactHeight),
            typeof(double),
            typeof(DynamicIslandControl),
            new PropertyMetadata(32.0, OnGeometryPropertyChanged)
        );

    public double MaxIslandWidth
    {
        get => (double)GetValue(MaxIslandWidthProperty);
        set => SetValue(MaxIslandWidthProperty, value);
    }

    public static readonly DependencyProperty MaxIslandWidthProperty =
        DependencyProperty.Register(
            nameof(MaxIslandWidth),
            typeof(double),
            typeof(DynamicIslandControl),
            new PropertyMetadata(900.0, OnGeometryPropertyChanged)
        );

    public double MaxIslandHeight
    {
        get => (double)GetValue(MaxIslandHeightProperty);
        set => SetValue(MaxIslandHeightProperty, value);
    }

    public static readonly DependencyProperty MaxIslandHeightProperty =
        DependencyProperty.Register(
            nameof(MaxIslandHeight),
            typeof(double),
            typeof(DynamicIslandControl),
            new PropertyMetadata(560.0, OnGeometryPropertyChanged)
        );

    public bool IsLightDismissEnabled
    {
        get => (bool)GetValue(IsLightDismissEnabledProperty);
        set => SetValue(IsLightDismissEnabledProperty, value);
    }

    public static readonly DependencyProperty IsLightDismissEnabledProperty =
        DependencyProperty.Register(
            nameof(IsLightDismissEnabled),
            typeof(bool),
            typeof(DynamicIslandControl),
            new PropertyMetadata(true)
        );

    public bool CanExtend
    {
        get => (bool)GetValue(CanExtendProperty);
        set => SetValue(CanExtendProperty, value);
    }

    public static readonly DependencyProperty CanExtendProperty =
        DependencyProperty.Register(
            nameof(CanExtend),
            typeof(bool),
            typeof(DynamicIslandControl),
            new PropertyMetadata(false, OnCanExtendChanged)
        );

    public int ItemCount
    {
        get => (int)GetValue(ItemCountProperty);
        set => SetValue(ItemCountProperty, value);
    }

    public static readonly DependencyProperty ItemCountProperty =
        DependencyProperty.Register(
            nameof(ItemCount),
            typeof(int),
            typeof(DynamicIslandControl),
            new PropertyMetadata(0, OnPagerPropertyChanged)
        );

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public static readonly DependencyProperty ItemsSourceProperty =
        DependencyProperty.Register(
            nameof(ItemsSource),
            typeof(IEnumerable),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnItemsSourceChanged)
        );

    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public static readonly DependencyProperty SelectedItemProperty =
        DependencyProperty.Register(
            nameof(SelectedItem),
            typeof(object),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null, OnSelectedItemChanged)
        );

    public int SelectedItemIndex
    {
        get => (int)GetValue(SelectedItemIndexProperty);
        set => SetValue(SelectedItemIndexProperty, value);
    }

    public static readonly DependencyProperty SelectedItemIndexProperty =
        DependencyProperty.Register(
            nameof(SelectedItemIndex),
            typeof(int),
            typeof(DynamicIslandControl),
            new PropertyMetadata(-1, OnPagerPropertyChanged)
        );

    public bool ShowIdleDot
    {
        get => (bool)GetValue(ShowIdleDotProperty);
        set => SetValue(ShowIdleDotProperty, value);
    }

    public static readonly DependencyProperty ShowIdleDotProperty =
        DependencyProperty.Register(
            nameof(ShowIdleDot),
            typeof(bool),
            typeof(DynamicIslandControl),
            new PropertyMetadata(true, OnShowIdleDotChanged)
        );

    public ICommand? IdleDotCommand
    {
        get => (ICommand?)GetValue(IdleDotCommandProperty);
        set => SetValue(IdleDotCommandProperty, value);
    }

    public static readonly DependencyProperty IdleDotCommandProperty =
        DependencyProperty.Register(
            nameof(IdleDotCommand),
            typeof(ICommand),
            typeof(DynamicIslandControl),
            new PropertyMetadata(null)
        );

    #endregion

    public event EventHandler<DynamicIslandState>? StateChanged;

    /// <summary>
    /// 当无活跃胶囊时，用户点击双层同心圆待机触发点后触发。
    /// </summary>
    public event EventHandler? IdleDotActivated;

    /// <summary>
    /// 报告灵动岛在标题栏中央占用的水平交互宽度（<see cref="DynamicIslandState.Hidden"/> 且无待机圆点时为 0），
    /// 供标题栏从原生拖动矩形中扣空避让。
    /// </summary>
    public event Action<double>? InteractiveWidthChanged;

    public DynamicIslandControl()
    {
        DefaultStyleKey = typeof(DynamicIslandControl);
        IsTabStop = false;
        IsHitTestVisible = false;

        _spring.Updated += OnSpringUpdated;
        _spring.Settled += OnSpringSettled;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ActualThemeChanged += (_, _) =>
        {
            RebuildAuraBrush();
            UpdateIdleDotThemeBrushes();
            SyncShadowCornerRadius(_spring.CurrentCornerRadius);
        };
        KeyDown += OnControlKeyDown;
    }

    protected override void OnApplyTemplate()
    {
        DetachTemplateEvents();
        base.OnApplyTemplate();

        _lightDismissLayer = GetTemplateChild(PartLightDismissLayer) as Border;
        _idleDot = GetTemplateChild(PartIdleDot) as Grid;
        _idleHalo = GetTemplateChild(PartIdleHalo) as Ellipse;
        _idleRipple = GetTemplateChild(PartIdleRipple) as Ellipse;
        _idleOuterRing = GetTemplateChild(PartIdleOuterRing) as Grid;
        _idleInnerDot = GetTemplateChild(PartIdleInnerDot) as Ellipse;
        _pipsHost = GetTemplateChild(PartPipsHost) as Grid;
        _pipsPager = GetTemplateChild(PartPipsPager) as PipsPager;
        _shadowHost = GetTemplateChild(PartShadowHost) as Grid;
        _shell = GetTemplateChild(PartShell) as Grid;
        _backdrop = GetTemplateChild(PartBackdrop) as InAppAcrylicVisual;
        _tintLayer = GetTemplateChild(PartTintLayer) as Border;
        _shellBorder = GetTemplateChild(PartShellBorder) as Border;
        _auraOverlay = GetTemplateChild(PartAuraOverlay) as Border;
        _contentPanel = GetTemplateChild(PartContentPanel) as UnconstrainedCenterPanel;
        _compactHost = GetTemplateChild(PartCompactHost) as ContentPresenter;
        _expandedHost = GetTemplateChild(PartExpandedHost) as ContentPresenter;
        _extendedHost = GetTemplateChild(PartExtendedHost) as ContentPresenter;

        if (_shell is not null)
        {
            ElementCompositionPreview.SetIsTranslationEnabled(_shell, true);
        }
        if (_pipsHost is not null)
        {
            ElementCompositionPreview.SetIsTranslationEnabled(_pipsHost, true);
        }
        if (_idleOuterRing is not null)
        {
            ElementCompositionPreview.SetIsTranslationEnabled(_idleOuterRing, true);
        }
        if (_idleInnerDot is not null)
        {
            ElementCompositionPreview.SetIsTranslationEnabled(_idleInnerDot, true);
        }

        AttachTemplateEvents();
        SyncActiveSlotHost(State);
        SetupContentClip();
        SetupAuraVisual();
        UpdateIdleDotThemeBrushes();
        SyncPipsPager(immediate: true);
        ApplyState(State, immediate: true);
    }

    private void AttachTemplateEvents()
    {
        if (_lightDismissLayer is not null)
        {
            _lightDismissLayer.PointerPressed += OnLightDismissPointerPressed;
        }

        if (_idleDot is not null)
        {
            _idleDot.PointerEntered += OnIdleDotPointerEntered;
            _idleDot.PointerExited += OnIdleDotPointerExited;
            _idleDot.PointerMoved += OnIdleDotPointerMoved;
            _idleDot.PointerPressed += OnIdleDotPointerPressed;
            _idleDot.PointerReleased += OnIdleDotPointerReleased;
            _idleDot.Tapped += OnIdleDotTapped;
        }

        if (_pipsPager is not null)
        {
            _pipsPager.SelectedIndexChanged += OnPipsPagerSelectedIndexChanged;
        }

        if (_pipsHost is not null)
        {
            _pipsHost.PointerWheelChanged += OnWheelSwitch;
        }

        if (_shell is not null)
        {
            _shell.PointerEntered += OnShellPointerEntered;
            _shell.PointerExited += OnShellPointerExited;
            _shell.PointerPressed += OnShellPointerPressed;
            _shell.PointerReleased += OnShellPointerReleased;
            _shell.PointerCanceled += OnShellPointerCanceled;
            _shell.PointerCaptureLost += OnShellPointerCaptureLost;
            _shell.Tapped += OnShellTapped;
            _shell.PointerWheelChanged += OnWheelSwitch;
        }

        if (_contentPanel is not null)
        {
            _contentPanel.MeasuredContentSizeChanged += OnMeasuredContentSizeChanged;
        }

        if (_compactHost is not null) _compactHost.SizeChanged += OnSlotSizeChanged;
        if (_expandedHost is not null) _expandedHost.SizeChanged += OnSlotSizeChanged;
        if (_extendedHost is not null) _extendedHost.SizeChanged += OnSlotSizeChanged;
    }

    private void DetachTemplateEvents()
    {
        if (_lightDismissLayer is not null)
        {
            _lightDismissLayer.PointerPressed -= OnLightDismissPointerPressed;
        }

        if (_idleDot is not null)
        {
            _idleDot.PointerEntered -= OnIdleDotPointerEntered;
            _idleDot.PointerExited -= OnIdleDotPointerExited;
            _idleDot.PointerMoved -= OnIdleDotPointerMoved;
            _idleDot.PointerPressed -= OnIdleDotPointerPressed;
            _idleDot.PointerReleased -= OnIdleDotPointerReleased;
            _idleDot.Tapped -= OnIdleDotTapped;
        }

        if (_pipsPager is not null)
        {
            _pipsPager.SelectedIndexChanged -= OnPipsPagerSelectedIndexChanged;
        }

        if (_pipsHost is not null)
        {
            _pipsHost.PointerWheelChanged -= OnWheelSwitch;
        }

        if (_shell is not null)
        {
            _shell.PointerEntered -= OnShellPointerEntered;
            _shell.PointerExited -= OnShellPointerExited;
            _shell.PointerPressed -= OnShellPointerPressed;
            _shell.PointerReleased -= OnShellPointerReleased;
            _shell.PointerCanceled -= OnShellPointerCanceled;
            _shell.PointerCaptureLost -= OnShellPointerCaptureLost;
            _shell.Tapped -= OnShellTapped;
            _shell.PointerWheelChanged -= OnWheelSwitch;
        }

        if (_contentPanel is not null)
        {
            _contentPanel.MeasuredContentSizeChanged -= OnMeasuredContentSizeChanged;
        }

        if (_compactHost is not null) _compactHost.SizeChanged -= OnSlotSizeChanged;
        if (_expandedHost is not null) _expandedHost.SizeChanged -= OnSlotSizeChanged;
        if (_extendedHost is not null) _extendedHost.SizeChanged -= OnSlotSizeChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        DetachTemplateEvents();
        AttachTemplateEvents();
        AttachItemsSource(ItemsSource);
        SetupContentClip();
        SetupAuraVisual();
        UpdateIdleDotThemeBrushes();
        SyncPipsPager(immediate: true);
        ApplyState(State, immediate: true);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _isShellPressed = false;
        _pendingCompactExpand = false;
        _spring.Stop();
        StopIdleAnimations();
        DetachItemsSource();
        DetachTemplateEvents();
        if (_auraOverlay is not null)
        {
            ElementCompositionPreview.SetElementChildVisual(_auraOverlay, null);
        }
        if (_auraVisual is not null)
        {
            _auraVisual.Clip = null;
        }
        _auraClip?.Dispose();
        _auraClip = null;
        _auraVisual?.Dispose();
        _auraVisual = null;
        _auraBrush?.Dispose();
        _auraBrush = null;
        if (_contentPanel is not null)
        {
            ElementCompositionPreview.GetElementVisual(_contentPanel).Clip = null;
        }
        _contentClip?.Dispose();
        _contentClip = null;
        _clipGeometry?.Dispose();
        _clipGeometry = null;
        ClearSlotHost(_compactHost);
        ClearSlotHost(_expandedHost);
        ClearSlotHost(_extendedHost);
    }

    private static void OnStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DynamicIslandControl control && e.NewValue is DynamicIslandState next)
        {
            control.ApplyState(next, immediate: false);
            control.StateChanged?.Invoke(control, next);
        }
    }

    private static void OnSlotContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DynamicIslandControl control)
        {
            control.SyncActiveSlotHost(control.State);
            control._contentPanel?.InvalidateMeasure();
        }
    }

    private static void OnSlotTemplateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DynamicIslandControl control)
        {
            control.SyncActiveSlotHost(control.State);
            control._contentPanel?.InvalidateMeasure();
        }
    }

    private static void ClearSlotHost(ContentPresenter? host)
    {
        if (host is null)
        {
            return;
        }

        host.Content = null;
        host.ContentTemplate = null;
    }

    private void SyncActiveSlotHost(DynamicIslandState state)
    {
        if (state == DynamicIslandState.Hidden)
        {
            if (_shadowHost is null || _shadowHost.Visibility == Visibility.Collapsed)
            {
                ClearSlotHost(_compactHost);
                ClearSlotHost(_expandedHost);
                ClearSlotHost(_extendedHost);
            }
            return;
        }

        if (state == DynamicIslandState.Compact)
        {
            SyncSlotHost(_compactHost, CompactContent ?? SelectedItem, CompactTemplate, CompactTemplateSelector);
        }
        else if (_compactHost?.Visibility == Visibility.Collapsed)
        {
            ClearSlotHost(_compactHost);
        }

        if (state == DynamicIslandState.Expanded)
        {
            SyncSlotHost(_expandedHost, ExpandedContent ?? SelectedItem, ExpandedTemplate, ExpandedTemplateSelector);
        }
        else if (_expandedHost?.Visibility == Visibility.Collapsed)
        {
            ClearSlotHost(_expandedHost);
        }

        if (state == DynamicIslandState.Extended)
        {
            SyncSlotHost(_extendedHost, ExtendedContent ?? SelectedItem, ExtendedTemplate, ExtendedTemplateSelector);
        }
        else if (_extendedHost?.Visibility == Visibility.Collapsed)
        {
            ClearSlotHost(_extendedHost);
        }
    }

    private static void SyncSlotHost(
        ContentPresenter? host,
        object? content,
        DataTemplate? explicitTemplate,
        DataTemplateSelector? selector
    )
    {
        if (host is null)
        {
            return;
        }

        if (content is null)
        {
            host.Content = null;
            host.ContentTemplate = null;
            return;
        }

        var resolved = explicitTemplate ?? selector?.SelectTemplate(content, host);
        if (!ReferenceEquals(host.ContentTemplate, resolved))
        {
            host.ContentTemplate = resolved;
        }

        if (!ReferenceEquals(host.Content, content))
        {
            host.Content = content;
        }
    }

    private static void OnAuraPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DynamicIslandControl control)
        {
            control.RebuildAuraBrush();
        }
    }

    private static void OnGeometryPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DynamicIslandControl control && control.State != DynamicIslandState.Hidden)
        {
            control.UpdateSpringTargetFromSize(control._lastMeasuredSize, immediate: false);
        }
    }

    private static void OnCanExtendChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DynamicIslandControl control && e.NewValue is false && control.State == DynamicIslandState.Extended)
        {
            control.State = DynamicIslandState.Expanded;
        }
    }

    private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DynamicIslandControl control)
        {
            control.AttachItemsSource(e.NewValue as IEnumerable);
        }
    }

    private static void OnSelectedItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DynamicIslandControl control)
        {
            if (!control._isSyncingSelection)
            {
                control._isSyncingSelection = true;
                try
                {
                    int idx = e.NewValue is null ? -1 : control._items.IndexOf(e.NewValue);
                    if (control.SelectedItemIndex != idx)
                    {
                        control.SelectedItemIndex = idx;
                    }
                }
                finally
                {
                    control._isSyncingSelection = false;
                }
            }

            control.SyncActiveSlotHost(control.State);
            control._contentPanel?.InvalidateMeasure();
        }
    }

    private void AttachItemsSource(IEnumerable? source)
    {
        DetachItemsSource();
        if (source is INotifyCollectionChanged ncc)
        {
            _subscribedCollection = ncc;
            _subscribedCollection.CollectionChanged += OnItemsCollectionChanged;
        }
        RebuildItemsSnapshot();
    }

    private void DetachItemsSource()
    {
        if (_subscribedCollection is not null)
        {
            _subscribedCollection.CollectionChanged -= OnItemsCollectionChanged;
            _subscribedCollection = null;
        }
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RebuildItemsSnapshot();
    }

    private void RebuildItemsSnapshot()
    {
        _items.Clear();
        if (ItemsSource is not null)
        {
            foreach (var item in ItemsSource)
            {
                if (item is not null)
                {
                    _items.Add(item);
                }
            }
        }

        _isSyncingSelection = true;
        try
        {
            if (ItemCount != _items.Count)
            {
                ItemCount = _items.Count;
            }

            int idx = SelectedItem is null ? -1 : _items.IndexOf(SelectedItem);
            if (SelectedItemIndex != idx)
            {
                SelectedItemIndex = idx;
            }
        }
        finally
        {
            _isSyncingSelection = false;
        }

        SyncPipsPager(immediate: false);
        UpdateInteractiveWidthForState();
        SyncActiveSlotHost(State);
    }

    private static void OnPagerPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DynamicIslandControl control)
        {
            if (
                e.Property == SelectedItemIndexProperty
                && !control._isSyncingSelection
                && control._items.Count > 0
                && e.NewValue is int nextIdx
                && nextIdx >= 0
                && nextIdx < control._items.Count
            )
            {
                control._isSyncingSelection = true;
                try
                {
                    var nextItem = control._items[nextIdx];
                    if (!ReferenceEquals(control.SelectedItem, nextItem))
                    {
                        control.SelectedItem = nextItem;
                    }
                }
                finally
                {
                    control._isSyncingSelection = false;
                }
            }

            control.SyncPipsPager(immediate: false);
            control.UpdateInteractiveWidthForState();
        }
    }

    private static void OnShowIdleDotChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DynamicIslandControl control)
        {
            control.UpdateIdleDotPlacement(control.State);
            control.UpdateIdleDotVisibility(show: control.ShowIdleDot, immediate: false);
            control.IsHitTestVisible = control.State != DynamicIslandState.Hidden || control.ShowIdleDot;
            control.UpdateInteractiveWidthForState();
        }
    }

    private void UpdateIdleDotPlacement(DynamicIslandState state)
    {
        if (_idleDot is null)
        {
            return;
        }

        if (state == DynamicIslandState.Hidden)
        {
            Grid.SetColumn(_idleDot, 1);
            _idleDot.HorizontalAlignment = HorizontalAlignment.Center;
            _idleDot.Margin = new Thickness(0, 3, 0, 0);
        }
        else
        {
            Grid.SetColumn(_idleDot, 2);
            _idleDot.HorizontalAlignment = HorizontalAlignment.Left;
            _idleDot.Margin = new Thickness(8, 3, 0, 0);
        }
    }

    private void OnLightDismissPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!IsLightDismissEnabled)
        {
            return;
        }

        if (State is DynamicIslandState.Expanded or DynamicIslandState.Extended)
        {
            e.Handled = true;
            State = DynamicIslandState.Compact;
        }
    }

    private void OnControlKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape && State is DynamicIslandState.Expanded or DynamicIslandState.Extended)
        {
            e.Handled = true;
            State = DynamicIslandState.Compact;
        }
    }

    private void OnShellPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOver = true;
        UpdateAuraOpacity(hovered: true);
        if (State == DynamicIslandState.Compact && !_lastMeasuredSize.IsEmpty)
        {
            UpdateSpringTargetFromSize(_lastMeasuredSize, immediate: false);
        }
    }

    private void OnShellPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOver = false;
        _isShellPressed = false;
        _pendingCompactExpand = false;
        UpdateAuraOpacity(hovered: false);
        if (State == DynamicIslandState.Compact && !_lastMeasuredSize.IsEmpty)
        {
            UpdateSpringTargetFromSize(_lastMeasuredSize, immediate: false);
        }
    }

    private void OnShellPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (
            State == DynamicIslandState.Compact
            && !IsInsideButtonBase(e.OriginalSource as DependencyObject, _shell)
        )
        {
            _isShellPressed = true;
            _pendingCompactExpand = true;
            if (!_lastMeasuredSize.IsEmpty)
            {
                UpdateSpringTargetFromSize(_lastMeasuredSize, immediate: false);
            }
        }
    }

    private void OnShellPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isShellPressed)
        {
            return;
        }

        // 仅解除视觉按压态，保留 _pendingCompactExpand 供紧随其后的 Tapped 消费。
        _isShellPressed = false;
        if (State == DynamicIslandState.Compact && !_lastMeasuredSize.IsEmpty)
        {
            UpdateSpringTargetFromSize(_lastMeasuredSize, immediate: false);
        }
    }

    private void OnShellPointerCanceled(object sender, PointerRoutedEventArgs e)
    {
        ResetShellPressState();
    }

    private void OnShellPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        ResetShellPressState();
    }

    private void ResetShellPressState()
    {
        bool hadPress = _isShellPressed;
        _isShellPressed = false;
        _pendingCompactExpand = false;
        if (hadPress && State == DynamicIslandState.Compact && !_lastMeasuredSize.IsEmpty)
        {
            UpdateSpringTargetFromSize(_lastMeasuredSize, immediate: false);
        }
    }

    private void OnShellTapped(object sender, TappedRoutedEventArgs e)
    {
        bool shouldExpand = _pendingCompactExpand
            && State == DynamicIslandState.Compact
            && !IsInsideButtonBase(e.OriginalSource as DependencyObject, _shell);
        _isShellPressed = false;
        _pendingCompactExpand = false;

        if (shouldExpand)
        {
            e.Handled = true;
            State = DynamicIslandState.Expanded;
        }
    }

    private static bool IsInsideButtonBase(DependencyObject? source, DependencyObject? boundary)
    {
        var current = source;
        while (current is not null && !ReferenceEquals(current, boundary))
        {
            if (current is ButtonBase)
            {
                return true;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private void OnSlotSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ReferenceEquals(sender, GetPresenterForState(State)))
        {
            _contentPanel?.InvalidateMeasure();
        }
    }

    private void OnMeasuredContentSizeChanged(Size size)
    {
        if (State == DynamicIslandState.Hidden)
        {
            return;
        }

        _lastMeasuredSize = size;
        UpdateSpringTargetFromSize(size, immediate: _spring.CurrentWidth <= 0.5 && _spring.CurrentHeight <= 0.5);
    }

    private void ApplyState(DynamicIslandState state, bool immediate)
    {
        if (_shadowHost is null || _shell is null || _contentPanel is null)
        {
            return;
        }

        var previous = _appliedState;
        _appliedState = state;
        if (state != DynamicIslandState.Compact)
        {
            _isShellPressed = false;
            _pendingCompactExpand = false;
        }
        bool showIdle = ShowIdleDot;
        IsHitTestVisible = state != DynamicIslandState.Hidden || showIdle;

        if (_lightDismissLayer is not null)
        {
            bool showDismiss = state is DynamicIslandState.Expanded or DynamicIslandState.Extended && IsLightDismissEnabled;
            _lightDismissLayer.Visibility = showDismiss ? Visibility.Visible : Visibility.Collapsed;
            _lightDismissLayer.IsHitTestVisible = showDismiss;
        }

        UpdateIdleDotPlacement(state);
        UpdateIdleDotVisibility(show: showIdle, immediate: immediate);

        if (state == DynamicIslandState.Hidden)
        {
            UpdatePipsVisibility(show: false, immediate: immediate);
            EmitInteractiveWidth(showIdle ? 42.0 : 0.0);
            _contentPanel.ActiveElement = null;
            if (SelectedItem is null)
            {
                _lastMeasuredSize = Size.Empty;
            }

            if (immediate || previous == DynamicIslandState.Hidden)
            {
                _isHiding = false;
                _spring.Stop();
                _shadowHost.Visibility = Visibility.Collapsed;
                _shadowHost.IsHitTestVisible = false;
                SetPresenterImmediate(_compactHost, false);
                SetPresenterImmediate(_expandedHost, false);
                SetPresenterImmediate(_extendedHost, false);
                ClearSlotHost(_compactHost);
                ClearSlotHost(_expandedHost);
                ClearSlotHost(_extendedHost);
                SetShellOpacityAndScale(0f, 0.86f);
                return;
            }

            HideWithAnimation();
            return;
        }

        if (state == DynamicIslandState.Extended && !CanExtend)
        {
            State = DynamicIslandState.Expanded;
            return;
        }

        SyncActiveSlotHost(state);
        SyncPipsPager(immediate: immediate);

        _isHiding = false;
        long visVersion = ++_shellVisibilityVersion;

        bool wasHidden = previous == DynamicIslandState.Hidden || _shadowHost.Visibility == Visibility.Collapsed;
        _shadowHost.Visibility = Visibility.Visible;
        _shadowHost.IsHitTestVisible = true;

        var incoming = GetPresenterForState(state);
        _contentPanel.ActiveElement = incoming;

        TransitionSlots(incoming, immediate || wasHidden);

        if (wasHidden)
        {
            if (immediate)
            {
                SetShellOpacityAndScale(1f, 1f);
            }
            else
            {
                AnimateShellShow(visVersion);
            }
        }
        else
        {
            SetShellOpacityAndScale(1f, 1f);
        }

        _contentPanel.UpdateLayout();
        if (incoming is not null && (incoming.DesiredSize.Width > 0.5 || incoming.DesiredSize.Height > 0.5))
        {
            _lastMeasuredSize = incoming.DesiredSize;
            UpdateSpringTargetFromSize(_lastMeasuredSize, immediate: immediate || wasHidden);
        }
        else
        {
            _contentPanel.InvalidateMeasure();
        }
    }

    private void UpdateSpringTargetFromSize(Size contentSize, bool immediate)
    {
        if (State == DynamicIslandState.Hidden)
        {
            return;
        }

        double w = contentSize.Width;
        double h = contentSize.Height;
        double r;

        if (State == DynamicIslandState.Compact)
        {
            w = Math.Max(MinCompactWidth, w);
            h = Math.Max(MinCompactHeight, h);
            if (_isPointerOver)
            {
                w += Math.Max(0.0, HoverWidthExpansion);
            }
            if (_isShellPressed)
            {
                // 通过弹簧同步收紧布局尺寸，避免 Composition Scale 导致外部亚克力层与阴影错位。
                w = Math.Max(MinCompactWidth - 8.0, w - 8.0);
                h = Math.Max(28.0, h - 2.0);
            }
            r = Math.Min(h * 0.5, CompactMaxCornerRadius);
        }
        else if (State == DynamicIslandState.Expanded)
        {
            r = ExpandedCornerRadius;
        }
        else
        {
            r = ExtendedCornerRadius;
        }

        double effectiveMaxW = ActualWidth > 160.0
            ? Math.Min(MaxIslandWidth, ActualWidth - 88.0)
            : MaxIslandWidth;
        w = Math.Clamp(w, 0.0, Math.Max(MinCompactWidth, effectiveMaxW));
        double effectiveMaxH = ActualHeight > 200.0
            ? Math.Min(MaxIslandHeight, ActualHeight - 72.0)
            : MaxIslandHeight;
        h = Math.Clamp(h, 0.0, Math.Max(MinCompactHeight, effectiveMaxH));
        r = Math.Clamp(r, 0.0, Math.Min(w, h) * 0.5);

        bool hasSideChrome = ShouldShowPips() || ShowIdleDot;
        EmitInteractiveWidth(hasSideChrome ? w + 76.0 : w);
        _spring.SetTarget(w, h, r, immediate);
    }

    private void UpdateInteractiveWidthForState()
    {
        if (State == DynamicIslandState.Hidden)
        {
            EmitInteractiveWidth(ShowIdleDot ? 42.0 : 0.0);
            return;
        }

        if (_spring.TargetWidth > 0.5)
        {
            bool hasSideChrome = ShouldShowPips() || ShowIdleDot;
            EmitInteractiveWidth(hasSideChrome ? _spring.TargetWidth + 76.0 : _spring.TargetWidth);
        }
    }

    private bool ShouldShowPips() =>
        State is DynamicIslandState.Expanded or DynamicIslandState.Extended && ItemCount > 1;

    private void SyncPipsPager(bool immediate)
    {
        if (_pipsPager is not null)
        {
            _isSyncingPips = true;
            try
            {
                int count = Math.Max(0, ItemCount);
                _pipsPager.NumberOfPages = count;
                if (count > 0)
                {
                    int clamped = Math.Clamp(SelectedItemIndex, 0, count - 1);
                    if (_pipsPager.SelectedPageIndex != clamped)
                    {
                        _pipsPager.SelectedPageIndex = clamped;
                    }
                }
            }
            finally
            {
                _isSyncingPips = false;
            }
        }

        UpdatePipsVisibility(ShouldShowPips(), immediate);
    }

    private void UpdatePipsVisibility(bool show, bool immediate)
    {
        if (_pipsHost is null)
        {
            return;
        }

        long version = ++_pipsVisibilityVersion;
        var visual = ElementCompositionPreview.GetElementVisual(_pipsHost);
        var compositor = visual.Compositor;

        if (immediate)
        {
            visual.StopAnimation("Opacity");
            visual.StopAnimation("Translation");
            _pipsHost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _pipsHost.IsHitTestVisible = show;
            visual.Opacity = show ? 1f : 0f;
            visual.Properties.InsertVector3("Translation", Vector3.Zero);
            return;
        }

        if (show)
        {
            _pipsHost.Visibility = Visibility.Visible;
            _pipsHost.IsHitTestVisible = true;

            using var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.Duration = TimeSpan.FromMilliseconds(220);
            fade.InsertKeyFrame(1f, 1f);
            visual.StartAnimation("Opacity", fade);

            using var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f));
            using var slide = compositor.CreateVector3KeyFrameAnimation();
            slide.Duration = TimeSpan.FromMilliseconds(260);
            slide.InsertKeyFrame(0f, new Vector3(10f, 0f, 0f));
            slide.InsertKeyFrame(1f, Vector3.Zero, ease);
            visual.StartAnimation("Translation", slide);
        }
        else if (_pipsHost.Visibility == Visibility.Visible)
        {
            _pipsHost.IsHitTestVisible = false;

            using var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.Duration = TimeSpan.FromMilliseconds(140);
            fade.InsertKeyFrame(1f, 0f);
            visual.StartAnimation("Opacity", fade);

            using var slide = compositor.CreateVector3KeyFrameAnimation();
            slide.Duration = TimeSpan.FromMilliseconds(140);
            slide.InsertKeyFrame(1f, new Vector3(8f, 0f, 0f));
            visual.StartAnimation("Translation", slide);

            DispatcherQueue.TryEnqueue(
                DispatcherQueuePriority.Normal,
                async () =>
                {
                    await Task.Delay(160);
                    if (_pipsVisibilityVersion == version && !ShouldShowPips() && _pipsHost is not null)
                    {
                        _pipsHost.Visibility = Visibility.Collapsed;
                    }
                }
            );
        }
    }

    private void OnPipsPagerSelectedIndexChanged(PipsPager sender, PipsPagerSelectedIndexChangedEventArgs args)
    {
        if (_isSyncingPips || ItemCount <= 0)
        {
            return;
        }

        int next = Math.Clamp(sender.SelectedPageIndex, 0, ItemCount - 1);
        if (next != SelectedItemIndex)
        {
            SelectedItemIndex = next;
        }
    }

    private void OnWheelSwitch(object sender, PointerRoutedEventArgs e)
    {
        if (e.Handled || State == DynamicIslandState.Hidden || ItemCount <= 1)
        {
            return;
        }

        // 优先尊重内部可滚动区域（如拓展态中的任务日志列表），不抢占滚动。
        if (IsInsideScrollableViewer(e.OriginalSource as DependencyObject, _shell))
        {
            return;
        }

        long now = Environment.TickCount64;
        if (now - _lastWheelSwitchTicks < 180)
        {
            e.Handled = true;
            return;
        }

        int delta = e.GetCurrentPoint((UIElement?)_shell ?? this).Properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        _lastWheelSwitchTicks = now;
        int direction = delta < 0 ? 1 : -1;
        int current = SelectedItemIndex >= 0 ? SelectedItemIndex : 0;
        int next = (current + direction + ItemCount) % ItemCount;

        e.Handled = true;
        SelectedItemIndex = next;
        PlayWheelBounce(direction);
    }

    private static bool IsInsideScrollableViewer(DependencyObject? source, DependencyObject? boundary)
    {
        var current = source;
        while (current is not null && !ReferenceEquals(current, boundary))
        {
            if (current is ScrollViewer sv && sv.ScrollableHeight > 1.0)
            {
                return true;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private void PlayWheelBounce(int direction)
    {
        if (_shell is null)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(_shell);
        var compositor = visual.Compositor;
        float offset = direction > 0 ? 3.5f : -3.5f;

        using var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f));
        using var nudge = compositor.CreateVector3KeyFrameAnimation();
        nudge.Duration = TimeSpan.FromMilliseconds(220);
        nudge.InsertKeyFrame(0.0f, new Vector3(0f, offset, 0f));
        nudge.InsertKeyFrame(1.0f, Vector3.Zero, ease);
        visual.StartAnimation("Translation", nudge);
    }

    private void UpdateIdleDotVisibility(bool show, bool immediate)
    {
        if (_idleDot is null)
        {
            return;
        }

        long version = ++_idleVisibilityVersion;
        var visual = ElementCompositionPreview.GetElementVisual(_idleDot);
        var compositor = visual.Compositor;
        visual.CenterPoint = new Vector3(15f, 15f, 0f);

        if (immediate)
        {
            visual.StopAnimation("Opacity");
            visual.StopAnimation("Scale");
            _idleDot.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _idleDot.IsHitTestVisible = show;
            visual.Opacity = show ? 1f : 0f;
            visual.Scale = show ? Vector3.One : new Vector3(0.6f, 0.6f, 1f);
            if (show)
            {
                StartIdleBreathing();
            }
            else
            {
                StopIdleAnimations();
            }
            return;
        }

        if (show)
        {
            _idleDot.Visibility = Visibility.Visible;
            _idleDot.IsHitTestVisible = true;
            _isIdleHovered = false;
            _isIdlePressed = false;
            UpdateIdleDotThemeBrushes();

            using var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.Duration = TimeSpan.FromMilliseconds(240);
            fade.InsertKeyFrame(1f, 1f);
            visual.StartAnimation("Opacity", fade);

            using var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f));
            using var scale = compositor.CreateVector3KeyFrameAnimation();
            scale.Duration = TimeSpan.FromMilliseconds(300);
            scale.InsertKeyFrame(0f, new Vector3(0.55f, 0.55f, 1f));
            scale.InsertKeyFrame(1f, Vector3.One, ease);
            visual.StartAnimation("Scale", scale);

            StartIdleBreathing();
        }
        else
        {
            _idleDot.IsHitTestVisible = false;
            _isIdleHovered = false;
            _isIdlePressed = false;
            StopIdleAnimations();

            if (_idleDot.Visibility == Visibility.Visible)
            {
                using var fade = compositor.CreateScalarKeyFrameAnimation();
                fade.Duration = TimeSpan.FromMilliseconds(160);
                fade.InsertKeyFrame(1f, 0f);
                visual.StartAnimation("Opacity", fade);

                using var scale = compositor.CreateVector3KeyFrameAnimation();
                scale.Duration = TimeSpan.FromMilliseconds(160);
                scale.InsertKeyFrame(1f, new Vector3(0.5f, 0.5f, 1f));
                visual.StartAnimation("Scale", scale);

                DispatcherQueue.TryEnqueue(
                    DispatcherQueuePriority.Normal,
                    async () =>
                    {
                        await Task.Delay(180);
                        if (_idleVisibilityVersion == version && !ShowIdleDot && _idleDot is not null)
                        {
                            _idleDot.Visibility = Visibility.Collapsed;
                        }
                    }
                );
            }
        }
    }

    private void UpdateIdleDotThemeBrushes()
    {
        var accent = ResolveAccentColor();
        bool isLight = ActualTheme == ElementTheme.Light;

        if (_idleHalo is not null)
        {
            _idleHalo.Fill = DynamicIslandBrushCache.Get(
                Color.FromArgb((byte)(isLight ? 0x45 : 0x66), accent.R, accent.G, accent.B)
            );
        }

        if (_idleRipple is not null)
        {
            _idleRipple.Stroke = DynamicIslandBrushCache.Get(
                Color.FromArgb((byte)(isLight ? 0x88 : 0xB8), accent.R, accent.G, accent.B)
            );
        }

        if (_idleInnerDot is not null && !_isIdleHovered)
        {
            _idleInnerDot.Fill = DynamicIslandBrushCache.Get(
                isLight ? Color.FromArgb(0xE6, 0x0F, 0x17, 0x2A) : Color.FromArgb(0xF0, 0xF8, 0xFA, 0xFC)
            );
        }
    }

    private void StartIdleBreathing()
    {
        if (_isIdleHovered || _idleInnerDot is null || _idleOuterRing is null)
        {
            return;
        }

        var innerVisual = ElementCompositionPreview.GetElementVisual(_idleInnerDot);
        innerVisual.CenterPoint = new Vector3(4f, 4f, 0f);
        var ic = innerVisual.Compositor;

        using var innerEase = ic.CreateCubicBezierEasingFunction(new Vector2(0.45f, 0f), new Vector2(0.55f, 1f));
        using var innerScale = ic.CreateVector3KeyFrameAnimation();
        innerScale.Duration = TimeSpan.FromMilliseconds(2600);
        innerScale.IterationBehavior = AnimationIterationBehavior.Forever;
        innerScale.InsertKeyFrame(0.0f, new Vector3(0.90f, 0.90f, 1f), innerEase);
        innerScale.InsertKeyFrame(0.5f, new Vector3(1.08f, 1.08f, 1f), innerEase);
        innerScale.InsertKeyFrame(1.0f, new Vector3(0.90f, 0.90f, 1f), innerEase);
        innerVisual.StartAnimation("Scale", innerScale);

        using var innerOpacity = ic.CreateScalarKeyFrameAnimation();
        innerOpacity.Duration = TimeSpan.FromMilliseconds(2600);
        innerOpacity.IterationBehavior = AnimationIterationBehavior.Forever;
        innerOpacity.InsertKeyFrame(0.0f, 0.78f, innerEase);
        innerOpacity.InsertKeyFrame(0.5f, 1.0f, innerEase);
        innerOpacity.InsertKeyFrame(1.0f, 0.78f, innerEase);
        innerVisual.StartAnimation("Opacity", innerOpacity);

        var outerVisual = ElementCompositionPreview.GetElementVisual(_idleOuterRing);
        outerVisual.CenterPoint = new Vector3(10f, 10f, 0f);
        var oc = outerVisual.Compositor;

        using var outerScale = oc.CreateVector3KeyFrameAnimation();
        outerScale.Duration = TimeSpan.FromMilliseconds(2600);
        outerScale.IterationBehavior = AnimationIterationBehavior.Forever;
        outerScale.InsertKeyFrame(0.0f, new Vector3(0.98f, 0.98f, 1f), innerEase);
        outerScale.InsertKeyFrame(0.5f, new Vector3(1.04f, 1.04f, 1f), innerEase);
        outerScale.InsertKeyFrame(1.0f, new Vector3(0.98f, 0.98f, 1f), innerEase);
        outerVisual.StartAnimation("Scale", outerScale);
    }

    private void StopIdleAnimations()
    {
        if (_idleInnerDot is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleInnerDot);
            v.StopAnimation("Scale");
            v.StopAnimation("Opacity");
            v.StopAnimation("Translation");
        }
        if (_idleOuterRing is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleOuterRing);
            v.StopAnimation("Scale");
            v.StopAnimation("Translation");
        }
        if (_idleHalo is not null)
        {
            ElementCompositionPreview.GetElementVisual(_idleHalo).StopAnimation("Opacity");
        }
        if (_idleRipple is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleRipple);
            v.StopAnimation("Scale");
            v.StopAnimation("Opacity");
        }
    }

    private void OnIdleDotPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isIdleHovered = true;
        StopIdleAnimations();

        if (_idleOuterRing is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleOuterRing);
            v.CenterPoint = new Vector3(10f, 10f, 0f);
            using var spring = v.Compositor.CreateSpringVector3Animation();
            spring.DampingRatio = 0.58f;
            spring.Period = TimeSpan.FromMilliseconds(60);
            spring.FinalValue = new Vector3(1.28f, 1.28f, 1f);
            v.StartAnimation("Scale", spring);
        }

        if (_idleInnerDot is not null)
        {
            var accent = ResolveAccentColor();
            _idleInnerDot.Fill = DynamicIslandBrushCache.Get(accent);
            var v = ElementCompositionPreview.GetElementVisual(_idleInnerDot);
            v.CenterPoint = new Vector3(4f, 4f, 0f);
            v.Opacity = 1f;
            using var spring = v.Compositor.CreateSpringVector3Animation();
            spring.DampingRatio = 0.55f;
            spring.Period = TimeSpan.FromMilliseconds(55);
            spring.FinalValue = new Vector3(1.18f, 1.18f, 1f);
            v.StartAnimation("Scale", spring);
        }

        if (_idleHalo is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleHalo);
            using var fade = v.Compositor.CreateScalarKeyFrameAnimation();
            fade.Duration = TimeSpan.FromMilliseconds(180);
            fade.InsertKeyFrame(1f, 0.55f);
            v.StartAnimation("Opacity", fade);
        }

        if (_idleRipple is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleRipple);
            v.CenterPoint = new Vector3(10f, 10f, 0f);
            var c = v.Compositor;

            using var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f));
            using var scale = c.CreateVector3KeyFrameAnimation();
            scale.Duration = TimeSpan.FromMilliseconds(520);
            scale.InsertKeyFrame(0f, new Vector3(0.85f, 0.85f, 1f));
            scale.InsertKeyFrame(1f, new Vector3(1.75f, 1.75f, 1f), ease);
            v.StartAnimation("Scale", scale);

            using var op = c.CreateScalarKeyFrameAnimation();
            op.Duration = TimeSpan.FromMilliseconds(520);
            op.InsertKeyFrame(0f, 0.65f);
            op.InsertKeyFrame(1f, 0f);
            v.StartAnimation("Opacity", op);
        }
    }

    private void OnIdleDotPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isIdleHovered || _idleDot is null)
        {
            return;
        }

        var pos = e.GetCurrentPoint(_idleDot).Position;
        double nx = Math.Clamp((pos.X - _idleDot.ActualWidth * 0.5) / Math.Max(1.0, _idleDot.ActualWidth * 0.5), -1.0, 1.0);
        double ny = Math.Clamp((pos.Y - _idleDot.ActualHeight * 0.5) / Math.Max(1.0, _idleDot.ActualHeight * 0.5), -1.0, 1.0);

        if (_idleInnerDot is not null)
        {
            ElementCompositionPreview.GetElementVisual(_idleInnerDot)
                .Properties.InsertVector3("Translation", new Vector3((float)(nx * 2.8), (float)(ny * 2.8), 0f));
        }

        if (_idleOuterRing is not null)
        {
            ElementCompositionPreview.GetElementVisual(_idleOuterRing)
                .Properties.InsertVector3("Translation", new Vector3((float)(nx * 1.3), (float)(ny * 1.3), 0f));
        }
    }

    private void OnIdleDotPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _isIdlePressed = true;
        AnimateIdleScale(0.86f, 85);
    }

    private void OnIdleDotPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isIdlePressed)
        {
            return;
        }

        _isIdlePressed = false;
        if (_isIdleHovered)
        {
            AnimateIdleScale(1.28f, 1.18f, 140);
        }
        else
        {
            AnimateIdleScale(1.0f, 140);
        }
    }

    private void OnIdleDotPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isIdleHovered = false;
        _isIdlePressed = false;

        if (_idleOuterRing is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleOuterRing);
            v.Properties.InsertVector3("Translation", Vector3.Zero);
            using var spring = v.Compositor.CreateSpringVector3Animation();
            spring.DampingRatio = 0.72f;
            spring.Period = TimeSpan.FromMilliseconds(70);
            spring.FinalValue = Vector3.One;
            v.StartAnimation("Scale", spring);
        }

        if (_idleInnerDot is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleInnerDot);
            v.Properties.InsertVector3("Translation", Vector3.Zero);
            using var spring = v.Compositor.CreateSpringVector3Animation();
            spring.DampingRatio = 0.72f;
            spring.Period = TimeSpan.FromMilliseconds(70);
            spring.FinalValue = Vector3.One;
            v.StartAnimation("Scale", spring);
        }

        if (_idleHalo is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleHalo);
            using var fade = v.Compositor.CreateScalarKeyFrameAnimation();
            fade.Duration = TimeSpan.FromMilliseconds(220);
            fade.InsertKeyFrame(1f, 0f);
            v.StartAnimation("Opacity", fade);
        }

        UpdateIdleDotThemeBrushes();
        StartIdleBreathing();
    }

    private void OnIdleDotTapped(object sender, TappedRoutedEventArgs e)
    {
        e.Handled = true;
        IdleDotActivated?.Invoke(this, EventArgs.Empty);
        if (IdleDotCommand?.CanExecute(null) == true)
        {
            IdleDotCommand.Execute(null);
        }
    }

    private void AnimateIdleScale(float uniformScale, int durationMs) =>
        AnimateIdleScale(uniformScale, uniformScale, durationMs);

    private void AnimateIdleScale(float outerScale, float innerScale, int durationMs)
    {
        if (_idleOuterRing is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleOuterRing);
            v.CenterPoint = new Vector3(10f, 10f, 0f);
            using var anim = v.Compositor.CreateVector3KeyFrameAnimation();
            anim.Duration = TimeSpan.FromMilliseconds(durationMs);
            anim.InsertKeyFrame(1f, new Vector3(outerScale, outerScale, 1f));
            v.StartAnimation("Scale", anim);
        }

        if (_idleInnerDot is not null)
        {
            var v = ElementCompositionPreview.GetElementVisual(_idleInnerDot);
            v.CenterPoint = new Vector3(4f, 4f, 0f);
            using var anim = v.Compositor.CreateVector3KeyFrameAnimation();
            anim.Duration = TimeSpan.FromMilliseconds(durationMs);
            anim.InsertKeyFrame(1f, new Vector3(innerScale, innerScale, 1f));
            v.StartAnimation("Scale", anim);
        }
    }

    private void OnSpringUpdated(double width, double height, double cornerRadius)
    {
        if (_shell is null)
        {
            return;
        }

        _shell.Width = width;
        _shell.Height = height;

        var cr = new CornerRadius(cornerRadius);
        var innerCr = new CornerRadius(Math.Max(0.0, cornerRadius - 1.0));
        _shell.CornerRadius = cr;

        if (_backdrop is not null)
        {
            _backdrop.CornerRadius = innerCr;
        }

        if (_tintLayer is not null)
        {
            _tintLayer.CornerRadius = innerCr;
        }

        if (_shellBorder is not null)
        {
            _shellBorder.CornerRadius = cr;
        }

        if (_auraOverlay is not null)
        {
            _auraOverlay.CornerRadius = cr;
        }

        SyncShadowCornerRadius(cornerRadius);

        if (_clipGeometry is not null)
        {
            _clipGeometry.Size = new Vector2((float)width, (float)height);
            float rad = (float)cornerRadius;
            _clipGeometry.CornerRadius = new Vector2(rad, rad);
        }

        if (_auraVisual is not null)
        {
            _auraVisual.Size = new Vector2((float)width, (float)height);
        }

        var shellVisual = ElementCompositionPreview.GetElementVisual(_shell);
        shellVisual.CenterPoint = new Vector3((float)(width * 0.5), 0f, 0f);
    }

    private void SyncShadowCornerRadius(double cornerRadius)
    {
        if (_shadowHost is not null && Effects.GetShadow(_shadowHost) is AttachedCardShadow shadow)
        {
            shadow.CornerRadius = cornerRadius;
        }
    }

    private void OnSpringSettled()
    {
        if (_isHiding && _shadowHost is not null && State == DynamicIslandState.Hidden)
        {
            _isHiding = false;
            _shadowHost.Visibility = Visibility.Collapsed;
            _shadowHost.IsHitTestVisible = false;
        }
    }

    private void SetupContentClip()
    {
        if (_contentPanel is null)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(_contentPanel);
        var compositor = visual.Compositor;

        _clipGeometry ??= compositor.CreateRoundedRectangleGeometry();
        _contentClip ??= compositor.CreateGeometricClip(_clipGeometry);
        visual.Clip = _contentClip;

        if (_shell is not null && _shell.Width > 0 && _shell.Height > 0)
        {
            _clipGeometry.Size = new Vector2((float)_shell.Width, (float)_shell.Height);
            float r = (float)_spring.CurrentCornerRadius;
            _clipGeometry.CornerRadius = new Vector2(r, r);
        }
    }

    private void SetupAuraVisual()
    {
        if (_auraOverlay is null)
        {
            return;
        }

        var hostVisual = ElementCompositionPreview.GetElementVisual(_auraOverlay);
        var compositor = hostVisual.Compositor;

        _auraVisual ??= compositor.CreateSpriteVisual();
        _auraVisual.Opacity = _isPointerOver ? 0.28f : 0.16f;
        _clipGeometry ??= compositor.CreateRoundedRectangleGeometry();
        _auraClip ??= compositor.CreateGeometricClip(_clipGeometry);
        _auraVisual.Clip = _auraClip;
        ElementCompositionPreview.SetElementChildVisual(_auraOverlay, _auraVisual);
        RebuildAuraBrush();
    }

    private void RebuildAuraBrush()
    {
        if (_auraOverlay is null || _auraVisual is null)
        {
            return;
        }

        var compositor = _auraVisual.Compositor;
        var accent = ResolveAccentColor();
        bool isLight = ActualTheme == ElementTheme.Light;

        var oldBrush = _auraBrush;
        var brush = compositor.CreateRadialGradientBrush();
        brush.EllipseCenter = new Vector2(0.5f, 0.0f);
        brush.EllipseRadius = new Vector2(0.85f, 0.95f);
        brush.ColorStops.Add(
            compositor.CreateColorGradientStop(0.0f, Color.FromArgb((byte)(isLight ? 0x4E : 0x88), accent.R, accent.G, accent.B))
        );
        brush.ColorStops.Add(
            compositor.CreateColorGradientStop(0.55f, Color.FromArgb((byte)(isLight ? 0x16 : 0x24), accent.R, accent.G, accent.B))
        );
        brush.ColorStops.Add(compositor.CreateColorGradientStop(1.0f, Color.FromArgb(0x00, accent.R, accent.G, accent.B)));

        _auraBrush = brush;
        _auraVisual.Brush = brush;
        oldBrush?.Dispose();
    }

    private void UpdateAuraOpacity(bool hovered)
    {
        if (_auraVisual is null)
        {
            return;
        }

        using var anim = _auraVisual.Compositor.CreateScalarKeyFrameAnimation();
        anim.Duration = TimeSpan.FromMilliseconds(180);
        anim.InsertKeyFrame(1f, hovered ? 0.30f : 0.16f);
        _auraVisual.StartAnimation("Opacity", anim);
    }

    private Color ResolveAccentColor()
    {
        if (AccentColor.HasValue)
        {
            return AccentColor.Value;
        }

        if (Application.Current?.Resources.TryGetValue("SystemAccentColor", out var res) == true && res is Color c)
        {
            return c;
        }

        return Color.FromArgb(0xFF, 0x3B, 0x82, 0xF6);
    }

    private ContentPresenter? GetPresenterForState(DynamicIslandState state) => state switch
    {
        DynamicIslandState.Compact => _compactHost,
        DynamicIslandState.Expanded => _expandedHost,
        DynamicIslandState.Extended => _extendedHost,
        _ => null,
    };

    private void TransitionSlots(ContentPresenter? incoming, bool immediate)
    {
        long version = ++_slotTransitionVersion;
        ContentPresenter?[] all = [_compactHost, _expandedHost, _extendedHost];

        foreach (var host in all)
        {
            if (host is null)
            {
                continue;
            }

            bool isTarget = ReferenceEquals(host, incoming);
            if (immediate)
            {
                SetPresenterImmediate(host, isTarget);
                if (!isTarget)
                {
                    ClearSlotHost(host);
                }
                continue;
            }

            var visual = ElementCompositionPreview.GetElementVisual(host);
            var compositor = visual.Compositor;

            if (isTarget)
            {
                host.Visibility = Visibility.Visible;
                host.IsHitTestVisible = true;
                visual.CenterPoint = new Vector3(
                    (float)(host.ActualWidth > 0 ? host.ActualWidth * 0.5 : 0.0),
                    0f,
                    0f
                );

                using var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f));
                using var fadeIn = compositor.CreateScalarKeyFrameAnimation();
                fadeIn.Duration = TimeSpan.FromMilliseconds(220);
                fadeIn.DelayTime = TimeSpan.FromMilliseconds(55);
                fadeIn.InsertKeyFrame(0f, 0f);
                fadeIn.InsertKeyFrame(1f, 1f, ease);
                visual.Opacity = 0f;
                visual.StartAnimation("Opacity", fadeIn);

                using var scaleIn = compositor.CreateVector3KeyFrameAnimation();
                scaleIn.Duration = TimeSpan.FromMilliseconds(260);
                scaleIn.DelayTime = TimeSpan.FromMilliseconds(40);
                scaleIn.InsertKeyFrame(0f, new Vector3(0.95f, 0.95f, 1f));
                scaleIn.InsertKeyFrame(1f, Vector3.One, ease);
                visual.StartAnimation("Scale", scaleIn);
            }
            else if (host.Visibility == Visibility.Visible)
            {
                host.IsHitTestVisible = false;

                using var fadeOut = compositor.CreateScalarKeyFrameAnimation();
                fadeOut.Duration = TimeSpan.FromMilliseconds(120);
                fadeOut.InsertKeyFrame(1f, 0f);
                visual.StartAnimation("Opacity", fadeOut);

                using var scaleOut = compositor.CreateVector3KeyFrameAnimation();
                scaleOut.Duration = TimeSpan.FromMilliseconds(120);
                scaleOut.InsertKeyFrame(1f, new Vector3(0.96f, 0.96f, 1f));
                visual.StartAnimation("Scale", scaleOut);

                var capturedHost = host;
                DispatcherQueue.TryEnqueue(
                    DispatcherQueuePriority.Normal,
                    async () =>
                    {
                        await Task.Delay(140);
                        if (_slotTransitionVersion == version && !ReferenceEquals(capturedHost, incoming))
                        {
                            capturedHost.Visibility = Visibility.Collapsed;
                            ClearSlotHost(capturedHost);
                        }
                    }
                );
            }
            else
            {
                SetPresenterImmediate(host, false);
                ClearSlotHost(host);
            }
        }
    }

    private static void SetPresenterImmediate(ContentPresenter? host, bool visible)
    {
        if (host is null)
        {
            return;
        }

        host.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        host.IsHitTestVisible = visible;
        var visual = ElementCompositionPreview.GetElementVisual(host);
        visual.StopAnimation("Opacity");
        visual.StopAnimation("Scale");
        visual.Opacity = visible ? 1f : 0f;
        visual.Scale = Vector3.One;
    }

    private void AnimateShellShow(long version)
    {
        if (_shell is null)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(_shell);
        var compositor = visual.Compositor;

        using var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.Duration = TimeSpan.FromMilliseconds(200);
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f);
        visual.StartAnimation("Opacity", fade);

        using var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f));
        using var scale = compositor.CreateVector3KeyFrameAnimation();
        scale.Duration = TimeSpan.FromMilliseconds(280);
        scale.InsertKeyFrame(0f, new Vector3(0.86f, 0.86f, 1f));
        scale.InsertKeyFrame(1f, Vector3.One, ease);
        visual.StartAnimation("Scale", scale);

        _ = version;
    }

    private void HideWithAnimation()
    {
        if (_shell is null || _shadowHost is null)
        {
            return;
        }

        _isHiding = true;
        _shadowHost.IsHitTestVisible = false;
        long version = ++_shellVisibilityVersion;

        var visual = ElementCompositionPreview.GetElementVisual(_shell);
        var compositor = visual.Compositor;

        using var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.Duration = TimeSpan.FromMilliseconds(180);
        fade.InsertKeyFrame(1f, 0f);
        visual.StartAnimation("Opacity", fade);

        using var scale = compositor.CreateVector3KeyFrameAnimation();
        scale.Duration = TimeSpan.FromMilliseconds(180);
        scale.InsertKeyFrame(1f, new Vector3(0.84f, 0.84f, 1f));
        visual.StartAnimation("Scale", scale);

        DispatcherQueue.TryEnqueue(
            DispatcherQueuePriority.Normal,
            async () =>
            {
                await Task.Delay(200);
                if (_shellVisibilityVersion == version && State == DynamicIslandState.Hidden)
                {
                    _isHiding = false;
                    _spring.Stop();
                    if (_shadowHost is not null)
                    {
                        _shadowHost.Visibility = Visibility.Collapsed;
                    }
                    SetPresenterImmediate(_compactHost, false);
                    SetPresenterImmediate(_expandedHost, false);
                    SetPresenterImmediate(_extendedHost, false);
                    ClearSlotHost(_compactHost);
                    ClearSlotHost(_expandedHost);
                    ClearSlotHost(_extendedHost);
                }
            }
        );
    }

    private void SetShellOpacityAndScale(float opacity, float scale)
    {
        if (_shell is null)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(_shell);
        visual.StopAnimation("Opacity");
        visual.StopAnimation("Scale");
        visual.Opacity = opacity;
        visual.Scale = new Vector3(scale, scale, 1f);
    }

    private void EmitInteractiveWidth(double width)
    {
        if (Math.Abs(width - _lastInteractiveWidth) >= 1.0 || (width == 0.0 && _lastInteractiveWidth != 0.0))
        {
            _lastInteractiveWidth = width;
            InteractiveWidthChanged?.Invoke(width);
        }
    }
}
