using Haiyu.DynamicIsland.Messages;

namespace Haiyu.DynamicIsland.Models.Music;

/// <summary>
/// 灵动岛音乐拓展视图中的分类筛选芯片项。
/// 通过 <see cref="WeakReferenceMessenger"/> 派发选中事件，避免持有外部 <c>ViewModel</c> 强引用。
/// </summary>
public sealed partial class MusicCategoryItem : ObservableObject
{
    public MusicCategoryItem(Category category, Color accentColor)
    {
        Category = category;
        AccentColor = accentColor;
    }

    public Category Category { get; }

    public string Id => Category.Id;

    public string Name => Category.Name;

    public Color AccentColor { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedVisibility), nameof(UnselectedVisibility))]
    public partial bool IsSelected { get; set; }

    public Visibility SelectedVisibility => IsSelected ? Visibility.Visible : Visibility.Collapsed;

    public Visibility UnselectedVisibility => IsSelected ? Visibility.Collapsed : Visibility.Visible;

    [RelayCommand]
    private void Select() =>
        WeakReferenceMessenger.Default.Send(new SelectMusicCategoryMessage(this));
}
