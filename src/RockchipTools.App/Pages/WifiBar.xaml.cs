// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class WifiBar : UserControl
{
    private static readonly PageTexts s_texts = new(Texts.Of("Fixes"));

    // One for the life of the program: a fix goes on while the user looks at
    // another page.
    public static FixesViewModel Shared { get; } =
        new(App.Backend, s_texts, Texts.Language);

    public FixesViewModel ViewModel => Shared;

    // Also when nothing is wrong, for the page that always has the button.
    public bool SaysClosed { get; set; }

    public bool ShowClosed(bool closed, bool problem) => closed && (problem || SaysClosed);

    static WifiBar() => App.ControlChanged += () => Shared.ControlChanged();

    public WifiBar()
    {
        InitializeComponent();
        ProblemBar.Title = s_texts.Get("WifiTitle");
        FixButton.Content = s_texts.Get("FixWifi");
        FixingText.Text = s_texts.Get("Fixing");
        RestartButton.Content = s_texts.Get("Restart");
        // The look at Wi-Fi is a script that takes seconds. The page goes first.
        Loaded += async (_, _) =>
        {
            await Startup.Quiet;
            await Shared.LoadAsync();
        };
    }

    private async void OnFixClick(object sender, RoutedEventArgs e) => await Shared.FixWifiAsync();

    private void OnRestartClick(object sender, RoutedEventArgs e) => App.RestartWindows();
}
