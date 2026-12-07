using System.Collections.Specialized;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Xaml.Interactivity;

namespace Haiyu.Behaviors;

public sealed class FilpViewAutoPlayBehavior : Behavior<FlipView>
{
    private DispatcherTimer? _timer;
    private INotifyCollectionChanged? _observedCollection;

    public DispatcherTimer? Timer
    {
        get => _timer;
        private set => _timer = value;
    }

    public bool IsPlay
    {
        get => (bool)GetValue(IsPlayProperty);
        set => SetValue(IsPlayProperty, value);
    }

    public static readonly DependencyProperty IsPlayProperty = DependencyProperty.Register(
        "IsPlay",
        typeof(bool),
        typeof(FilpViewAutoPlayBehavior),
        new PropertyMetadata(false, IsPlayCallback)
    );

    public TimeSpan Duration
    {
        get => (TimeSpan)GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    public static readonly DependencyProperty DurationProperty = DependencyProperty.Register(
        "Duration",
        typeof(TimeSpan),
        typeof(FilpViewAutoPlayBehavior), // 修复：owner 类型应为行为本身
        new PropertyMetadata(TimeSpan.FromSeconds(3), DurationCallback)
    );

    private static void IsPlayCallback(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FilpViewAutoPlayBehavior b)
        {
            b.Update();
        }
    }

    private static void DurationCallback(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FilpViewAutoPlayBehavior b && b.Timer != null)
        {
            b.Timer.Interval = (TimeSpan)e.NewValue;
        }
    }

    protected override void OnAttached()
    {
        base.OnAttached();
        if (AssociatedObject is not null)
        {
            AssociatedObject.Unloaded -= OnAssociatedObjectUnloaded;
            AssociatedObject.Unloaded += OnAssociatedObjectUnloaded;
        }
        SubscribeCollectionChanged();
        Update();
    }

    protected override void OnDetaching()
    {
        if (AssociatedObject is not null)
        {
            AssociatedObject.Unloaded -= OnAssociatedObjectUnloaded;
        }
        UnsubscribeCollectionChanged();
        StopTimer();
        base.OnDetaching();
    }

    private void OnAssociatedObjectUnloaded(object sender, RoutedEventArgs e)
    {
        UnsubscribeCollectionChanged();
        StopTimer();
    }

    private void Update()
    {
        StopTimer();

        if (!IsPlay)
        {
            return;
        }

        Timer = new DispatcherTimer { Interval = Duration };
        Timer.Tick += Timer_Tick;
        Timer.Start();
    }

    private void StopTimer()
    {
        if (Timer != null)
        {
            Timer.Tick -= Timer_Tick;
            Timer.Stop();
            Timer = null;
        }
    }

    private void SubscribeCollectionChanged()
    {
        UnsubscribeCollectionChanged();

        if (AssociatedObject?.ItemsSource is INotifyCollectionChanged collection)
        {
            _observedCollection = collection;
            _observedCollection.CollectionChanged += OnItemsSourceCollectionChanged;
        }
    }

    private void UnsubscribeCollectionChanged()
    {
        if (_observedCollection != null)
        {
            _observedCollection.CollectionChanged -= OnItemsSourceCollectionChanged;
            _observedCollection = null;
        }
    }

    private void OnItemsSourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        StopTimer();

        if (IsPlay && AssociatedObject != null)
        {
            DispatcherQueue.TryEnqueue(
                Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                () =>
                {
                    if (IsPlay && AssociatedObject != null && Timer == null)
                    {
                        Timer = new DispatcherTimer { Interval = Duration };
                        Timer.Tick += Timer_Tick;
                        Timer.Start();
                    }
                }
            );
        }
    }

    private void Timer_Tick(object? sender, object e)
    {
        if (!IsPlay)
        {
            return;
        }

        var flipView = AssociatedObject;
        if (flipView == null)
        {
            return;
        }

        var count = flipView.Items.Count;
        if (count <= 1)
        {
            return;
        }

        var index = flipView.SelectedIndex;
        if (index < 0 || index >= count)
        {
            return;
        }

        flipView.SelectedIndex = (index == count - 1) ? 0 : index + 1;
    }
}
