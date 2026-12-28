// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class OverviewPage : Page
{
    public OverviewViewModel ViewModel { get; }

    public bool Not(bool value) => !value;

    public string ErrorText(string? code) =>
        code is null ? "" : string.Format(Texts.Of("Overview").GetString("ErrorText"), code);

    public OverviewPage()
    {
        ViewModel = new OverviewViewModel(App.Backend) { Language = Texts.Language };
        InitializeComponent();
        ViewModel.Placeholder = NotAvailable.Text;
        ViewModel.ZoneTexts = new PageTexts(Texts.Of("Zones"));
        ViewModel.Texts = new PageTexts(Texts.Of("Overview"));
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModel.WindowsBuild)) Startup.PageValues("Overview");
        };
        Loaded += (_, _) =>
        {
            App.ControlChanged += ViewModel.ControlChanged;
            App.UpdatesChecked += OnUpdatesChecked;
            ViewModel.ControlChanged();
        };
        Unloaded += (_, _) =>
        {
            App.ControlChanged -= ViewModel.ControlChanged;
            App.UpdatesChecked -= OnUpdatesChecked;
        };
    }

    private async void OnUpdatesChecked() => await ViewModel.UpdatesCheckedAsync();

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.ShowLastAsync();
        await ViewModel.LoadAsync();
        Startup.PageReady("Overview");
    }

    private void OnNoticeClose(InfoBar sender, object args) => ViewModel.CloseNotice();

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoadAsync();
    }
}
