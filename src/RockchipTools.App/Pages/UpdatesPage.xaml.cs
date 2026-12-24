// SPDX-License-Identifier: GPL-2.0-only
using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class UpdatesPage : Page
{
    private readonly ResourceLoader _strings = new ResourceLoader("Updates");

    public UpdatesViewModel ViewModel { get; }

    public UpdatesPage()
    {
        ViewModel = new UpdatesViewModel(App.Backend);
        InitializeComponent();
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModel.ErrorCode)) ShowError();
        };
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoadAsync();
    }

    private void ShowError()
    {
        string? code = ViewModel.ErrorCode;
        if (code is null)
        {
            ErrorBar.IsOpen = false;
            return;
        }
        ErrorBar.Title = _strings.GetString("ErrorTitle");
        ErrorBar.Message = string.Format(_strings.GetString("ErrorText"), code);
        ErrorBar.IsOpen = true;
    }

    private async void OnInstallAllClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.FirmwareAvailable)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = _strings.GetString("FirmwareDialogTitle"),
                Content = new TextBlock
                {
                    Text = _strings.GetString("FirmwareDialogText"),
                    TextWrapping = TextWrapping.Wrap,
                },
                PrimaryButtonText = _strings.GetString("FirmwareDialogYes"),
                CloseButtonText = _strings.GetString("FirmwareDialogNo"),
                DefaultButton = ContentDialogButton.Close,
            };
            ContentDialogResult result = await dialog.ShowAsync();
            if (result != ContentDialogResult.Primary) return;
        }
        await ViewModel.InstallAllAsync();
    }
}
