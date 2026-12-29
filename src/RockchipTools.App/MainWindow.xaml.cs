// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.App.Pages;
using RockchipTools.Core.Update;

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
        WindowBounds.Set(AppWindow, WinRT.Interop.WindowNative.GetWindowHandle(this));
        // Dark with the rest of the window.
        AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode;
        ShowDriversItem();
        App.ControlChanged += ShowDriversItem;
    }

    // There only while the control file, or this computer, opens the page.
    private void ShowDriversItem()
    {
        var control = App.Backend.Control;
        var hidden = control.IsHidden(RemoteControl.DriverReinstall) && control.IsHidden(RemoteControl.DriverOff);
        DriversItem.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
        if (hidden && ReferenceEquals(Nav.SelectedItem, DriversItem)) Nav.SelectedItem = Nav.MenuItems[0];
    }

    // --page Updates: start on that page. loaded: the page is in the window.
    public void OpenFirstPage(Action loaded)
    {
        string? page = App.Option("--page");
        Nav.SelectedItem = Items().FirstOrDefault(i => (string)i.Tag == page) ?? Nav.MenuItems[0];
        if (ContentFrame.Content is FrameworkElement first) first.Loaded += Once;
        _ = Startup.TourAsync(Items().Select(i => (string)i.Tag).ToList(),
            tag => Nav.SelectedItem = Items().First(i => (string)i.Tag == tag), Close);

        void Once(object sender, RoutedEventArgs e)
        {
            ((FrameworkElement)sender).Loaded -= Once;
            loaded();
        }
    }

    [WinRT.DynamicWindowsRuntimeCast(typeof(NavigationViewItem))]
    private IEnumerable<NavigationViewItem> Items() =>
        Nav.MenuItems.Concat(Nav.FooterMenuItems).OfType<NavigationViewItem>().Where(i => i.Visibility == Visibility.Visible);

    [WinRT.DynamicWindowsRuntimeCast(typeof(NavigationViewItem))]
    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item) return;
        Type? page = (item.Tag as string) switch
        {
            "Overview" => typeof(OverviewPage),
            "Updates" => typeof(UpdatesPage),
            "Drivers" => typeof(DriversPage),
            "Monitor" => typeof(MonitorPage),
            "Ssh" => typeof(SshPage),
            "Help" => typeof(HelpPage),
            "About" => typeof(AboutPage),
            _ => null,
        };
        if (page is null || ContentFrame.CurrentSourcePageType == page) return;
        Startup.PageOpen((string)item.Tag);
        ContentFrame.Navigate(page);
        if (ContentFrame.Content is FrameworkElement made) Startup.PageMade(made);
    }
}
