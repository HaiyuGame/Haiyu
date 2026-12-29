using Haiyu.Guide.Contracts;
using Haiyu.Guide.Models;

namespace Haiyu.Guide.ViewModels;

/// <summary>
/// 连接 <see cref="IGuideService"/> 与 <c>GuideOverlayControl</c> / 标题栏 `?` 按钮的轻量宿主 ViewModel。
/// </summary>
public sealed partial class GuideHostViewModel : ObservableObject, IDisposable
{
    private readonly IGuideService _service;
    private readonly ObservableCollection<GuideStepItemViewModel> _steps = new();
    private readonly ObservableCollection<GuideFlowTabItemViewModel> _flowTabs = new();
    private string? _builtFlowId;
    private bool _disposed;

    public GuideHostViewModel(IGuideService service)
    {
        _service = service;
        _service.PropertyChanged += OnServicePropertyChanged;
        SyncAll();
    }

    public IGuideService Service => _service;

    public ObservableCollection<GuideStepItemViewModel> Steps => _steps;

    public ObservableCollection<GuideFlowTabItemViewModel> FlowTabs => _flowTabs;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial bool IsOverviewExpanded { get; set; }

    [ObservableProperty]
    public partial string FlowTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StepBadgeText { get; set; } = "00 / 00";

    [ObservableProperty]
    public partial string StepTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StepDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StepTip { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasStepTip { get; set; }

    [ObservableProperty]
    public partial string StepIconGlyph { get; set; } = "\uE946";

    [ObservableProperty]
    public partial string? CurrentAnchorId { get; set; }

    [ObservableProperty]
    public partial GuidePlacement CurrentPreferredPlacement { get; set; } = GuidePlacement.Auto;

    [ObservableProperty]
    public partial double CurrentHighlightPadding { get; set; } = 8.0;

    [ObservableProperty]
    public partial double CurrentHighlightCornerRadius { get; set; } = 10.0;

    [ObservableProperty]
    public partial GuideHighlightShape CurrentHighlightShape { get; set; } =
        GuideHighlightShape.RoundedRectangle;

    [ObservableProperty]
    public partial bool CanGoPrevious { get; set; }

    [ObservableProperty]
    public partial bool IsLastStep { get; set; }

    [ObservableProperty]
    public partial string PrimaryActionText { get; set; } = "下一步";

    [ObservableProperty]
    public partial string OverviewToggleText { get; set; } = "步骤总览";

    [ObservableProperty]
    public partial bool HasMultipleFlows { get; set; }

    [ObservableProperty]
    public partial bool HasUnseenGuideForCurrentScope { get; set; }

    [ObservableProperty]
    public partial GuideFlowTabItemViewModel? SelectedFlowTab { get; set; }

    [ObservableProperty]
    public partial GuideStepItemViewModel? SelectedStep { get; set; }

    public Task InitializeAsync(CancellationToken ct = default) => _service.InitializeAsync(ct);

    public void SetCurrentScope(string scopeKey) => _service.SetCurrentScope(scopeKey);

    [RelayCommand]
    private void ToggleCurrentScopeGuide()
    {
        if (_service.IsOpen)
        {
            _service.Dismiss(markAsSeen: true);
        }
        else
        {
            _service.StartForCurrentScope(expandOverview: false);
        }
    }

    [RelayCommand]
    private void StartFlow(string? flowId)
    {
        if (!string.IsNullOrWhiteSpace(flowId))
        {
            _service.StartFlow(flowId);
        }
    }

    [RelayCommand]
    private void SwitchFlow(GuideFlowTabItemViewModel? tab)
    {
        if (tab is not null && !string.IsNullOrWhiteSpace(tab.FlowId))
        {
            _service.SwitchFlow(tab.FlowId);
        }
    }

    [RelayCommand]
    private void NextStep() => _service.NextStep();

    [RelayCommand]
    private void PreviousStep() => _service.PreviousStep();

    [RelayCommand]
    private void JumpToStep(GuideStepItemViewModel? item)
    {
        if (item is not null)
        {
            _service.JumpToStep(item.Index);
        }
    }

    [RelayCommand]
    private void ToggleOverview() => _service.ToggleOverview();

    [RelayCommand]
    private void Dismiss() => _service.Dismiss(markAsSeen: true);

    [RelayCommand]
    private void Complete() => _service.Complete();

    private void OnServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        SyncAll();
    }

    private void SyncAll()
    {
        IsOpen = _service.IsOpen;
        IsOverviewExpanded = _service.IsOverviewExpanded;
        HasUnseenGuideForCurrentScope = _service.HasUnseenGuideForCurrentScope;
        OverviewToggleText = _service.IsOverviewExpanded ? "收起目录" : "步骤总览";

        SyncFlowTabs();

        var flow = _service.CurrentFlow;
        var step = _service.CurrentStep;
        int index = _service.CurrentStepIndex;

        if (flow is null || step is null || index < 0)
        {
            _builtFlowId = null;
            _steps.Clear();
            SelectedStep = null;
            FlowTitle = string.Empty;
            StepBadgeText = "00 / 00";
            StepTitle = string.Empty;
            StepDescription = string.Empty;
            StepTip = string.Empty;
            HasStepTip = false;
            StepIconGlyph = "\uE946";
            CurrentAnchorId = null;
            CanGoPrevious = false;
            IsLastStep = false;
            PrimaryActionText = "下一步";
            return;
        }

        FlowTitle = flow.Title;
        StepBadgeText = $"{index + 1:00} / {flow.Steps.Count:00}";
        StepTitle = step.Title;
        StepDescription = step.Description;
        StepTip = step.Tip ?? string.Empty;
        HasStepTip = !string.IsNullOrWhiteSpace(step.Tip);
        StepIconGlyph = step.IconGlyph;
        CurrentAnchorId = step.AnchorId;
        CurrentPreferredPlacement = step.PreferredPlacement;
        CurrentHighlightPadding = step.HighlightPadding;
        CurrentHighlightCornerRadius = step.HighlightCornerRadius;
        CurrentHighlightShape = step.Shape;
        CanGoPrevious = _service.CanGoPrevious;
        IsLastStep = _service.IsLastStep;
        PrimaryActionText = _service.IsLastStep ? "完成引导" : "下一步";

        if (!string.Equals(_builtFlowId, flow.FlowId, StringComparison.Ordinal))
        {
            _builtFlowId = flow.FlowId;
            _steps.Clear();
            for (int i = 0; i < flow.Steps.Count; i++)
            {
                var item = flow.Steps[i];
                _steps.Add(new GuideStepItemViewModel(i, item.Title, item.IconGlyph));
            }
        }

        for (int i = 0; i < _steps.Count; i++)
        {
            _steps[i].IsCurrent = i == index;
            _steps[i].IsCompleted = i < index;
        }

        SelectedStep = index >= 0 && index < _steps.Count ? _steps[index] : null;
    }

    private void SyncFlowTabs()
    {
        var available = _service.AvailableFlowsForCurrentScope;
        HasMultipleFlows = available.Count > 1;

        bool sameSequence =
            _flowTabs.Count == available.Count
            && _flowTabs
                .Zip(available, (tab, flow) => string.Equals(tab.FlowId, flow.FlowId, StringComparison.Ordinal))
                .All(match => match);

        if (!sameSequence)
        {
            _flowTabs.Clear();
            foreach (var flow in available)
            {
                _flowTabs.Add(new GuideFlowTabItemViewModel(flow.FlowId, flow.Title));
            }
        }

        string? currentFlowId = _service.CurrentFlow?.FlowId;
        foreach (var tab in _flowTabs)
        {
            tab.IsSelected =
                currentFlowId is not null
                && string.Equals(tab.FlowId, currentFlowId, StringComparison.Ordinal);
        }

        SelectedFlowTab = _flowTabs.FirstOrDefault(tab => tab.IsSelected);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _service.PropertyChanged -= OnServicePropertyChanged;
        _steps.Clear();
        _flowTabs.Clear();
    }
}
