using Haiyu.Common.Contracts;
using Haiyu.Plugin.Services;

namespace Haiyu.Pages.Settings;

public sealed partial class GeneralSettingPage : Page, IPage
{
    public GeneralSettingPage() => InitializeComponent();
    public Type PageType => typeof(GeneralSettingPage);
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

    private async void Button_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
            return;
        await ViewModel.WindowManager.Shell.DialogManager.ShowMessageDialog(new ShowDialogOption()
        {
            Context = LanguageService.GetString("Settings_ExplainMirror"),
            CloseText  = LanguageService.GetStringByText("确定"),
             ShowPrimaryButton = false,
        });
    }
}
