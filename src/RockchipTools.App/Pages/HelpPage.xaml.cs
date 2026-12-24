// SPDX-License-Identifier: GPL-2.0-only
using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class HelpPage : Page
{
    private readonly ResourceLoader _strings = new ResourceLoader("Help");

    public HelpViewModel ViewModel { get; }

    public HelpPage()
    {
        ViewModel = new HelpViewModel(App.Backend);
        InitializeComponent();
        VersionText.Text = string.Format(_strings.GetString("VersionText"), AppVersion.Text);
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

    private async void OnCollectClick(object sender, RoutedEventArgs e)
    {
        CollectButton.IsEnabled = false;
        try
        {
            await ViewModel.CollectLogsAsync();
        }
        finally
        {
            CollectButton.IsEnabled = true;
        }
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
}
