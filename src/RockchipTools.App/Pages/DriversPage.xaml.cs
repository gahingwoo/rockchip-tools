// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class DriversPage : Page
{
    private readonly PageTexts _texts = new(Texts.Of("Drivers"));

    public DriversViewModel ViewModel => GraphicsBar.Shared;

    public DriversPage()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            await ViewModel.LoadAsync();
            Startup.PageValues("Drivers");
            Startup.PageReady("Drivers");
        };
    }

    [WinRT.DynamicWindowsRuntimeCast(typeof(Button))]
    private DeviceRow? RowOf(object sender) =>
        sender is Button { Tag: string id } ? ViewModel.Rows.FirstOrDefault(r => r.Id == id) : null;

    private async void OnReinstallClick(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is DeviceRow row && await AskAsync(row.Name, "AskReinstall", "Reinstall")) await DoAsync(() => ViewModel.ReinstallAsync([row.Id]));
    }

    private async void OnAllClick(object sender, RoutedEventArgs e)
    {
        if (await AskAsync(_texts.Get("AskAllTitle"), "AskReinstall", "Reinstall")) await DoAsync(() => ViewModel.ReinstallAsync(ViewModel.AllIds));
    }

    private async void OnSwitchClick(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not DeviceRow row) return;
        if (row.IsOff || await AskAsync(row.Name, row.Warn is null ? "AskOff" : "AskOff_" + row.Warn, "TurnOff"))
            await DoAsync(() => ViewModel.TurnAsync(row.Id, row.IsOff));
    }

    // Progress and result are at the top.
    private Task DoAsync(Func<Task> work)
    {
        Scroller.ChangeView(null, 0, null, true);
        return work();
    }

    private async Task<bool> AskAsync(string title, string text, string yes)
    {
        try
        {
            return await new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = title,
                Content = new TextBlock { Text = _texts.Get(text), TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = _texts.Get(yes),
                CloseButtonText = _texts.Get("Cancel"),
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
