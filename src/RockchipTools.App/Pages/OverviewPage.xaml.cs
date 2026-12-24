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
        ViewModel = new OverviewViewModel(App.Backend);
        InitializeComponent();
        ViewModel.Placeholder = NotAvailable.Text;
        ViewModel.ZoneTexts = new PageTexts(Texts.Of("Zones"));
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync();
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoadAsync();
    }
}
