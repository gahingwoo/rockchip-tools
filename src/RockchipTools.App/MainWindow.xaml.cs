// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.App.Pages;
using RockchipTools.Core;
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;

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
        HardwareItem.Visibility = HardwareViewModel.MayShow(App.Backend.Control) ? Visibility.Visible : Visibility.Collapsed;
        App.ControlChanged += ShowHardwareItem;
        ShowNpuItem();
        App.ControlChanged += ShowNpuItem;
    }

    // There on a board with an NPU, while the control file opens it.
    private void ShowNpuItem()
    {
        var there = NpuViewModel.MayShow(App.Backend);
        NpuItem.Visibility = there ? Visibility.Visible : Visibility.Collapsed;
        if (!there && ReferenceEquals(Nav.SelectedItem, NpuItem)) Nav.SelectedItem = Nav.MenuItems[0];
    }

    // There only while the control file, or this computer, opens the page.
    private void ShowDriversItem()
    {
        var control = App.Backend.Control;
        var hidden = control.IsHidden(RemoteControl.DriverReinstall) && control.IsHidden(RemoteControl.DriverOff);
        DriversItem.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
        if (hidden && ReferenceEquals(Nav.SelectedItem, DriversItem)) Nav.SelectedItem = Nav.MenuItems[0];
    }

    // There only while a setting is open that fits this computer.
    private async void ShowHardwareItem()
    {
        try
        {
            var control = App.Backend.Control;
            var there = HardwareViewModel.MayShow(control) && await App.Backend.GetHardwareAsync() is var h &&
                (h.Npu is not null || h.Settings.Any(s => control.IsOpen(s.Id)));
            HardwareItem.Visibility = there ? Visibility.Visible : Visibility.Collapsed;
            if (!there && ReferenceEquals(Nav.SelectedItem, HardwareItem)) Nav.SelectedItem = Nav.MenuItems[0];
        }
        catch (Exception e) { ErrorLog.Write(e); }
    }

    // After a restart with changed display settings: are they to stay? Without an
    // answer the helper's task takes them back and restarts Windows.
    private async Task AskTrialAsync()
    {
        if (await App.Backend.GetDisplayTrialAsync() is not uint trial) return;
        await App.Backend.AnswerDisplayTrialAsync(trial, TrialAnswer.Asked);
        var texts = new PageTexts(Texts.Of("Hardware"));
        var left = (int)DisplayTrialWatch.AnswerIn.TotalSeconds;
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        void Say() => text.Text = string.Format(texts.Get("TrialText"), left);
        Say();
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot, Title = texts.Get("TrialTitle"), Content = text,
            PrimaryButtonText = texts.Get("TrialKeep"), CloseButtonText = texts.Get("TrialBack"), DefaultButton = ContentDialogButton.Primary,
        };
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += (_, _) => { if (--left <= 0) dialog.Hide(); else Say(); };
        timer.Start();
        var keep = await dialog.ShowAsync() == ContentDialogResult.Primary;
        timer.Stop();
        await App.Backend.AnswerDisplayTrialAsync(trial, keep ? TrialAnswer.Keep : TrialAnswer.GoBack);
    }

    // --page Updates: start on that page. loaded: the page is in the window.
    public void OpenFirstPage(Action loaded)
    {
        string? page = App.Option("--page");
        Nav.SelectedItem = Items().FirstOrDefault(i => (string)i.Tag == page) ?? Nav.MenuItems[0];
        if (ContentFrame.Content is FrameworkElement first) first.Loaded += Once;
        _ = Startup.TourAsync(Items().Select(i => (string)i.Tag).ToList(),
            tag =>
            {
                if (Items().FirstOrDefault(i => (string)i.Tag == tag) is not { } item) return false;
                Nav.SelectedItem = item;
                return true;
            }, Close);

        void Once(object sender, RoutedEventArgs e)
        {
            ((FrameworkElement)sender).Loaded -= Once;
            loaded();
            ShowHardwareItem();
            Ask();
        }

        async void Ask()
        {
            try { await AskTrialAsync(); }
            catch (Exception x) { ErrorLog.Write(x); }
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
            "Hardware" => typeof(HardwarePage),
            "Npu" => typeof(NpuPage),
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
