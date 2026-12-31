namespace Haiyu.Services;

public sealed class ThemeService(IAppContext<App> appContext) : IThemeService
{
    public ElementTheme CurrentTheme { get; private set; } = ElementTheme.Default;

    public ElementTheme WindowTheme =>
        CurrentTheme == ElementTheme.Default
        && appContext.WindowManager.Shell?.GetWindow().Content is FrameworkElement root
            ? root.ActualTheme
            : CurrentTheme;

    public void SetTheme(ElementTheme? theme = null)
    {
        CurrentTheme = theme ?? ElementTheme.Default;
        if (appContext.WindowManager.Shell?.GetWindow().Content is FrameworkElement root)
            root.RequestedTheme = CurrentTheme;
    }
}
