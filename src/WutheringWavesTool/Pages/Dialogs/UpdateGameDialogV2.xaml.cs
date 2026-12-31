using Haiyu.Common.Contracts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Waves.Core.Models.Enums;
using Windows.Foundation;
using Windows.Foundation.Collections;

namespace Haiyu.Pages.Dialogs;


public sealed partial class UpdateGameDialogV2 : ContentDialog,
     IDialog
{
    public UpdateGameDialogV2(UpdateGameViewModelV2 viewModel)
    {
        InitializeComponent();
        this.ViewModel = viewModel;
        this.RequestedTheme = Instance.Host.Services.GetRequiredService<IThemeService>().CurrentTheme;
    }

    public UpdateGameViewModelV2 ViewModel { get; }
}
