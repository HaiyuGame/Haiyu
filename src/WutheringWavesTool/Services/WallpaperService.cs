using Haiyu.Controls.Models;
using System.Security.Cryptography;

namespace Haiyu.Services;


public class WallpaperService : IWallpaperService
{
    private string? mediaCacheUrl;
    private WallpaperShowType? mediaCacheType;
    private string? mediaFallbackUrl;

    public WallpaperService(IWindowManager windowManager)
    {
        WindowManager = windowManager;
    }


    public string BaseFolder { get; private set; }
    public Controls.ImageEx ImageHost { get; private set; }
    public string NowHexValue { get; private set; }

    public void RegisterHostPath(string folder)
    {
        this.BaseFolder = folder;
    }

    public void RegisterImageHost(Controls.ImageEx image)
    {
        this.ImageHost = image;
    }

    public async Task<bool> SetWallpaperAsync(string path)
    {
        try
        {

            this.ImageHost.Source = new BitmapImage(new Uri(path));
            return await Task.FromResult(true);
        }
        catch (Exception ex)
        {
            WindowManager.Shell.TipShow.ShowMessage(LanguageService.FormatByText(LanguageService.GetStringByText("图片路径或格式不合法,{0}"), ex.Message), Symbol.Pictures);
            return await Task.FromResult(true);
        }
    }

    public bool SetWallpaperForUrl(string uri)
    {
        try
        {
            this.ImageHost.Source = new BitmapImage(new(uri));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
    public ApplicationBackgroundControl Media { get; private set; }
    public IWindowManager WindowManager { get; }

    public async IAsyncEnumerable<WallpaperModel> GetFilesAsync(
        [EnumeratorCancellation] CancellationToken token = default
    )
    {
        List<WallpaperModel> models = new();
        var folder = new DirectoryInfo(this.BaseFolder);
        using (MD5 md5 = MD5.Create())
        {
            var files = Directory
                .GetFiles(this.BaseFolder, "*.*", SearchOption.TopDirectoryOnly)
                .Where(s =>
                    s.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                    || s.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                );
            foreach (var item in files)
            {
                if (token.IsCancellationRequested)
                    token.ThrowIfCancellationRequested();
                using (
                    var stream = new FileStream(
                        item,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read,
                        bufferSize: 4096,
                        useAsync: true
                    )
                )
                {
                    byte[] hashBytes = await md5.ComputeHashAsync(stream);
                    var md5Value = BitConverter
                        .ToString(hashBytes)
                        .Replace("-", "")
                        .ToLowerInvariant();
                    using var randomStream = await stream.ConvertStreamToRandomAccessStream();
                    var softImage = await ImageIOHelper.ConvertBitmapImageAsync(
                        randomStream,
                        400
                    );
                    if (softImage == null)
                        continue;
                    yield return new()
                    {
                        FilePath = item,
                        Image = softImage,
                        Md5String = md5Value,
                    };
                }
            }
        }
    }

    public void RegisterMediaHost(ApplicationBackgroundControl media)
    {
        this.Media = media;
    }

    public void UnregisterMediaHost(ApplicationBackgroundControl media)
    {
        if (ReferenceEquals(Media, media))
        {
            media.SuspendForBackground(true);
            Media = null;
            this.mediaCacheUrl = null;
            this.mediaFallbackUrl = null;
            
        }
    }

    public void SetMediaForUrl(
        WallpaperShowType type,
        string backgroundFile,
        string? fallbackImage = null
    )
    {
        if (
            Media == null
            || (
                mediaCacheType == type
                && mediaCacheUrl == backgroundFile
                && mediaFallbackUrl == fallbackImage
            )
        )
            return;
        Media.ShowType = type;
        
        if (type == WallpaperShowType.Video)
        {
            Media.SetVideoSource(backgroundFile, fallbackImage);
        }
        else if (type == WallpaperShowType.Image)
        {
            Media.SetImageSource(backgroundFile);
        }
        this.mediaCacheUrl = backgroundFile;
        this.mediaCacheType = type;
        this.mediaFallbackUrl = fallbackImage;
    }

    public void PauseVideo()
    {
        this.Media?.Pause();
    }

    public void RestartVideo()
    {
        this.Media?.Play();
    }

    public void SuspendForBackground(bool releaseStaticSurface)
    {
        this.Media?.SuspendForBackground(releaseStaticSurface);
    }

    public void ResumeFromBackground()
    {
        this.Media?.ResumeFromBackground();
    }
}
