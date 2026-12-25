using Amazon.S3;
using Haiyu.Publish.Services;
using Microsoft.Win32;
using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;

namespace Haiyu.Publish;

public partial class UploadWindow : Window
{
    private static readonly string Credentials = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Haiyu.Publish", "r2.bin");
    private string _path = "";
    private CancellationTokenSource? _operation;

    public UploadWindow(string folder, string version)
    {
        InitializeComponent();
        SelectPackage(Path.Combine(folder, $"Haiyu-{version}-win-x64.exe"));
        if (!File.Exists(Credentials)) return;
        try
        {
            var values = JsonSerializer.Deserialize<string[]>(ProtectedData.Unprotect(
                File.ReadAllBytes(Credentials), null, DataProtectionScope.CurrentUser))!;
            Account.Text = values[0];
            Access.Password = values[1];
            Secret.Password = values[2];
            Remember.IsChecked = true;
        }
        catch (Exception) { Status.Text = "无法读取本地凭据，请重新填写。"; }
    }

    private void SwitchChannel(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        bool github = GitHub.IsChecked == true;
        GithubFields.Visibility = github ? Visibility.Visible : Visibility.Collapsed;
        R2Fields.Visibility = Retention.Visibility = github ? Visibility.Collapsed : Visibility.Visible;
        Upload.Content = github ? "发布到 GitHub" : "上传并发布";
        SelectPackage(_path);
    }

    private void SelectPackage(string path)
    {
        _path = path;
        Meter.Value = 0;
        Copy.Content = "复制下载链接";
        Copy.IsEnabled = false;
        var version = R2PublishService.ParseFile(path);
        bool github = GitHub.IsChecked == true;
        Destination.Text = github ? $"GitHub   /   HaiyuGame/Haiyu   /   Release-{version}"
            : "Cloudflare R2   /   wuwa-resource   /   version/";
        Package.Text = Path.GetFileName(path);
        if (github && version != null)
        {
            var zip = GithubPublishService.ZipPath(path);
            Package.Text += File.Exists(zip) ? $"  +  {Path.GetFileName(zip)}" : "  ·  缺少同版本 ZIP";
            Destination.Text += $"   /   标题 {version}";
        }
        Package.ToolTip = path;
        Link.Text = version == null ? "" : github ? GithubPublishService.Url(version) : R2PublishService.Url(version);
        Upload.IsEnabled = version != null && File.Exists(path);
        Status.Text = version == null ? "请选择 Haiyu-1.2.3-win-x64.exe 或 Haiyu1.2.3.exe 格式的安装包。"
            : !Upload.IsEnabled ? "当前版本尚未构建，请浏览选择已生成的安装包。"
            : github ? "确认目标提交后，将创建标签、上传 EXE 和 ZIP 并公开 Release。"
            : "准备就绪。请使用该存储桶的 R2 对象读写凭据。";
    }

    private void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Haiyu 安装包|Haiyu*.exe" };
        if (Directory.Exists(Path.GetDirectoryName(_path))) dialog.InitialDirectory = Path.GetDirectoryName(_path);
        if (dialog.ShowDialog(this) == true) SelectPackage(dialog.FileName);
    }

    private void Forget(object sender, RoutedEventArgs e)
    {
        try { File.Delete(Credentials); }
        catch (Exception) { Remember.IsChecked = true; Status.Text = "未能移除已保存的凭据。"; }
    }

    private async void Publish(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Notes.Text))
        {
            Status.Text = "请填写本次更新日志。";
            Notes.Focus();
            return;
        }
        bool github = GitHub.IsChecked == true;
        var target = TargetRef.Text.Trim();
        var version = R2PublishService.ParseFile(_path);
        if (github && (target.Length == 0 || string.IsNullOrWhiteSpace(GithubToken.Password)))
        {
            Status.Text = "请填写 GitHub 目标分支或提交 SHA，以及个人访问令牌。";
            return;
        }
        if (github && MessageBox.Show(this,
            $"确认在 HaiyuGame/Haiyu 的 {target} 上创建 Release-{version} 并公开 Haiyu{version}.exe、Haiyu{version}.zip 和更新日志？",
            "确认公开发布", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        var id = Account.Text.Trim();
        var access = Access.Password.Trim();
        var secret = Secret.Password.Trim();
        bool invalidId = !Regex.IsMatch(id, "^[a-fA-F0-9]{32}$");
        if (!github && (invalidId || access.Length == 0 || secret.Length == 0))
        {
            Status.Text = invalidId
                ? "① 请从 R2 概述复制 32 位账户 ID，不要填写令牌值或完整网址。"
                : access.Length == 0 ? "② 请填写 S3 访问密钥 ID。" : "③ 请填写 S3 机密访问密钥。";
            if (invalidId) Account.Focus();
            else if (access.Length == 0) Access.Focus();
            else Secret.Focus();
            return;
        }

        using var operation = new CancellationTokenSource();
        _operation = operation;
        Fields.IsEnabled = Upload.IsEnabled = false;
        Copy.IsEnabled = false;
        Cancel.Content = "取消上传";
        Meter.Value = 0;
        var progress = new Progress<(int Percent, string Text)>(p =>
        {
            if (_operation != operation || operation.IsCancellationRequested) return;
            Meter.Value = p.Percent;
            Status.Text = p.Text;
        });
        try
        {
            if (github)
            {
                using var http = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false });
                await new GithubPublishService(http).PublishAsync(_path, target, Notes.Text.Trim(),
                    GithubToken.Password.Trim(), progress, operation.Token);
                Meter.Value = 100;
                Copy.IsEnabled = true;
                Status.Text = $"已公开发布 Release-{version}，可复制安装包链接。";
                return;
            }
            using var client = new AmazonS3Client(access, secret, new AmazonS3Config
            {
                ServiceURL = $"https://{id}.r2.cloudflarestorage.com",
                ForcePathStyle = true, AuthenticationRegion = "auto"
            });
            Status.Text = await new R2PublishService(client).PublishAsync(_path, progress, operation.Token, Notes.Text);
            Meter.Value = 100;
            Copy.IsEnabled = true;
            if (Remember.IsChecked == true)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Credentials)!);
                    File.WriteAllBytes(Credentials, ProtectedData.Protect(
                        JsonSerializer.SerializeToUtf8Bytes(new[] { id, access, secret }),
                        null, DataProtectionScope.CurrentUser));
                }
                catch (Exception) { Status.Text += " 本地凭据保存失败。"; }
            }
        }
        catch (OperationCanceledException) { Status.Text = "操作已取消。已提交的文件可能保留，可重试。"; }
        catch (AmazonS3Exception ex)
        {
            Status.Text = ex.StatusCode == System.Net.HttpStatusCode.PreconditionFailed
                ? "远端版本已变化，请核对后重试。"
                : $"R2 请求失败（{(int)ex.StatusCode} {ex.ErrorCode}），请检查账号、密钥和存储桶读写权限。";
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        { Status.Text = ex.Message; }
        catch (Exception ex) { Status.Text = $"发布失败（{ex.GetType().Name}），请检查文件和网络后重试。"; }
        finally
        {
            _operation = null;
            Fields.IsEnabled = Upload.IsEnabled = true;
            Cancel.Content = "关闭";
        }
    }

    private void CopyLink(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Link.Text); Copy.Content = "已复制"; }
        catch (System.Runtime.InteropServices.COMException) { Status.Text = "剪贴板暂时不可用。"; }
    }

    private void CancelOrClose(object sender, RoutedEventArgs e) => Close();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_operation == null) return;
        e.Cancel = true;
        Status.Text = "正在取消…";
        _operation.Cancel();
    }
}
