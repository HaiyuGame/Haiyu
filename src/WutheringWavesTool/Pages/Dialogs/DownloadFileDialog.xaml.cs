using Haiyu.Common.Contracts;
using Microsoft.UI.Xaml.Controls;

namespace Haiyu.Pages.Dialogs;

public sealed partial class DownloadFileDialog : UserControl
{
    public DownloadFileDialog(DownloadFileViewModel viewModel, WindowSession session, IThemeService theme)
    {
        ViewModel = viewModel;
        InitializeComponent();
        RequestedTheme = theme.WindowTheme;
        var window = session.Context.GetWindow();
        window.SetTitleBar(DragRegion);
        var titleBar = window.AppWindow.TitleBar;
        titleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        FileLabel.Loaded += (_, _) => UpdateCaptionColor();
        FileLabel.ActualThemeChanged += (_, _) => UpdateCaptionColor();

        void UpdateCaptionColor()
        {
            if (FileLabel.Foreground is Microsoft.UI.Xaml.Media.SolidColorBrush brush)
            {
                titleBar.ButtonForegroundColor = brush.Color;
                titleBar.ButtonInactiveForegroundColor = brush.Color;
            }
        }

        window.AppWindow.Closing += OnClosing;
        window.Closed += (_, _) =>
        {
            window.AppWindow.Closing -= OnClosing;
            if (ViewModel.LoadedCommand.IsRunning)
                ViewModel.LoadedCommand.Cancel();
        };

        Loaded += StartDownload;
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Escape)
                args.Handled = true;
        };

        void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
        {
            if (session.IsClosed)
                return;

            // 标题栏关闭和 Alt+F4 与取消按钮共用清理流程。
            args.Cancel = true;
            DispatcherQueue.TryEnqueue(() => ViewModel.LoadedCommand.Cancel());
        }
    }

    private void StartDownload(object sender, RoutedEventArgs args)
    {
        Loaded -= StartDownload;
        ViewModel.LoadedCommand.Execute(null);
    }

    public DownloadFileViewModel ViewModel { get; }
}
