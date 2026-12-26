using Haiyu.Models.Enums;

namespace Haiyu.Services.Contracts;

public interface IViewFactorys
{
    public IAppContext<App> AppContext { get; }
    public GetGeetWindow CreateGeetWindow(nint value,GeetType type);

    public void ShowSignWindow(GameRoilDataItem role);




    public void ShowAdminDevice();

    #region Tool

    public void ShowAutoKruoTokenWindow();

    public void ShowMoniterSettingWindow();
    public void ShowMonitorToolWindow(PostionType postion = PostionType.TopCenter);

    public void ShowWavesRecordManagerWindow(string? sessionId = null);
    #endregion


}
