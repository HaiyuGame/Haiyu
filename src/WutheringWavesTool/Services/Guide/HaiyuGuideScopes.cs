using Haiyu.Pages;
using Haiyu.Pages.GamePages;

namespace Haiyu.Services.Guide;

/// <summary>
/// 各页面对应的操作指引作用域常量与页面类型映射辅助类。
/// </summary>
public static class HaiyuGuideScopes
{
    public const string GlobalShell = "global.shell";
    public const string Home = "page.home";
    public const string WavesV2 = "page.waves-v2";
    public const string PunishV2 = "page.punish-v2";
    public const string WavesCloud = "page.waves-cloud";
    public const string Toolkit = "page.toolkit";
    public const string Settings = "page.settings";

    public static string ResolveFromPageType(Type? pageType)
    {
        if (pageType == typeof(HomePage))
            return Home;
        if (pageType == typeof(WavesV2GamePage))
            return WavesV2;
        if (pageType == typeof(PunishV2GamePage))
            return PunishV2;
        if (pageType == typeof(WavesCloudGamePage))
            return WavesCloud;
        if (pageType == typeof(ToolkitPage))
            return Toolkit;
        if (pageType == typeof(SettingPage))
            return Settings;
        return GlobalShell;
    }
}
