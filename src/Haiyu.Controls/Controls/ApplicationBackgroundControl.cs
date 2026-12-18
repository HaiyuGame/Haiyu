using System.Diagnostics;
using System.Numerics;
using System.Threading.Tasks;
using Haiyu.Controls.Models;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Haiyu.Controls;

[TemplateVisualState(GroupName = "CommonStates", Name = "ShowMedia")]
[TemplateVisualState(GroupName = "CommonStates", Name = "ShowImage")]
[TemplateVisualState(GroupName = "CommonStates", Name = "MediaLoading")]
[TemplateVisualState(GroupName = "CommonStates", Name = "ImageLoading")]
[TemplatePart(Name = "RootGrid", Type = typeof(Grid))]
[TemplatePart(Name = "ParallaxStage", Type = typeof(Grid))]
[TemplatePart(Name = "ParticleOverlay", Type = typeof(AmbientParticleOverlay))]
[TemplatePart(Name = "MediaControl", Type = typeof(MediaPlayerPresenter))]
[TemplatePart(Name = "ImageControl", Type = typeof(ImageEx))]
public partial class ApplicationBackgroundControl : Control, IPointerTrackingListener
{
    private MediaPlayer? mediaPlayer;
    private MediaSource? activeMediaSource;
    private bool isLoaded;
    private bool isPaused;
    private bool isNavigationPaused;
    private bool IsPlaybackPaused => isPaused || isNavigationPaused || isSuspendedForBackground;
    private bool isSuspendedForBackground;
    private bool isStaticSurfaceReleased;
    private bool suppressSourceUpdate;
    private SystemBackdropImageRenderer? systemImage;
    private string? requestedSystemImageSource;
    private int systemImageVersion;

    private Grid? rootGrid;
    private Grid? parallaxStage;
    private AmbientParticleOverlay? particleOverlay;
    private Visual? parallaxVisual;
    private RectangleClip? rootClip;
    private SpringVector3NaturalMotionAnimation? scaleSpring;
    private PointerTrackingHub? pointerHub;
    private float targetTx;
    private float targetTy;
    private float curTx;
    private float curTy;
    private bool parallaxRendering;

    public ApplicationBackgroundControl()
    {
        DefaultStyleKey = typeof(ApplicationBackgroundControl);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    protected override void OnApplyTemplate()
    {
        DetachParallax();
        ReleaseSystemImage();
        if (ImageControl is not null)
        {
            ImageControl.ImageExFailed -= ImageControl_ImageExFailed;
        }

        if (MediaControl is not null)
        {
            MediaControl.MediaPlayer = null;
        }

        base.OnApplyTemplate();
        rootGrid = GetTemplateChild("RootGrid") as Grid;
        parallaxStage = GetTemplateChild("ParallaxStage") as Grid;
        particleOverlay = GetTemplateChild("ParticleOverlay") as AmbientParticleOverlay;
        SyncParticlePause();
        if (isSuspendedForBackground && isStaticSurfaceReleased)
        {
            particleOverlay?.SuspendResources();
        }
        ImageControl = GetTemplateChild("ImageControl") as ImageEx;
        MediaControl = GetTemplateChild("MediaControl") as MediaPlayerPresenter;

        if (ImageControl is not null)
        {
            ImageControl.ImageExFailed += ImageControl_ImageExFailed;
        }

        if (MediaControl is not null && mediaPlayer is not null)
        {
            MediaControl.MediaPlayer = mediaPlayer;
        }

        if (isLoaded)
        {
            AttachParallax();
            UpdateMedia();
        }
    }

    public string? MediaSource
    {
        get => (string?)GetValue(MediaSourceProperty);
        set => SetValue(MediaSourceProperty, value);
    }

    public static readonly DependencyProperty MediaSourceProperty = DependencyProperty.Register(
        nameof(MediaSource),
        typeof(string),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(null, OnSourceChanged)
    );

    public string? ImageSource
    {
        get => (string?)GetValue(ImageSourceProperty);
        set => SetValue(ImageSourceProperty, value);
    }

    public static readonly DependencyProperty ImageSourceProperty = DependencyProperty.Register(
        nameof(ImageSource),
        typeof(string),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(null, OnSourceChanged)
    );

    public string? DefaultImageSource
    {
        get => (string?)GetValue(DefaultImageSourceProperty);
        set => SetValue(DefaultImageSourceProperty, value);
    }

    public static readonly DependencyProperty DefaultImageSourceProperty = DependencyProperty.Register(
        nameof(DefaultImageSource),
        typeof(string),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(null)
    );

    public WallpaperShowType ShowType
    {
        get => (WallpaperShowType)GetValue(ShowTypeProperty);
        set => SetValue(ShowTypeProperty, value);
    }

    public static readonly DependencyProperty ShowTypeProperty = DependencyProperty.Register(
        nameof(ShowType),
        typeof(WallpaperShowType),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(WallpaperShowType.Image, OnSourceChanged)
    );

    public Stretch Stretch
    {
        get => (Stretch)GetValue(StretchProperty);
        set => SetValue(StretchProperty, value);
    }

    public static readonly DependencyProperty StretchProperty = DependencyProperty.Register(
        nameof(Stretch),
        typeof(Stretch),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(Stretch.Uniform, OnStretchChanged)
    );

    public bool IsParallaxEnabled
    {
        get => (bool)GetValue(IsParallaxEnabledProperty);
        set => SetValue(IsParallaxEnabledProperty, value);
    }

    public static readonly DependencyProperty IsParallaxEnabledProperty = DependencyProperty.Register(
        nameof(IsParallaxEnabled),
        typeof(bool),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(true, OnParallaxPropertyChanged)
    );

    public double ImageParallaxStrength
    {
        get => (double)GetValue(ImageParallaxStrengthProperty);
        set => SetValue(ImageParallaxStrengthProperty, value);
    }

    public static readonly DependencyProperty ImageParallaxStrengthProperty = DependencyProperty.Register(
        nameof(ImageParallaxStrength),
        typeof(double),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(9.0, OnParallaxPropertyChanged)
    );

    public double VideoParallaxStrength
    {
        get => (double)GetValue(VideoParallaxStrengthProperty);
        set => SetValue(VideoParallaxStrengthProperty, value);
    }

    public static readonly DependencyProperty VideoParallaxStrengthProperty = DependencyProperty.Register(
        nameof(VideoParallaxStrength),
        typeof(double),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(0.0, OnParallaxPropertyChanged)
    );

    public double ImageParallaxScale
    {
        get => (double)GetValue(ImageParallaxScaleProperty);
        set => SetValue(ImageParallaxScaleProperty, value);
    }

    public static readonly DependencyProperty ImageParallaxScaleProperty = DependencyProperty.Register(
        nameof(ImageParallaxScale),
        typeof(double),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(1.03, OnParallaxPropertyChanged)
    );

    public double VideoParallaxScale
    {
        get => (double)GetValue(VideoParallaxScaleProperty);
        set => SetValue(VideoParallaxScaleProperty, value);
    }

    public static readonly DependencyProperty VideoParallaxScaleProperty = DependencyProperty.Register(
        nameof(VideoParallaxScale),
        typeof(double),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(1.0, OnParallaxPropertyChanged)
    );

    public bool IsParticlesEnabled
    {
        get => (bool)GetValue(IsParticlesEnabledProperty);
        set => SetValue(IsParticlesEnabledProperty, value);
    }

    public static readonly DependencyProperty IsParticlesEnabledProperty = DependencyProperty.Register(
        nameof(IsParticlesEnabled),
        typeof(bool),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(true)
    );

    public int ParticleCount
    {
        get => (int)GetValue(ParticleCountProperty);
        set => SetValue(ParticleCountProperty, value);
    }

    public static readonly DependencyProperty ParticleCountProperty = DependencyProperty.Register(
        nameof(ParticleCount),
        typeof(int),
        typeof(ApplicationBackgroundControl),
        new PropertyMetadata(64)
    );

    private static void OnParallaxPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ApplicationBackgroundControl control && control.isLoaded)
        {
            control.UpdateParallaxState(animate: true);
        }
    }

    public ImageEx? ImageControl { get; private set; }
    public MediaPlayerPresenter? MediaControl { get; private set; }
    public string? MediaBackground { get; private set; }
    public string? ImageBackground { get; private set; }

    private static void OnSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ApplicationBackgroundControl control
            && control.isLoaded
            && !control.suppressSourceUpdate)
        {
            control.UpdateMedia();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        isLoaded = true;
        AttachParallax();
        UpdateMedia();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        isLoaded = false;
        DetachParallax();
        ReleaseMediaPlayer();
        ReleaseSystemImage();
    }

    public void UpdateMedia()
    {
        if (!isLoaded || MediaControl is null || ImageControl is null)
        {
            return;
        }

        try
        {
            UpdateParallaxState(animate: true);
            if (ShowType == WallpaperShowType.Image)
            {
                ReleaseMediaPlayer();
                if (!string.IsNullOrWhiteSpace(ImageSource))
                {
                    SetBackgroundImage(ImageSource);
                }

                VisualStateManager.GoToState(this, "ShowImage", false);
                return;
            }

            if (string.IsNullOrWhiteSpace(MediaSource))
            {
                ReleaseMediaPlayer();
                return;
            }

            if (IsPlaybackPaused)
            {
                ReleaseMediaPlayer();
                if (!isStaticSurfaceReleased && !string.IsNullOrWhiteSpace(ImageSource))
                {
                    SetBackgroundImage(ImageSource);
                }
                if (!isStaticSurfaceReleased)
                {
                    VisualStateManager.GoToState(this, "ShowImage", false);
                }
                return;
            }

            if (!string.IsNullOrWhiteSpace(ImageSource))
            {
                SetBackgroundImage(ImageSource);
            }

            EnsureMediaPlayer();
            ReplaceMediaSource(MediaSource);
            VisualStateManager.GoToState(this, "MediaLoading", false);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Unable to update application background: {ex}");
            ReleaseMediaPlayer();
        }
    }

    private void EnsureMediaPlayer()
    {
        if (mediaPlayer is not null)
        {
            return;
        }

        mediaPlayer = new MediaPlayer
        {
            IsLoopingEnabled = true,
            AutoPlay = true,
        };
        mediaPlayer.CommandManager.IsEnabled = false;
        mediaPlayer.MediaOpened += Player_MediaOpened;
        mediaPlayer.MediaFailed += Player_MediaFailed;
        MediaControl!.MediaPlayer = mediaPlayer;
    }

    private void ReplaceMediaSource(string sourcePath)
    {
        if (activeMediaSource is not null && MediaBackground == sourcePath)
        {
            if (!IsPlaybackPaused && mediaPlayer!.PlaybackSession.PlaybackState != MediaPlaybackState.Playing)
            {
                mediaPlayer.Play();
            }
            return;
        }

        var newSource = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(sourcePath));
        var previousSource = activeMediaSource;
        activeMediaSource = newSource;
        MediaBackground = sourcePath;
        mediaPlayer!.Source = newSource;
        previousSource?.Dispose();

        if (IsPlaybackPaused)
        {
            mediaPlayer.Pause();
        }
    }

    private void Player_MediaOpened(MediaPlayer sender, object args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!isLoaded || sender != mediaPlayer)
            {
                return;
            }

            if (IsPlaybackPaused)
            {
                ReleaseMediaPlayer();
                if (!isStaticSurfaceReleased)
                {
                    VisualStateManager.GoToState(this, "ShowImage", false);
                }
                return;
            }

            VisualStateManager.GoToState(this, "ShowMedia", false);
        });
    }

    private void Player_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
    {
        Debug.WriteLine($"Application background playback failed: {args.Error} - {args.ErrorMessage}");
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!isLoaded || sender != mediaPlayer)
            {
                return;
            }

            ReleaseMediaPlayer();
            VisualStateManager.GoToState(this, "ShowImage", false);
        });
    }

    private void ImageControl_ImageExFailed(object sender, ImageExFailedEventArgs e)
    {
        Debug.WriteLine($"Application background image failed: {e.ErrorMessage}");
        if (ImageControl is null || string.IsNullOrWhiteSpace(DefaultImageSource))
        {
            return;
        }

        try
        {
            SetBackgroundImage(DefaultImageSource);
            VisualStateManager.GoToState(this, "ShowImage", false);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Default application background failed: {ex}");
        }
    }

    private static void OnStretchChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var control = (ApplicationBackgroundControl)sender;
        control.systemImage?.SetStretch(control.Stretch);
    }

    private void SetBackgroundImage(string path)
    {
        if (ImageControl is null) return;
        if (requestedSystemImageSource == path) return;
        ImageControl.Source = new BitmapImage
        {
            DecodePixelWidth = 1280,
            DecodePixelType = DecodePixelType.Physical,
            UriSource = new Uri(path),
        };
        requestedSystemImageSource = path;
        var version = ++systemImageVersion;
        _ = UpdateSystemImageAsync(ImageControl, path, version);
    }

    private async Task UpdateSystemImageAsync(ImageEx host, string path, int version)
    {
        SystemBackdropImageRenderer? next = null;
        try
        {
            next = await SystemBackdropImageRenderer.CreateAsync(host, path);
            // A load may finish after a new source, template, or unload. Never
            // attach that stale image or let it clear a newer placement visual.
            if (!isLoaded || version != systemImageVersion || host != ImageControl) return;
            systemImage?.Dispose();
            systemImage = null;
            next.Attach(Stretch);
            systemImage = next;
            next = null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"System composition background image failed: {ex}");
            if (version == systemImageVersion)
            {
                requestedSystemImageSource = null;
                systemImage?.Dispose();
                systemImage = null;
            }
        }
        finally
        {
            next?.Dispose();
        }
    }

    private void ReleaseSystemImage()
    {
        ++systemImageVersion;
        requestedSystemImageSource = null;
        systemImage?.Dispose();
        systemImage = null;
    }

    private void ReleaseMediaPlayer()
    {
        var player = mediaPlayer;
        mediaPlayer = null;

        if (MediaControl is not null)
        {
            MediaControl.MediaPlayer = null;
        }

        if (player is not null)
        {
            player.MediaOpened -= Player_MediaOpened;
            player.MediaFailed -= Player_MediaFailed;
            player.Pause();
            player.Source = null;
            player.Dispose();
        }

        activeMediaSource?.Dispose();
        activeMediaSource = null;
        MediaBackground = null;
    }

    public void Pause()
    {
        isPaused = true;
        // A paused MediaPlayer keeps its decoder and frame surfaces alive. Background
        // playback can remain paused for the entire lifetime of a game, so release it.
        ReleaseMediaPlayer();
        SyncParticlePause();
    }

    public void Play()
    {
        isPaused = false;
        ResumePlaybackIfAllowed();
    }

    public void SetNavigationPaused(bool paused)
    {
        if (isNavigationPaused == paused)
        {
            return;
        }

        isNavigationPaused = paused;
        if (paused)
        {
            ReleaseMediaPlayer();
            SyncParticlePause();
        }
        else
        {
            ResumePlaybackIfAllowed();
        }
    }

    private void SyncParticlePause()
    {
        if (particleOverlay is not null)
        {
            particleOverlay.IsPaused = IsPlaybackPaused;
        }
    }

    private void ResumePlaybackIfAllowed()
    {
        SyncParticlePause();
        if (IsPlaybackPaused || !isLoaded || ShowType != WallpaperShowType.Video)
        {
            return;
        }

        if (mediaPlayer is null || activeMediaSource is null)
        {
            UpdateMedia();
        }
        else
        {
            mediaPlayer.Play();
        }
    }

    public void SuspendForBackground(bool releaseStaticSurface)
    {
        isSuspendedForBackground = true;
        ReleaseMediaPlayer();
        SyncParticlePause();
        if (releaseStaticSurface)
        {
            particleOverlay?.SuspendResources();
        }

        if (releaseStaticSurface)
        {
            isStaticSurfaceReleased = true;
            ReleaseSystemImage();
            if (ImageControl is not null)
            {
                ImageControl.Source = null;
            }
        }
        else if (isLoaded)
        {
            VisualStateManager.GoToState(this, "ShowImage", false);
        }
    }

    public void ResumeFromBackground()
    {
        if (!isSuspendedForBackground && !isStaticSurfaceReleased)
        {
            return;
        }

        isSuspendedForBackground = false;
        SyncParticlePause();
        particleOverlay?.ResumeResources();

        if (!isLoaded)
        {
            return;
        }

        if (isStaticSurfaceReleased)
        {
            isStaticSurfaceReleased = false;
            if (!string.IsNullOrWhiteSpace(ImageSource))
            {
                SetBackgroundImage(ImageSource);
            }
        }

        if (!IsPlaybackPaused)
        {
            UpdateMedia();
        }
        else
        {
            VisualStateManager.GoToState(this, "ShowImage", false);
        }
    }

    public void SetMediaSource(string backgroundFile)
    {
        if (MediaSource == backgroundFile)
        {
            UpdateMedia();
            return;
        }

        MediaBackground = null;
        MediaSource = backgroundFile;
    }

    public void SetVideoSource(string backgroundFile, string? fallbackImage)
    {
        suppressSourceUpdate = true;
        try
        {
            ImageBackground = fallbackImage;
            ImageSource = fallbackImage;
            if (MediaSource != backgroundFile)
            {
                MediaBackground = null;
                MediaSource = backgroundFile;
            }
        }
        finally
        {
            suppressSourceUpdate = false;
        }

        UpdateMedia();
    }

    public void SetImageSource(string backgroundFile)
    {
        if (ImageSource == backgroundFile)
        {
            UpdateMedia();
            return;
        }

        ImageBackground = backgroundFile;
        ImageSource = backgroundFile;
    }

    private void AttachParallax()
    {
        if (rootGrid is null || parallaxStage is null)
        {
            return;
        }

        if (parallaxVisual is null)
        {
            var rootVisual = ElementCompositionPreview.GetElementVisual(rootGrid);
            var compositor = rootVisual.Compositor;

            rootClip = compositor.CreateRectangleClip();
            using (var right = compositor.CreateExpressionAnimation("root.Size.X"))
            using (var bottom = compositor.CreateExpressionAnimation("root.Size.Y"))
            {
                right.SetReferenceParameter("root", rootVisual);
                bottom.SetReferenceParameter("root", rootVisual);
                rootClip.StartAnimation("Right", right);
                rootClip.StartAnimation("Bottom", bottom);
            }
            rootVisual.Clip = rootClip;

            // Use Translation (not Offset) so XAML layout passes never clobber parallax.
            ElementCompositionPreview.SetIsTranslationEnabled(parallaxStage, true);
            parallaxVisual = ElementCompositionPreview.GetElementVisual(parallaxStage);
            parallaxVisual.Properties.InsertVector3("Translation", Vector3.Zero);

            scaleSpring = compositor.CreateSpringVector3Animation();
            scaleSpring.DampingRatio = 0.9f;
            scaleSpring.Period = TimeSpan.FromMilliseconds(260);

            rootGrid.SizeChanged += OnParallaxSizeChanged;
            parallaxStage.SizeChanged += OnParallaxSizeChanged;
            UpdateParallaxGeometry();
        }

        UpdateParallaxState(animate: false);
    }

    private void DetachParallax()
    {
        StopParallaxLerp();

        if (pointerHub is not null)
        {
            pointerHub.Unsubscribe(this);
            pointerHub = null;
        }

        if (rootGrid is not null)
        {
            rootGrid.SizeChanged -= OnParallaxSizeChanged;
            var rootVisual = ElementCompositionPreview.GetElementVisual(rootGrid);
            if (rootVisual.Clip == rootClip)
            {
                rootVisual.Clip = null;
            }
        }

        if (parallaxStage is not null)
        {
            parallaxStage.SizeChanged -= OnParallaxSizeChanged;
        }

        if (parallaxVisual is not null)
        {
            parallaxVisual.StopAnimation("Translation");
            parallaxVisual.StopAnimation("Scale");
            parallaxVisual.Properties.InsertVector3("Translation", Vector3.Zero);
            parallaxVisual.Scale = Vector3.One;
            parallaxVisual = null;
        }

        targetTx = targetTy = curTx = curTy = 0f;
        rootClip?.StopAnimation("Right");
        rootClip?.StopAnimation("Bottom");
        rootClip?.Dispose();
        rootClip = null;
        scaleSpring?.Dispose();
        scaleSpring = null;
    }

    private void OnParallaxSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateParallaxGeometry();
    }

    private void UpdateParallaxGeometry()
    {
        if (parallaxStage is not null && parallaxVisual is not null)
        {
            parallaxVisual.CenterPoint = new Vector3(
                (float)parallaxStage.ActualWidth * 0.5f,
                (float)parallaxStage.ActualHeight * 0.5f,
                0f
            );
        }
    }

    private void UpdateParallaxState(bool animate)
    {
        if (parallaxVisual is null)
        {
            return;
        }

        // Parallax is active only for static image wallpapers; disabled for video wallpapers.
        bool enabled = IsParallaxEnabled
            && ShowType == WallpaperShowType.Image
            && ImageParallaxStrength > 0.01;

        if (enabled && pointerHub is null)
        {
            pointerHub = PointerTrackingHub.Subscribe(this, this);
        }
        else if (!enabled && pointerHub is not null)
        {
            pointerHub.Unsubscribe(this);
            pointerHub = null;
        }

        float targetScale = enabled ? (float)Math.Clamp(ImageParallaxScale, 1.0, 1.25) : 1f;
        var scaleVec = new Vector3(targetScale, targetScale, 1f);

        if (animate && scaleSpring is not null)
        {
            scaleSpring.FinalValue = scaleVec;
            parallaxVisual.StartAnimation("Scale", scaleSpring);
        }
        else
        {
            parallaxVisual.StopAnimation("Scale");
            parallaxVisual.Scale = scaleVec;
        }

        if (!enabled)
        {
            ResetParallaxOffset();
        }

        if (particleOverlay is not null)
        {
            particleOverlay.ParticleOpacity = ShowType == WallpaperShowType.Video ? 0.65 : 0.95;
        }
    }

    private void ResetParallaxOffset()
    {
        targetTx = 0f;
        targetTy = 0f;
        if (MathF.Abs(curTx) > 0.05f || MathF.Abs(curTy) > 0.05f)
        {
            StartParallaxLerp();
        }
        else if (parallaxVisual is not null)
        {
            curTx = curTy = 0f;
            parallaxVisual.Properties.InsertVector3("Translation", Vector3.Zero);
            StopParallaxLerp();
        }
    }

    private void StartParallaxLerp()
    {
        if (parallaxRendering) return;
        parallaxRendering = true;
        CompositionTarget.Rendering += OnParallaxRendering;
    }

    private void StopParallaxLerp()
    {
        if (!parallaxRendering) return;
        parallaxRendering = false;
        CompositionTarget.Rendering -= OnParallaxRendering;
    }

    private void OnParallaxRendering(object? sender, object e)
    {
        if (parallaxVisual is null)
        {
            StopParallaxLerp();
            return;
        }

        const float smoothing = 0.06f;
        curTx += (targetTx - curTx) * smoothing;
        curTy += (targetTy - curTy) * smoothing;

        if (MathF.Abs(targetTx - curTx) < 0.05f && MathF.Abs(targetTy - curTy) < 0.05f)
        {
            curTx = targetTx;
            curTy = targetTy;
            parallaxVisual.Properties.InsertVector3("Translation", new Vector3(curTx, curTy, 0f));
            StopParallaxLerp();
            return;
        }

        parallaxVisual.Properties.InsertVector3("Translation", new Vector3(curTx, curTy, 0f));
    }

    void IPointerTrackingListener.OnRootPointerMoved(UIElement root, Point position)
    {
        if (!isLoaded
            || !IsParallaxEnabled
            || ShowType != WallpaperShowType.Image
            || parallaxVisual is null)
        {
            return;
        }

        double width = root.ActualSize.X;
        double height = root.ActualSize.Y;
        if (width <= 1 || height <= 1)
        {
            return;
        }

        float strength = (float)Math.Max(0.0, ImageParallaxStrength);
        if (strength <= 0.01f)
        {
            return;
        }

        double nx = Math.Clamp(position.X / width - 0.5, -0.5, 0.5);
        double ny = Math.Clamp(position.Y / height - 0.5, -0.5, 0.5);

        targetTx = (float)(-nx * 2.0 * strength);
        targetTy = (float)(-ny * 2.0 * strength * 0.65);
        StartParallaxLerp();
    }

    void IPointerTrackingListener.OnRootPointerExited()
    {
        ResetParallaxOffset();
    }
}
