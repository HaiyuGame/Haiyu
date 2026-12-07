namespace Haiyu.Controls;

partial class TitleBar
{
    private FrameworkElement? _themeRoot;

    public void UpDate()
    {
        if (this.Window == null)
            return;
        if (!this.IsExtendsContentIntoTitleBar)
        {
            this.Window.AppWindow.TitleBar.ExtendsContentIntoTitleBar = false;
            this.SizeChanged -= TitleBar_SizeChanged;
            return;
        }
        else
        {
            this.Window.AppWindow.TitleBar.PreferredHeightOption = this.TitleMode;
        }
        if (this.TitleMode == Microsoft.UI.Windowing.TitleBarHeightOption.Tall)
        {
            VisualStateManager.GoToState(this, "Tall", true);
        }
        else if (this.TitleMode == Microsoft.UI.Windowing.TitleBarHeightOption.Standard)
        {
            VisualStateManager.GoToState(this, "Standard", true);
        }
        if (Window.Content is FrameworkElement rootElement)
        {
            UpdateTitleBarCaption(rootElement);
            if (!ReferenceEquals(_themeRoot, rootElement))
            {
                DetachThemeRoot();
                _themeRoot = rootElement;
                _themeRoot.ActualThemeChanged += OnRootActualThemeChanged;
            }
        }
        MakeDragLength();
    }

    private void OnRootActualThemeChanged(FrameworkElement sender, object args)
    {
        if (Window is not null)
        {
            UpdateTitleBarCaption(sender);
        }
    }

    private void DetachThemeRoot()
    {
        if (_themeRoot is not null)
        {
            _themeRoot.ActualThemeChanged -= OnRootActualThemeChanged;
            _themeRoot = null;
        }
    }

    private void UpdateTitleBarCaption(FrameworkElement rootElement)
    {
        Window.AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        Window.AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        if (rootElement.ActualTheme == ElementTheme.Dark)
        {
            Window.AppWindow.TitleBar.ButtonForegroundColor = Colors.White;
            Window.AppWindow.TitleBar.ButtonInactiveForegroundColor = Colors.DarkGray;
        }
        else
        {
            Window.AppWindow.TitleBar.ButtonForegroundColor = Colors.Black;
            Window.AppWindow.TitleBar.ButtonInactiveForegroundColor = Colors.DarkGray;
        }
    }

    private static void OnWindowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TitleBar title)
        {
            if (e.NewValue is null)
            {
                title.DetachThemeRoot();
            }
            title.SetTitleBar();
        }
    }

    private static void OnTitleBarModeChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is TitleBar title && title.Window != null)
            title.UpDate();
    }

    private static void OnMaxButtonVisibilityChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is TitleBar title && title.Window != null && e.NewValue is bool ismax)
        {
            if (title.Window.AppWindow.Presenter is OverlappedPresenter opr)
            {
                opr.IsMaximizable = ismax;
                title.UpDate();
            }
        }
    }

    private static void OnMinButtonVisibilityChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is TitleBar title && title.Window != null && e.NewValue is bool ismin)
        {
            if (title.Window.AppWindow.Presenter is OverlappedPresenter opr)
            {
                opr.IsMinimizable = ismin;
                title.UpDate();
            }
        }
    }

    private static void OnContentRectChange(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is TitleBar title && title.Window != null)
            title.UpDate();
    }
}
