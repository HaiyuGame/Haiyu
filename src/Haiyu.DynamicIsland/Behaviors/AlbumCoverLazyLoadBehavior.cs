using Haiyu.DynamicIsland.Messages;
using Haiyu.DynamicIsland.Models.Music;
using Microsoft.Xaml.Interactivity;

namespace Haiyu.DynamicIsland.Behaviors;

/// <summary>
/// 专辑下拉框封面按需懒加载行为。监听容器加载与数据上下文变更并在卸载时自动解绑，
/// 通过弱引用消息请求封面缩略图，避免一次预拉大量专辑封面。
/// </summary>
public sealed class AlbumCoverLazyLoadBehavior : Behavior<FrameworkElement>
{
    protected override void OnAttached()
    {
        base.OnAttached();
        if (AssociatedObject is null)
        {
            return;
        }

        AssociatedObject.Loaded += OnLoaded;
        AssociatedObject.DataContextChanged += OnDataContextChanged;
        AssociatedObject.Unloaded += OnUnloaded;
        TryRequestCover(AssociatedObject.DataContext);
    }

    protected override void OnDetaching()
    {
        Unsubscribe();
        base.OnDetaching();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        TryRequestCover((sender as FrameworkElement)?.DataContext);
    }

    private void OnDataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        TryRequestCover(args.NewValue);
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

        AssociatedObject.Loaded -= OnLoaded;
        AssociatedObject.DataContextChanged -= OnDataContextChanged;
        AssociatedObject.Unloaded -= OnUnloaded;
    }

    private static void TryRequestCover(object? dataContext)
    {
        if (dataContext is MusicAlbumItem { IsAllAlbums: false, CoverImage: null, CoverPath: { Length: > 0 } coverPath } item)
        {
            WeakReferenceMessenger.Default.Send(
                new RequestMusicCoverMessage(item.Source, coverPath)
            );
        }
    }
}
