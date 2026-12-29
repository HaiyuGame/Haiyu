using Haiyu.Guide.Contracts;
using Haiyu.Guide.Messages;
using Haiyu.Guide.Models;

namespace Haiyu.Guide.Services;

/// <summary>
/// 操作指引默认调度服务实现。
/// 负责流程索引、页面作用域匹配、步骤状态流转、已读持久化以及弱引用消息广播。
/// </summary>
public sealed partial class GuideService : ObservableObject, IGuideService, IDisposable
{
    private readonly IGuidePersistence? _persistence;
    private readonly Dictionary<string, GuideFlowDescriptor> _flowsById = new(
        StringComparer.Ordinal
    );
    private readonly List<GuideFlowDescriptor> _flowOrder = new();
    private readonly HashSet<string> _completedKeys = new(StringComparer.Ordinal);
    private bool _initialized;
    private bool _disposed;

    private bool _isOpen;
    private bool _isOverviewExpanded;
    private string _currentScopeKey = string.Empty;
    private GuideFlowDescriptor? _currentFlow;
    private int _currentStepIndex = -1;
    private IReadOnlyList<GuideFlowDescriptor> _availableFlows = Array.Empty<GuideFlowDescriptor>();

    public GuideService(
        IEnumerable<IGuideFlowProvider> providers,
        IGuidePersistence? persistence = null
    )
    {
        _persistence = persistence;

        foreach (var provider in providers)
        {
            foreach (var flow in provider.GetFlows())
            {
                RegisterFlowInternal(flow);
            }
        }

        RebuildAvailableFlows();
    }

    public bool IsOpen
    {
        get => _isOpen;
        private set
        {
            if (SetProperty(ref _isOpen, value))
            {
                BroadcastState();
            }
        }
    }

    public bool IsOverviewExpanded
    {
        get => _isOverviewExpanded;
        private set => SetProperty(ref _isOverviewExpanded, value);
    }

    public string CurrentScopeKey => _currentScopeKey;

    public GuideFlowDescriptor? CurrentFlow
    {
        get => _currentFlow;
        private set
        {
            if (SetProperty(ref _currentFlow, value))
            {
                OnPropertyChanged(nameof(TotalSteps));
                OnPropertyChanged(nameof(CurrentStep));
                OnPropertyChanged(nameof(CanGoPrevious));
                OnPropertyChanged(nameof(CanGoNext));
                OnPropertyChanged(nameof(IsLastStep));
            }
        }
    }

    public GuideStepDescriptor? CurrentStep =>
        _currentFlow is not null
        && _currentStepIndex >= 0
        && _currentStepIndex < _currentFlow.Steps.Count
            ? _currentFlow.Steps[_currentStepIndex]
            : null;

    public int CurrentStepIndex
    {
        get => _currentStepIndex;
        private set
        {
            if (SetProperty(ref _currentStepIndex, value))
            {
                OnPropertyChanged(nameof(CurrentStep));
                OnPropertyChanged(nameof(CanGoPrevious));
                OnPropertyChanged(nameof(CanGoNext));
                OnPropertyChanged(nameof(IsLastStep));
                BroadcastState();
            }
        }
    }

    public int TotalSteps => _currentFlow?.Steps.Count ?? 0;

    public bool CanGoPrevious => _currentFlow is not null && _currentStepIndex > 0;

    public bool CanGoNext =>
        _currentFlow is not null && _currentStepIndex < _currentFlow.Steps.Count - 1;

    public bool IsLastStep =>
        _currentFlow is not null
        && _currentFlow.Steps.Count > 0
        && _currentStepIndex == _currentFlow.Steps.Count - 1;

    public bool HasUnseenGuideForCurrentScope =>
        _availableFlows.Any(flow =>
            string.Equals(flow.ScopeKey, _currentScopeKey, StringComparison.OrdinalIgnoreCase)
            && !IsFlowSeen(flow)
        );

    public IReadOnlyList<GuideFlowDescriptor> AvailableFlowsForCurrentScope => _availableFlows;

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        if (_disposed || _initialized)
        {
            return;
        }

        _initialized = true;
        if (_persistence is null)
        {
            return;
        }

        try
        {
            var keys = await _persistence.LoadCompletedKeysAsync(ct);
            if (_disposed)
            {
                return;
            }

            foreach (var key in keys)
            {
                if (!string.IsNullOrWhiteSpace(key))
                {
                    _completedKeys.Add(key);
                }
            }

            OnPropertyChanged(nameof(HasUnseenGuideForCurrentScope));
        }
        catch (OperationCanceledException)
        {
            // 忽略正常取消。
        }
        catch
        {
            // 持久化读取失败不应影响主界面运行。
        }
    }

    public void RegisterFlow(GuideFlowDescriptor flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        RegisterFlowInternal(flow);
        RebuildAvailableFlows();
        OnPropertyChanged(nameof(HasUnseenGuideForCurrentScope));
    }

    public void SetCurrentScope(string scopeKey)
    {
        scopeKey ??= string.Empty;
        if (string.Equals(_currentScopeKey, scopeKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _currentScopeKey = scopeKey;
        OnPropertyChanged(nameof(CurrentScopeKey));

        // 切离当前页面专属流程时自动收起，避免聚光灯指向已卸载页面。
        if (_isOpen && _currentFlow is not null && !_currentFlow.IsGlobal)
        {
            Dismiss(markAsSeen: false);
        }

        RebuildAvailableFlows();
        OnPropertyChanged(nameof(HasUnseenGuideForCurrentScope));
    }

    public void StartForCurrentScope(bool expandOverview = false)
    {
        if (_disposed)
        {
            return;
        }

        RebuildAvailableFlows();
        var preferred = _availableFlows.FirstOrDefault();
        if (preferred is null)
        {
            return;
        }

        StartFlow(preferred.FlowId, startStepIndex: 0, expandOverview: expandOverview);
    }

    public void StartFlow(string flowId, int startStepIndex = 0, bool expandOverview = false)
    {
        if (_disposed || string.IsNullOrWhiteSpace(flowId))
        {
            return;
        }

        if (!_flowsById.TryGetValue(flowId, out var flow) || flow.Steps.Count == 0)
        {
            return;
        }

        int clampedIndex = Math.Clamp(startStepIndex, 0, flow.Steps.Count - 1);
        CurrentFlow = flow;
        IsOverviewExpanded = expandOverview;
        CurrentStepIndex = clampedIndex;
        IsOpen = true;
    }

    public void SwitchFlow(string flowId)
    {
        if (_disposed || string.IsNullOrWhiteSpace(flowId))
        {
            return;
        }

        if (!_flowsById.TryGetValue(flowId, out var flow) || flow.Steps.Count == 0)
        {
            return;
        }

        if (ReferenceEquals(_currentFlow, flow) && _isOpen)
        {
            return;
        }

        CurrentFlow = flow;
        CurrentStepIndex = 0;
        IsOpen = true;
    }

    public void NextStep()
    {
        if (!_isOpen || _currentFlow is null)
        {
            return;
        }

        if (_currentStepIndex < _currentFlow.Steps.Count - 1)
        {
            CurrentStepIndex++;
        }
        else
        {
            Complete();
        }
    }

    public void PreviousStep()
    {
        if (!_isOpen || _currentFlow is null)
        {
            return;
        }

        if (_currentStepIndex > 0)
        {
            CurrentStepIndex--;
        }
    }

    public void JumpToStep(int index)
    {
        if (!_isOpen || _currentFlow is null || _currentFlow.Steps.Count == 0)
        {
            return;
        }

        CurrentStepIndex = Math.Clamp(index, 0, _currentFlow.Steps.Count - 1);
    }

    public void ToggleOverview()
    {
        if (!_isOpen)
        {
            return;
        }

        IsOverviewExpanded = !IsOverviewExpanded;
    }

    public void Complete()
    {
        if (_currentFlow is not null)
        {
            MarkFlowSeen(_currentFlow);
        }

        CloseInternal();
    }

    public void Dismiss(bool markAsSeen = true)
    {
        if (markAsSeen && _currentFlow is not null)
        {
            MarkFlowSeen(_currentFlow);
        }

        CloseInternal();
    }

    public bool IsFlowSeen(GuideFlowDescriptor flow)
    {
        return flow is not null && _completedKeys.Contains(flow.CompletionKey);
    }

    private void RegisterFlowInternal(GuideFlowDescriptor flow)
    {
        if (flow is null || string.IsNullOrWhiteSpace(flow.FlowId) || flow.Steps.Count == 0)
        {
            return;
        }

        if (_flowsById.ContainsKey(flow.FlowId))
        {
            int idx = _flowOrder.FindIndex(f =>
                string.Equals(f.FlowId, flow.FlowId, StringComparison.Ordinal)
            );
            if (idx >= 0)
            {
                _flowOrder[idx] = flow;
            }
        }
        else
        {
            _flowOrder.Add(flow);
        }

        _flowsById[flow.FlowId] = flow;
    }

    private void RebuildAvailableFlows()
    {
        var result = new List<GuideFlowDescriptor>(4);

        foreach (var flow in _flowOrder)
        {
            if (
                !flow.IsGlobal
                && string.Equals(flow.ScopeKey, _currentScopeKey, StringComparison.OrdinalIgnoreCase)
            )
            {
                result.Add(flow);
            }
        }

        foreach (var flow in _flowOrder)
        {
            if (flow.IsGlobal)
            {
                result.Add(flow);
            }
        }

        _availableFlows = result;
        OnPropertyChanged(nameof(AvailableFlowsForCurrentScope));
    }

    private void MarkFlowSeen(GuideFlowDescriptor flow)
    {
        if (!_completedKeys.Add(flow.CompletionKey))
        {
            return;
        }

        OnPropertyChanged(nameof(HasUnseenGuideForCurrentScope));

        if (_persistence is null)
        {
            return;
        }

        var snapshot = _completedKeys.ToArray();
        _ = Task.Run(async () =>
        {
            try
            {
                await _persistence.SaveCompletedKeysAsync(snapshot).ConfigureAwait(false);
            }
            catch
            {
                // 静默忽略保存失败，防止影响交互关闭流畅度。
            }
        });
    }

    private void CloseInternal()
    {
        IsOverviewExpanded = false;
        IsOpen = false;
        CurrentFlow = null;
        CurrentStepIndex = -1;
    }

    private void BroadcastState()
    {
        WeakReferenceMessenger.Default.Send(
            new GuideStateChangedMessage(_isOpen, _currentFlow?.FlowId, _currentStepIndex)
        );
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseInternal();
    }
}
