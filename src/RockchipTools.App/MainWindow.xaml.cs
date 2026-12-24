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
        Title = Texts.Of("Shell").GetString("AppTitle");
        // --page Updates: start on that page.
        string? page = App.Option("--page");
        Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>()
            .FirstOrDefault(i => (string)i.Tag == page) ?? Nav.MenuItems[0];
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item) return;
        Type? page = (item.Tag as string) switch
        {
            "Overview" => typeof(OverviewPage),
            "Updates" => typeof(UpdatesPage),
            "Hardware" => typeof(HardwarePage),
            "Monitor" => typeof(MonitorPage),
            "Disks" => typeof(DisksPage),
            "Help" => typeof(HelpPage),
            _ => null,
        };
        if (page is not null && ContentFrame.CurrentSourcePageType != page)
            ContentFrame.Navigate(page);
    }
}
