// SPDX-License-Identifier: GPL-2.0-only
using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class HelpPage : Page
{
    private readonly ResourceLoader _strings = Texts.Of("Help");

    public HelpViewModel ViewModel { get; }

    public FixesViewModel Fixes => WifiBar.Shared;

    public HelpPage()
    {
        ViewModel = new HelpViewModel(App.Backend);
        InitializeComponent();
        WifiButton.Content = Texts.Of("Fixes").GetString("FixWifi");
        CollectingText.Text = _strings.GetString("Collecting");
        GuideLink.NavigateUri = new Uri("https://github.com/gahingwoo/rockchip-tools/blob/main/docs/use"
            + (Texts.IsChinese ? ".zh-CN.md" : ".md"));
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModel.ErrorCode)) ShowError();
        };
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // The page is kept; the choice is not.
        FullBox.IsChecked = false;
        await Fixes.LoadOfferAsync();
        Startup.PageReady("Help");
    }

    private async void OnCollectClick(object sender, RoutedEventArgs e)
    {
        CollectButton.IsEnabled = false;
        CollectingPanel.Visibility = Visibility.Visible;
        try
        {
            await ViewModel.CollectAsync(FullBox.IsChecked == true);
        }
        finally
        {
            CollectingPanel.Visibility = Visibility.Collapsed;
            CollectButton.IsEnabled = true;
        }
    }

    private void OnShowFileClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.DiagnosticsPath is not string path) return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            $"/select,\"{path}\"") { UseShellExecute = false });
    }

    private async void OnWifiClick(object sender, RoutedEventArgs e) => await Fixes.FixWifiAsync();

    [WinRT.DynamicWindowsRuntimeCast(typeof(Button))]
    private async void OnScriptClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) await Fixes.RunScriptAsync(id);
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
