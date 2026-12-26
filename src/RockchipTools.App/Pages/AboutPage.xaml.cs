// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace RockchipTools.App.Pages;

public sealed partial class AboutPage : Page
{
    // Of the runtime, the Windows App SDK and the tools; in a build from the
    // source there is no such folder.
    private static readonly string Licenses = Path.Combine(AppContext.BaseDirectory, "licenses");

    public AboutPage()
    {
        InitializeComponent();
        VersionText.Text = string.Format(Texts.Of("About").GetString("VersionText"), AppVersion.Text);
        LicensesLink.Visibility = Directory.Exists(Licenses) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnLicensesClick(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            $"\"{Licenses}\"") { UseShellExecute = false });
}
