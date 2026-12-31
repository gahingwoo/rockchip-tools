// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class OtherBoardCard : UserControl
{
    private const string Drivers = "https://github.com/gahingwoo/woa-rockchip/blob/main/tools/rk3576-drivers/";
    private const string Graphics = "https://github.com/gahingwoo/wddm-mali/blob/main/docs/";

    private static readonly PageTexts s_texts = new(Texts.Of("OtherBoard"));

    // One for the life of the program: a setup goes on while the user looks at another page.
    public static OtherBoardViewModel Shared { get; } =
        new(App.Backend, s_texts, new PageTexts(Texts.Of("Updates")), Texts.Language);

    public OtherBoardViewModel ViewModel => Shared;

    public OtherBoardCard()
    {
        InitializeComponent();
        RestartButton.Content = s_texts.Get("Restart");
        RemoveButton.Content = s_texts.Get("Remove");
        // A long link has to wrap in a narrow window.
        PageLink.Content = Wrapped("PageLink");
        PageLink.NavigateUri = new Uri(Drivers + (Texts.IsChinese ? "README.zh-CN.md#固件里没有-gpu" : "README.md#a-firmware-without-the-gpu"));
        FirmwareLink.Content = Wrapped("FirmwareLink");
        FirmwareLink.NavigateUri = new Uri("https://github.com/gahingwoo/edk2-rk3588/releases/latest");
        BackLink.Content = Wrapped("BackLink");
        BackLink.NavigateUri = new Uri(Graphics + (Texts.IsChinese ? "RK3588-OTHER-BOARDS.zh-CN.md" : "RK3588-OTHER-BOARDS.md#6-if-the-screen-stays-black"));
    }

    private static TextBlock Wrapped(string key) => new() { Text = s_texts.Get(key), TextWrapping = TextWrapping.Wrap };

    private async void OnSetUpClick(object sender, RoutedEventArgs e)
    {
        if (await AskAsync(Shared.NeedsTable ? "AskTableTitle" : "AskDriversTitle", Shared.SetUpQuestion, Shared.SetUpText)) await Shared.SetUpAsync();
    }

    // The text beside it says what it does.
    private async void OnPrepareClick(object sender, RoutedEventArgs e) => await Shared.PrepareAsync();

    private async void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (await AskAsync("AskRemoveTitle", s_texts.Get("AskRemove"), s_texts.Get("Remove"))) await Shared.RemoveAsync();
    }

    private void OnRestartClick(object sender, RoutedEventArgs e) => App.RestartWindows();

    private async Task<bool> AskAsync(string title, string text, string yes)
    {
        // One point a line.
        var points = new StackPanel { Spacing = 8 };
        foreach (var p in text.Split('\n')) points.Children.Add(new TextBlock { Text = p.Trim(), TextWrapping = TextWrapping.Wrap });
        try
        {
            return await new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = s_texts.Get(title),
                Content = new ScrollViewer { Content = points },
                PrimaryButtonText = yes,
                CloseButtonText = s_texts.Get("Cancel"),
                DefaultButton = ContentDialogButton.Close,
            }.ShowAsync() == ContentDialogResult.Primary;
        }
        // A second dialog, or the page is gone.
        catch (System.Runtime.InteropServices.COMException x)
        {
            ErrorLog.Write(x);
            return false;
        }
    }
}
