using Haiyu.DynamicIsland.Messages;
using Haiyu.DynamicIsland.Models.Music;
using Microsoft.Xaml.Interactivity;

namespace Haiyu.DynamicIsland.Behaviors;

/// <summary>
/// 曲目列表封面按需懒加载行为。监听 <see cref="ListViewBase.ContainerContentChanging"/> 并在卸载时自动解绑，
/// </summary>
public sealed class TrackCoverLazyLoadBehavior : Behavior<ListViewBase>
{
    protected override void OnAttached()
    {
        base.OnAttached();
        if (AssociatedObject is null)
        {
            return;
        }

        AssociatedObject.ContainerContentChanging += OnContainerContentChanging;
        AssociatedObject.Unloaded += OnUnloaded;
    }

    protected override void OnDetaching()
    {
        Unsubscribe();
        base.OnDetaching();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Unsubscribe();
    }

    private void Unsubscribe()
    {
        if (AssociatedObject is null)
        {
            return;
        }

        AssociatedObject.ContainerContentChanging -= OnContainerContentChanging;
        AssociatedObject.Unloaded -= OnUnloaded;
    }

    private static void OnContainerContentChanging(
        ListViewBase sender,
        ContainerContentChangingEventArgs args
    )
    {
        if (args.InRecycleQueue)
        {
            return;
        }

        if (args.Item is MusicTrackItem item
            && item.CoverImage is null
            && !string.IsNullOrWhiteSpace(item.CoverPath))
        {
            WeakReferenceMessenger.Default.Send(
                new RequestMusicCoverMessage(item.Source, item.CoverPath)
            );
        }
    }
}
