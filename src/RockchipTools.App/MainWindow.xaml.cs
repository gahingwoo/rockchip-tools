// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.App.Pages;

namespace RockchipTools.App;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Else an English Windows takes the characters from several fonts, some
        // of them without a bold one.
        if (Texts.IsChinese) Nav.Language = "zh-Hans";
        Title = Texts.Of("Shell").GetString(App.IsDemo ? "DemoTitle" : "AppTitle");
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "rockchip-tools.ico"));
        SetSize();
        // Dark with the rest of the window.
        AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode;
        // --page Updates: start on that page.
        string? page = App.Option("--page");
        Nav.SelectedItem = Nav.MenuItems.Concat(Nav.FooterMenuItems).OfType<NavigationViewItem>()
            .FirstOrDefault(i => (string)i.Tag == page) ?? Nav.MenuItems[0];
    }

    // Room for every page, and never larger than the screen without the taskbar.
    private void SetSize()
    {
        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var area = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(
            AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest).WorkArea;
        int width = Math.Min((int)(1000 * scale), area.Width), height = Math.Min((int)(740 * scale), area.Height);
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            area.X + ((area.Width - width) / 2), area.Y + ((area.Height - height) / 2), width, height));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item) return;
        Type? page = (item.Tag as string) switch
        {
            "Overview" => typeof(OverviewPage),
            "Updates" => typeof(UpdatesPage),
            "Monitor" => typeof(MonitorPage),
            "Ssh" => typeof(SshPage),
            "Help" => typeof(HelpPage),
            "About" => typeof(AboutPage),
            _ => null,
        };
        if (page is not null && ContentFrame.CurrentSourcePageType != page)
            ContentFrame.Navigate(page);
    }
}
