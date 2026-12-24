// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class UpdatesPage : Page
{
    private sealed class PageTexts(ResourceLoader loader) : IUpdateTexts
    {
        public string Get(string key)
        {
            try { return loader.GetString(key) ?? ""; }
            // A key that is not there.
            catch (Exception) { return ""; }
        }
    }

    // One for the life of the program: an update goes on while the user looks
    // at another page.
    private static UpdatesViewModel? s_viewModel;

    private readonly PageTexts _texts = new(Texts.Of("Updates"));
    private bool _showingOptions;

    public UpdatesViewModel ViewModel { get; }

    public UpdatesPage()
    {
        ViewModel = s_viewModel ??= new UpdatesViewModel(App.Backend, _texts);
        InitializeComponent();
        RestartWindowsBar.Message = _texts.Get("RestartWindowsText");
        RestartWindowsButton.Content = _texts.Get("RestartWindowsButton");
        RestartAppBar.Message = _texts.Get("RestartAppText");
        RestartAppButton.Content = _texts.Get("RestartAppButton");
        if (App.Option("--update-failed") is string failed)
        {
            RolledBackBar.Message = string.Format(_texts.Get("RolledBack"), failed);
            RolledBackBar.IsOpen = true;
        }
        Loaded += OnLoaded;
        Unloaded += (_, _) => ViewModel.PropertyChanged -= OnChanged;
    }

    public Visibility ShowBusy(bool busy, bool installing) =>
        busy && !installing ? Visibility.Visible : Visibility.Collapsed;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += OnChanged;
        ShowError();
        ShowOptions();
        if (!ViewModel.IsBusy) await ViewModel.LoadAsync();
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.ErrorCode)) ShowError();
        if (e.PropertyName == nameof(ViewModel.Options)) ShowOptions();
    }

    private void ShowError()
    {
        string? code = ViewModel.ErrorCode;
        // The result of an install says it with the name of what failed.
        ErrorBar.IsOpen = code is not null && !ViewModel.HasResult;
        if (code is null) return;
        ErrorBar.Title = _texts.Get("ErrorTitle");
        ErrorBar.Message = ViewModel.ErrorText(code);
    }

    private void ShowOptions()
    {
        _showingOptions = true;
        AutoCheck.IsOn = ViewModel.Options.AutoCheck;
        PreReleases.IsOn = ViewModel.Options.PreReleases;
        FirmwareWrite.IsOn = ViewModel.Options.FirmwareWrite;
        Mirrors.Text = string.Join('\r', ViewModel.Options.Mirrors);
        _showingOptions = false;
    }

    private async void OnOptionToggled(object sender, RoutedEventArgs e)
    {
        if (_showingOptions) return;
        await ViewModel.SetOptionsAsync(ViewModel.Options with
        {
            AutoCheck = AutoCheck.IsOn, PreReleases = PreReleases.IsOn, FirmwareWrite = FirmwareWrite.IsOn,
        });
    }

    private async void OnMirrorsSaveClick(object sender, RoutedEventArgs e)
    {
        var lines = Mirrors.Text.Split('\r', '\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines.FirstOrDefault(l => Sources.CleanMirror(l) is null) is string bad)
        {
            ErrorBar.Title = _texts.Get("ErrorTitle");
            ErrorBar.Message = string.Format(_texts.Get("MirrorsBad"), bad);
            ErrorBar.IsOpen = true;
            return;
        }
        await ViewModel.SetOptionsAsync(ViewModel.Options with { Mirrors = lines });
    }

    private async void OnCheckClick(object sender, RoutedEventArgs e) => await ViewModel.CheckAsync();

    private async void OnInstallAllClick(object sender, RoutedEventArgs e) => await InstallAsync(ViewModel.AllIds);

    private async void OnInstallClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.IsBusy && sender is Button { Tag: string id }) await InstallAsync([id]);
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => ViewModel.Cancel();

    private async Task InstallAsync(IReadOnlyList<string> ids)
    {
        try
        {
            if (await ViewModel.PreviewAsync(ids) is not UpdatePreview preview || preview.Items.Count == 0) return;
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = _texts.Get("ConfirmTitle"),
                Content = new ScrollViewer { Content = Describe(preview) },
                PrimaryButtonText = _texts.Get("ConfirmYes"),
                CloseButtonText = _texts.Get("ConfirmNo"),
                DefaultButton = ContentDialogButton.Close,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            // Progress and result are at the top.
            Scroller.ChangeView(null, 0, null, true);
            await ViewModel.InstallAsync(preview);
        }
        // A second dialog, or the page is gone.
        catch (System.Runtime.InteropServices.COMException x) { ErrorLog.Write(x); }
    }

    private StackPanel Describe(UpdatePreview preview)
    {
        var panel = new StackPanel { Spacing = 8 };
        void Add(string text, string style) => panel.Children.Add(new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources[style],
        });
        foreach (var i in preview.Items)
        {
            var size = Math.Max(1, i.Size / 1_000_000);
            Add(i.From is null
                ? string.Format(_texts.Get("ConfirmLineNew"), ViewModel.NameOf(i.Id), i.To, size)
                : string.Format(_texts.Get("ConfirmLine"), ViewModel.NameOf(i.Id), i.From, i.To, size), "BodyStrongTextBlockStyle");
            foreach (var d in i.Drivers)
            {
                Add(d.From is null
                    ? string.Format(_texts.Get("ConfirmDriverNew"), d.Name, d.To)
                    : string.Format(_texts.Get("ConfirmDriver"), d.Name, d.From, d.To), "CaptionTextBlockStyle");
            }
            if (i.Id == Products.Firmware) Add(_texts.Get("ConfirmFirmware"), "BodyTextBlockStyle");
        }
        if (preview.Items.Any(i => i.Id != Products.Charsiu)) Add(_texts.Get("ConfirmRights"), "BodyTextBlockStyle");
        if (preview.Items.Any(i => i.RestartWindows)) Add(_texts.Get("ConfirmRestart"), "BodyTextBlockStyle");
        if (preview.Items.Any(i => i.RestartApp)) Add(_texts.Get("ConfirmApp"), "BodyTextBlockStyle");
        return panel;
    }

    private void OnRestartWindowsClick(object sender, RoutedEventArgs e)
    {
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        Process.Start(new ProcessStartInfo(Path.Combine(system, "shutdown.exe"), "/r /t 0") { UseShellExecute = false, CreateNoWindow = true });
    }

    private void OnRestartAppClick(object sender, RoutedEventArgs e) => App.Restart();
}
