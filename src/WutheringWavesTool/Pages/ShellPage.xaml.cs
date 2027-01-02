using System.Collections.Specialized;
using Haiyu.Common.WindowContext;
using Haiyu.Pages.GamePages;
using Haiyu.Services.Guide;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Hosting;
using Windows.System;
using Windows.UI.Core;

namespace Haiyu.Pages;

public sealed partial class ShellPage : Page, IDisposable
{
    private bool _disposed;
    private readonly IOverlayLayer overlay;
    private Control? previousFocus;

    public ShellPage(ShellViewModel viewModel)
    {
        this.InitializeComponent();
        this.ViewModel = viewModel;
        this.Loaded += ShellPage_Loaded;
        overlay = viewModel.WindowManager.Shell.OverlayLayer;
        overlay.OwnerControl = overlayHost;
        overlay.Changed += OverlayChanged;
        navigationView.ItemInvoked += OverlayNavigationInvoked;
        this.ViewModel.WindowManager.Shell.NavigationService.Navigated +=
            HomeNavigationService_Navigated;
        this.ViewModel.WindowManager.Shell.NavigationService.RegisterView(this.frame);
        this.ViewModel.WindowManager.Shell.NavigationViewService.Register(
            this.navigationView,
            this.ViewModel.WindowManager.Shell.NavigationService
        );
        this.ViewModel.WindowManager.Shell.TipShow.Owner = this.panel;
        if (this.ViewModel.WindowManager.Shell is ShellWindowContext shell)
        {
            shell.MainTitle = this.titlebar;
        }
        this.ViewModel.AppContext.WallpaperService.RegisterMediaHost(mediaControl);
        dynamicIsland.InteractiveWidthChanged += OnDynamicIslandInteractiveWidthChanged;
    }

    private void OnDynamicIslandInteractiveWidthChanged(double width)
    {
        titlebar.SetCenterExclusionWidth(width);
    }

    private void HomeNavigationService_Navigated(object sender, NavigationEventArgs e)
    {
        if (overlay.IsShow()) overlay.Back();
        else ApplyPageBackdrop(e.SourcePageType);
        ViewModel.SetSelectItem(e.SourcePageType);
        var scope = HaiyuGuideScopes.ResolveFromPageType(e.SourcePageType);
        ViewModel.Guide.SetCurrentScope(scope);
        ViewModel.DynamicIsland.SetCurrentScope(scope);
        this.ViewModel.WindowManager.Shell.NavigationService.ClearHistory();
        GC.Collect();
    }

    private void OverlayNavigationInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args) =>
        overlay.Back();

    private void OverlayChanged(object? sender, EventArgs e)
    {
        var visible = overlay.IsShow();
        if (visible && XamlRoot != null)
            previousFocus = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) as Control;
        frame.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        var activePageType = visible ? overlay.CurrentContent?.GetType() : frame.Content?.GetType();
        ApplyPageBackdrop(visible ? null : frame.Content?.GetType());
        var scope = HaiyuGuideScopes.ResolveFromPageType(activePageType);
        ViewModel.Guide.SetCurrentScope(scope);
        ViewModel.DynamicIsland.SetCurrentScope(scope);
        if (!visible)
        {
            if (previousFocus?.IsLoaded == true) previousFocus.Focus(FocusState.Programmatic);
            previousFocus = null;
        }
    }

    private void ApplyPageBackdrop(Type? pageType)
    {
        bool useWallpaper = pageType == typeof(PunishV2GamePage)
            || pageType == typeof(WavesV2GamePage)
            || pageType == typeof(WavesCloudGamePage);
        if (useWallpaper) To0.Start();
        else To8.Start();
        titlebar.UpDate();
        mediaControl.SetNavigationPaused(!useWallpaper);
    }

    public ShellViewModel ViewModel { get; }

    private void ShellPage_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        this.ViewModel.WindowManager.Shell.DialogManager.RegisterRoot(this.XamlRoot);
    }

    private void ComboBox_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        this.titlebar.UpDate();
    }

    private void notify_LeftDoubleClick(object sender, EventArgs args)
    {
        this.ViewModel.ShowWindowCommand.Execute(null);
    }


    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        navigationView.ItemInvoked -= OverlayNavigationInvoked;
        overlay.Changed -= OverlayChanged;
        overlay.OwnerControl = null;
        previousFocus = null;
        ViewModel.RuntimeStatus.Stop();
        Loaded -= ShellPage_Loaded;
        ViewModel.WindowManager.Shell.NavigationService.Navigated -=
            HomeNavigationService_Navigated;
        ViewModel.WindowManager.Shell.NavigationService.UnRegisterView();
        ViewModel.WindowManager.Shell.NavigationViewService.UnRegister();
        ViewModel.WindowManager.Shell.TipShow.Owner = null;
        ViewModel.WindowManager.Shell.DialogManager.UnRegisterRoot();
        ViewModel.AppContext.WallpaperService.UnregisterMediaHost(mediaControl);
        dynamicIsland.InteractiveWidthChanged -= OnDynamicIslandInteractiveWidthChanged;
        dynamicIsland.ItemsSource = null;
        dynamicIsland.SelectedItem = null;
        dynamicIsland.IdleDotCommand = null;
        ViewModel.DynamicIsland.Dispose();
        guideOverlay.StepsSource = null;
        guideOverlay.FlowTabsSource = null;
        guideOverlay.SelectedFlowTab = null;
        guideOverlay.SelectedStep = null;
        guideOverlay.NextStepCommand = null;
        guideOverlay.PreviousStepCommand = null;
        guideOverlay.JumpToStepCommand = null;
        guideOverlay.SwitchFlowCommand = null;
        guideOverlay.ToggleOverviewCommand = null;
        guideOverlay.DismissCommand = null;
        ViewModel.Guide.Dispose();
        titlebar.SetCenterExclusionWidth(0);
        ViewModel.CommandPalette.Close();
        Bindings.StopTracking();
    }

    private async void Page_PreviewKeyDown(
        object sender,
        Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e
    )
    {
        bool ctrlDown = InputKeyboardSource
            .GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(CoreVirtualKeyStates.Down);
        if (ctrlDown && e.Key == VirtualKey.K)
        {
            e.Handled = true;
            ViewModel.ToggleCommandPaletteCommand.Execute(null);
            return;
        }

        if (ViewModel.CommandPalette.IsOpen)
        {
            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                ViewModel.CommandPalette.Close();
                return;
            }
            if (e.Key is VirtualKey.F1 or VirtualKey.F12)
            {
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Windows.System.VirtualKey.F1)
        {
            e.Handled = true;
            ViewModel.Guide.ToggleCurrentScopeGuideCommand.Execute(null);
            return;
        }

        if (ViewModel.Guide.IsOpen)
        {
            switch (e.Key)
            {
                case Windows.System.VirtualKey.Escape:
                    e.Handled = true;
                    ViewModel.Guide.DismissCommand.Execute(null);
                    return;
                case Windows.System.VirtualKey.Right:
                case Windows.System.VirtualKey.Enter:
                    e.Handled = true;
                    ViewModel.Guide.NextStepCommand.Execute(null);
                    return;
                case Windows.System.VirtualKey.Left:
                    e.Handled = true;
                    ViewModel.Guide.PreviousStepCommand.Execute(null);
                    return;
            }
        }

        if (e.Key != Windows.System.VirtualKey.F12)
            return;

        e.Handled = true;
        await ViewModel.OpenDevShellDialogCommand.ExecuteAsync(e);
    }
}
