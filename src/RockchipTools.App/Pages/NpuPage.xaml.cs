// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class NpuPage : Page
{
    private static readonly PageTexts s_texts = new(Texts.Of("Npu"));

    // One for the life of the program: a test goes on while another page is open.
    private static NpuViewModel? s_viewModel;

    public NpuViewModel ViewModel { get; }

    public NpuPage()
    {
        ViewModel = s_viewModel ??= new NpuViewModel(App.Backend, s_texts, new PageTexts(Texts.Of("Drivers")), new PageTexts(Texts.Of("Updates")));
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            await ViewModel.LoadAsync();
            Startup.PageValues("Npu");
            Startup.PageReady("Npu");
        };
    }

    public static InfoBarSeverity Of(bool slow) => slow ? InfoBarSeverity.Warning : InfoBarSeverity.Success;

    [WinRT.DynamicWindowsRuntimeCast(typeof(Button))]
    private static string? PathOf(object sender) => sender is Button { Tag: string path } ? path : null;

    private async void OnTestClick(object sender, RoutedEventArgs e)
    {
        if (PathOf(sender) is not string path) return;
        // The progress and the result are at the top.
        Scroller.ChangeView(null, 0, null, true);
        await ViewModel.TestAsync(path);
    }

    private void OnStopClick(object sender, RoutedEventArgs e) => ViewModel.StopTest();

    public static string SwitchText(bool on) => s_texts.Get(on ? "ServerStop" : "ServerStart");

    private async void OnServeClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.IsServing) Scroller.ChangeView(null, 0, null, true);
        await ViewModel.ServeAsync(!ViewModel.IsServing);
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
        data.SetText(ViewModel.ServerAddress);
        try { Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data); }
        // Another program has the clipboard.
        catch (System.Runtime.InteropServices.COMException x) { ErrorLog.Write(x); }
    }

    private async void OnDesktopClick(object sender, RoutedEventArgs e) => await ViewModel.DesktopAsync();

    private async void OnConsoleClick(object sender, RoutedEventArgs e) => await ViewModel.ConsoleAsync();

    private async void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (PathOf(sender) is not string path || ViewModel.Models.FirstOrDefault(m => m.Path == path) is not { } model) return;
        try
        {
            if (await new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = model.Name,
                Content = new TextBlock { Text = s_texts.Get("AskRemove"), TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = s_texts.Get("Remove"),
                CloseButtonText = s_texts.Get("Cancel"),
                DefaultButton = ContentDialogButton.Close,
            }.ShowAsync() != ContentDialogResult.Primary) return;
        }
        // A second dialog, or the page is gone.
        catch (System.Runtime.InteropServices.COMException x)
        {
            ErrorLog.Write(x);
            return;
        }
        await ViewModel.RemoveAsync(path);
    }
}
