// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RockchipTools.Core;

namespace RockchipTools.App.Pages;

public sealed partial class AboutPage : Page
{
    // Of the runtime, the Windows App SDK and the tools; in a build from the
    // source there is no such folder.
    private static readonly string Licenses = Path.Combine(AppContext.BaseDirectory, "licenses");

    private readonly LanguageChoice _language = new(ErrorLog.Folder);
    private bool _showing;

    [WinRT.DynamicWindowsRuntimeCast(typeof(ComboBoxItem))]
    public AboutPage()
    {
        InitializeComponent();
        _showing = true;
        var chosen = _language.Read();
        LanguageBox.SelectedItem = LanguageBox.Items.Cast<ComboBoxItem>().First(i => (string?)i.Tag == chosen);
        _showing = false;
        VersionText.Text = string.Format(Texts.Of("About").GetString("VersionText"), AppVersion.Text);
        LicensesLink.Visibility = Directory.Exists(Licenses) ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => Startup.PageReady("About");
    }

    [WinRT.DynamicWindowsRuntimeCast(typeof(ComboBoxItem))]
    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_showing || LanguageBox.SelectedItem is not ComboBoxItem item) return;
        try { _language.Write((string?)item.Tag); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { ErrorLog.Write(x); return; }
        LanguageNote.IsOpen = true;
    }

    private void OnRestartClick(object sender, RoutedEventArgs e) => App.Restart();

    private void OnLicensesClick(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            $"\"{Licenses}\"") { UseShellExecute = false });
}
