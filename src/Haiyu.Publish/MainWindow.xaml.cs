using FluentWPF.Controls;
using FluentWPF.Controls.SystemBackdrops;
using Haiyu.Publish.ViewModels;

namespace Haiyu.Publish;

public partial class MainWindow : FluentWindow
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainWindowViewModel();
        this.SystemBackdrop = new MicaBackdrop();
    }
    private void OpenUpload(object sender, System.Windows.RoutedEventArgs e)
    {
        var vm = (MainWindowViewModel)DataContext;
        new UploadWindow(vm.OutputPath.Trim(), vm.Version.Trim()) { Owner = this }.ShowDialog();
    }
}