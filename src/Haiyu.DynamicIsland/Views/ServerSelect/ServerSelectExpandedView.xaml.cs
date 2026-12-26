using CommunityToolkit.WinUI.Animations;
using Haiyu.DynamicIsland.Models;
using Haiyu.DynamicIsland.ViewModels;
using Microsoft.UI.Xaml.Media.Animation;

namespace Haiyu.DynamicIsland.Views.ServerSelect;

public sealed partial class ServerSelectExpandedView : UserControl
{
    public ServerSelectIslandItemViewModel? ViewModel
    {
        get => (ServerSelectIslandItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(
            nameof(ViewModel),
            typeof(ServerSelectIslandItemViewModel),
            typeof(ServerSelectExpandedView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public ServerSelectExpandedView()
    {
        InitializeComponent();
        DataContextChanged += (_, args) =>
        {
            if (args.NewValue is ServerSelectIslandItemViewModel vm && !ReferenceEquals(ViewModel, vm))
            {
                ViewModel = vm;
            }
        };
        Unloaded += (_, _) =>
        {
            Bindings.StopTracking();
            ViewModel = null;
        };
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ServerSelectExpandedView view)
        {
            view.Bindings.Update();
        }
    }

    private void OnServerCardClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ServerSelectOptionItem option)
        {
            ViewModel?.SelectServerCommand.Execute(option);
        }
    }

    private void OnCardPointerEntered(object sender, PointerRoutedEventArgs e) =>
        AnimateCardBackground(sender, 1.45);

    private void OnCardPointerExited(object sender, PointerRoutedEventArgs e) =>
        AnimateCardBackground(sender, 1.0);

    private static void AnimateCardBackground(object sender, double scale)
    {
        if (sender is not Grid card
            || card.Children.OfType<Image>().FirstOrDefault() is not Image image)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(image);
        visual.CenterPoint = new Vector3(
            (float)image.ActualWidth * 0.5f,
            (float)image.ActualHeight * 0.5f,
            0f
        );
        AnimationBuilder
            .Create()
            .Scale(
                to: scale,
                duration: TimeSpan.FromMilliseconds(280),
                easingType: EasingType.Cubic,
                easingMode: EasingMode.EaseOut
            )
            .Start(image);
    }
}
