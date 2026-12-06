using System.Numerics;
using Haiyu.Common.Contracts;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;

namespace Haiyu.Pages.Settings;

public sealed partial class HomeSettingPage : Page, IPage
{
    public HomeSettingPage() => InitializeComponent();
    public Type PageType => typeof(HomeSettingPage);
    public SettingViewModel ViewModel { get; private set; } = null!;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel = (SettingViewModel)e.Parameter;
        Bindings.Update();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        Release();
        base.OnNavigatedFrom(e);
    }

    internal void Release()
    {
        Bindings.StopTracking();
        ViewModel = null!;
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string key })
            ViewModel.SettingNavigation.Open(key, ViewModel);
    }

    private void HeroIcon_PointerEntered(object sender, PointerRoutedEventArgs e)
        => AnimateHeroIconScale(sender, 1.16f);

    private void HeroIcon_PointerExited(object sender, PointerRoutedEventArgs e)
        => AnimateHeroIconScale(sender, 1.0f);

    private static void AnimateHeroIconScale(object sender, float targetScale)
    {
        if (sender is not FrameworkElement el) return;
        var visual = ElementCompositionPreview.GetElementVisual(el);
        visual.CenterPoint = new Vector3((float)el.ActualWidth * 0.5f, (float)el.ActualHeight * 0.5f, 0f);
        using var anim = visual.Compositor.CreateSpringVector3Animation();
        anim.FinalValue = new Vector3(targetScale, targetScale, 1f);
        anim.DampingRatio = 0.55f;
        anim.Period = TimeSpan.FromMilliseconds(220);
        visual.StartAnimation("Scale", anim);
    }
}
