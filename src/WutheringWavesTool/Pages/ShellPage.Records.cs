using Haiyu.Pages.WavesRecord;
using Microsoft.UI.Xaml.Input;

namespace Haiyu.Pages;

public sealed partial class ShellPage
{
    private IServiceScope? recordScope;

    internal void ShowRecords(CloudGameLoginSession? login = null)
    {
        if (_disposed) return;
        // Creating a new archive from inside the manager already refreshes its list.
        if (login == null && recordContent.Content is WavesRecordManagerPage) return;
        HideRecords(restoreBackdrop: false);
        try
        {
            Page page;
            if (login == null)
            {
                var manager = Instance.CreateScopedService<WavesRecordManagerPage>();
                recordScope = manager.Scope;
                page = manager.Service;
            }
            else
            {
                var analysis = Instance.CreateScopedService<WavesAnalysisRecordPage>();
                recordScope = analysis.Scope;
                analysis.Service.ViewModel.SetSessionAsync(login);
                page = analysis.Service;
            }
            // Keep the frame and its current page alive, including scroll and selection.
            frame.Visibility = Visibility.Collapsed;
            recordContent.Content = page;
            recordHost.Visibility = Visibility.Visible;
            ApplyPageBackdrop(page.GetType());
            recordBack.Focus(FocusState.Programmatic);
        }
        catch
        {
            HideRecords();
            throw;
        }
    }

    private void HideRecords(bool restoreBackdrop = true)
    {
        if (recordScope == null) return;
        var scope = recordScope;
        recordScope = null;
        recordHost.Visibility = Visibility.Collapsed;
        recordContent.Content = null;
        frame.Visibility = Visibility.Visible;
        scope.Dispose();
        if (restoreBackdrop && !_disposed) ApplyPageBackdrop(frame.Content?.GetType());
    }

    private void RecordNavigationInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args) =>
        HideRecords();

    private void RecordBack_Click(object sender, RoutedEventArgs e) => HideRecords();

    private void RecordHost_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || e.Key != Windows.System.VirtualKey.Escape ||
            VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Count != 0) return;
        e.Handled = true;
        HideRecords();
    }
}
