// SPDX-License-Identifier: GPL-2.0-only
using System;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RockchipTools.Core;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class MonitorPage : Page
{
    private DispatcherQueueTimer? _timer;

    public MonitorViewModel ViewModel { get; }

    public Visibility Without(bool has) => has ? Visibility.Collapsed : Visibility.Visible;

    public string ErrorText(string? code) =>
        code is null ? "" : string.Format(Texts.Of("Monitor").GetString("ErrorText"), code);

    public MonitorPage()
    {
        ViewModel = new MonitorViewModel(App.Backend);
        InitializeComponent();
        ViewModel.Placeholder = NotAvailable.Text;
        ViewModel.ZoneTexts = new PageTexts(Texts.Of("Zones"));
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_timer == null)
        {
            _timer = DispatcherQueue.CreateTimer();
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += OnTick;
        }
        _timer.Start();
        await ViewModel.LoadOptionsAsync();
        ShowOptions();
        await ViewModel.SampleAsync();
    }

    private bool _showingOptions;

    private void ShowOptions()
    {
        if (ViewModel.Options is not { } o) return;
        _showingOptions = true;
        Place.SelectedIndex = (int)o.Place;
        ClickThrough.IsOn = o.ClickThrough;
        // A view that is only there when opened gets no clicks to pass on.
        ClickThrough.IsEnabled = o.Place != MonitorPlace.WhenOpened;
        Headphones.IsOn = o.SwitchHeadphones;
        Autostart.IsOn = o.StartWithWindows;
        _showingOptions = false;
    }

    private async Task SaveAsync()
    {
        if (_showingOptions || Place.SelectedIndex < 0) return;
        await ViewModel.SetOptionsAsync(new MonitorOptions(
            (MonitorPlace)Place.SelectedIndex, ClickThrough.IsOn, Headphones.IsOn, Autostart.IsOn));
        ShowOptions();
    }

    private async void OnPlaceChanged(object sender, SelectionChangedEventArgs e) => await SaveAsync();

    private async void OnOptionToggled(object sender, RoutedEventArgs e) => await SaveAsync();

    private async void OnShowClick(object sender, RoutedEventArgs e) => await ViewModel.ShowMonitorAsync();

    private async void OnResetClick(object sender, RoutedEventArgs e) => await ViewModel.ResetPlaceAsync();

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _timer?.Stop();
    }

    private async void OnTick(DispatcherQueueTimer sender, object args)
    {
        await ViewModel.SampleAsync();
        if (!Place.IsDropDownOpen && !ViewModel.IsBusy && await ViewModel.RefreshOptionsAsync()) ShowOptions();
    }
}
