namespace Haiyu.Services.Contracts;

public interface IThemeService
{
    public void SetTheme(ElementTheme? theme = null);

    public ElementTheme CurrentTheme { get; }

    // 独立窗口无法继承 Shell 的主题，使用主窗口实际显示的主题。
    ElementTheme WindowTheme { get; }
}
