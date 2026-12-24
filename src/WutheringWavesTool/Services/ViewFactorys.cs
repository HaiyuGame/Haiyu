using Haiyu.Common.Contracts;
using Haiyu.Models.Enums;
using Haiyu.Models.Options;
using Haiyu.Pages.Communitys;
using Haiyu.Pages.Toolkits;
using Haiyu.Pages.WavesRecord;

namespace Haiyu.Services;

public class ViewFactorys : IViewFactorys
{
    private static readonly WindowsOption SignWindowOption = new()
    {
        Width = 400,
        Height = 400,
        MaxWidth = 400,
        MaxHeight = 400,
        IsResizable = false,
        IsMaximizable = false,
        CenterOnScreen = true,
        IsExtendWindowTitle = true,
    };

    private static readonly WindowsOption GeetWindowOption = new()
    {
        Width = 700,
        Height = 510,
        MaxWidth = 700,
        MaxHeight = 510,
        IsResizable = false,
        IsMaximizable = false,
        CenterOnScreen = true,
        IsExtendWindowTitle = true,
    };
    private static readonly WindowsOption MoniterSettingWindowOption = new()
    {
        Width = 900,
        Height = 500,
        MaxWidth = 900,
        MaxHeight = 500,
        IsResizable = false,
        IsMaximizable = false,
        CenterOnScreen = true,
        IsExtendWindowTitle = true,
    };
    private static readonly WindowsOption DeviceInfoWindowOption = new()
    {
        Width = 750,
        Height = 530,
        MaxWidth = 750,
        MaxHeight = 530,
        IsResizable = false,
        IsMaximizable = false,
        CenterOnScreen = true,
        IsExtendWindowTitle = true,
    };

    private static readonly WindowsOption WindowsOptionAutoToken = new()
    {
        Width = 900,
        Height = 650,
        MaxWidth = 900,
        MaxHeight = 650,
        IsResizable = false,
        IsMaximizable = false,
        CenterOnScreen = true,
        IsExtendWindowTitle = true,
    };
    public ViewFactorys(IAppContext<App> appContext)
    {
        AppContext = appContext;
    }

    public IAppContext<App> AppContext { get; }

    public GetGeetWindow CreateGeetWindow(nint value, GeetType type)
    {
        return new GetGeetWindow(value, type, GeetWindowOption);
    }

    public void ShowSignWindow(GameRoilDataItem role)
    {
        this.AppContext.WindowManager.CreateWindow<GamerSignPage>(
            new Models.Options.WindowManagerOption()
            {
                WindowConfig = SignWindowOption,
                Key = role.GetSignId,
                Parameter = role,
            }
        );
    }

    public void ShowAdminDevice()
    {
        this.AppContext.WindowManager.CreateWindowBase<DeviceInfoPage>(
            new Models.Options.WindowManagerOption()
            {
                WindowConfig = DeviceInfoWindowOption,
                Key = "KuroDevice",
                Parameter = null,
            },
            WindowNative.GetWindowHandle(AppContext.WindowManager.Shell.GetWindow())
        );
    }

    public void ShowAutoKruoTokenWindow()
    {
        this.AppContext.WindowManager.CreateWindow<AutoKuroTokenPage>(
            new Models.Options.WindowManagerOption()
            {
                WindowConfig = WindowsOptionAutoToken,
                Key = $"AutoKuroToken",
                Parameter = null,
            }
        );
    }

    public void ShowMoniterSettingWindow()
    {
        this.AppContext.WindowManager.CreateWindow<MonitorSettingPage>(
            new Models.Options.WindowManagerOption()
            {
                WindowConfig = MoniterSettingWindowOption,
                Key = $"MoniterSetting",
                Parameter = null,
            }
        );
    }

    public void ShowMonitorToolWindow(PostionType postion = PostionType.TopCenter)
    {
        AppContext.WindowManager.CreateTransparentWindow<MonitorToolPage>(
            new PostionTransparentWindowOption
            {
                Key = "MonitorTool",
                Parameter = null,
                Postion = postion,
                Width = 1200,
                Height = 50,
                LeftMargin = 50,
                TopMargin = 5,
                RightMargin = 50,
                BottomMargin = 10,
                IsTopMost = true,
                IsClickThrough = true,
            }
        );
    }

    public void ShowWavesRecordManagerWindow(string? sessionId = null)
    {
        var overlay = AppContext.WindowManager.Shell.OverlayLayer;
        if (overlay.IsShow()) return;
        var (scope, page) = Instance.CreateScopedService<WavesRecordManagerPage>();
        try
        {
            page.ViewModel.InitialSessionId = sessionId;
            if (overlay.TryShow(page, scope)) return;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
        scope.Dispose();
    }
}
