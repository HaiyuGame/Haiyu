using Haiyu.Common;
using Haiyu.Plugin.Contracts;
using Haiyu.Plugin.Services;

namespace Haiyu.ViewModel;

partial class SettingViewModel
{
    [ObservableProperty]
    public partial List<string> UpdateAppType { get; set; } = ["Github", "Mirror", "Cloudflare"];

    [ObservableProperty]
    public partial string SelectUpdateAppType { get; set; }

    async partial void OnSelectUpdateAppTypeChanged(string value)
    {
        if (await AppSettings.GetUpdateTypeAsync() != value)
        {
            await AppSettings.SetUpdateTypeAsync(value);
        }
    }

    [ObservableProperty]
    public partial string? MirrorKey { get; set; }

    public async Task LoadUpdateAppType()
    {
        if (DesktopBridge.IsRunningAsMsix())
        {
            CheckUpdateVisibility = false;
            return;
        }

        CheckUpdateVisibility = true;
        var updateType = await AppSettings.GetUpdateTypeAsync();
        foreach (var item in UpdateAppType.Index())
        {
            if (updateType == item.Item)
            {
                SelectUpdateAppType = item.Item;
            }
        }

        if (SelectUpdateAppType == null)
        {
            SelectUpdateAppType = UpdateAppType[0];
        }

        MirrorKey = await AppSettings.GetMirrorKeyAsync();
    }

    [RelayCommand]
    async Task UpdateVersion()
    {
        await AppContext.UpdateAppAsync(true);
    }

    [RelayCommand]
    async Task SetMirrorKey()
    {
        await AppSettings.SetMirrorKeyAsync(MirrorKey);
        if (
            Instance.Host.Services.GetRequiredKeyedService<IUpdateService>("Mirror")
            is IMirrorUpdateService mirror
        )
        {
            mirror.SetMirrorKey(MirrorKey);
        }

        WindowManager.Shell.TipShow.ShowMessage(LanguageService.GetStringByText("设置成功！"), Symbol.Accept);
    }
}
