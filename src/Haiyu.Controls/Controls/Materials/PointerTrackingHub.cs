using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;

namespace Haiyu.Controls;

/// <summary>
/// Shares a single handledEventsToo pointer subscription per XamlRoot content root
/// so background parallax and multiple InAppAcrylicVisual spotlight surfaces
/// track cursor movement without duplicating window-level event handlers.
/// </summary>
internal sealed class PointerTrackingHub
{
    private static readonly ConditionalWeakTable<UIElement, PointerTrackingHub> Hubs = new();

    private readonly UIElement root;
    private readonly List<IPointerTrackingListener> listeners = [];
    private readonly PointerEventHandler movedHandler;
    private readonly PointerEventHandler exitedHandler;
    private bool attached;

    private PointerTrackingHub(UIElement root)
    {
        this.root = root;
        movedHandler = OnPointerMoved;
        exitedHandler = OnPointerExited;
    }

    internal static PointerTrackingHub? Subscribe(FrameworkElement element, IPointerTrackingListener listener)
    {
        if (element.XamlRoot?.Content is not UIElement root)
        {
            return null;
        }

        var hub = Hubs.GetValue(root, static r => new PointerTrackingHub(r));
        hub.Add(listener);
        return hub;
    }

    internal UIElement Root => root;

    internal void Unsubscribe(IPointerTrackingListener listener)
    {
        listeners.Remove(listener);
        if (listeners.Count == 0 && attached)
        {
            root.RemoveHandler(UIElement.PointerMovedEvent, movedHandler);
            root.RemoveHandler(UIElement.PointerExitedEvent, exitedHandler);
            attached = false;
        }
    }

    private void Add(IPointerTrackingListener listener)
    {
        if (!listeners.Contains(listener))
        {
            listeners.Add(listener);
        }

        if (!attached)
        {
            root.AddHandler(UIElement.PointerMovedEvent, movedHandler, true);
            root.AddHandler(UIElement.PointerExitedEvent, exitedHandler, true);
            attached = true;
        }
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (listeners.Count == 0) return;
        var point = e.GetCurrentPoint(root).Position;
        var snapshot = listeners.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            snapshot[i].OnRootPointerMoved(root, point);
        }
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (listeners.Count == 0) return;
        var snapshot = listeners.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            snapshot[i].OnRootPointerExited();
        }
    }
}

internal interface IPointerTrackingListener
{
    void OnRootPointerMoved(UIElement root, Point position);
    void OnRootPointerExited();
}
