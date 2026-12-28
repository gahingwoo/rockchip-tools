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

    public bool HasError(string? code) => code is not null;

    public string ErrorText(string? code) =>
        code is null ? "" : string.Format(Texts.Of("Monitor").GetString("ErrorText"), code);

    public MonitorPage()
    {
        ViewModel = new MonitorViewModel(App.Backend);
        InitializeComponent();
        _showingOptions = false;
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
        Startup.PageReady("Monitor");
    }

    // True from the start: making the page sets the slider as well.
    private bool _showingOptions = true;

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
        ShowOpacity(o.Opacity);
        _showingOptions = false;
    }

    // By itself the monitor has some 75 %, a little more or less with light or
    // dark mode: the slider is there, and the text says that nobody chose it.
    private void ShowOpacity(int? percent)
    {
        OpacitySlider.Value = percent ?? 75;
        SayOpacity(percent);
    }

    private void SayOpacity(int? percent)
    {
        OpacityValue.Text = percent is int p ? $"{p} %" : Texts.Of("Monitor").GetString("OpacityNone");
        OpacityDefault.IsEnabled = percent is not null;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(OpacitySlider, OpacityValue.Text);
    }

    private async void OnOpacityChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_showingOptions) return;
        int percent = (int)Math.Round(e.NewValue);
        SayOpacity(percent);
        await ViewModel.SetOpacityAsync(percent);
    }

    private async void OnOpacityDefaultClick(object sender, RoutedEventArgs e)
    {
        // The button is about to be disabled, and the keyboard would be nowhere.
        OpacitySlider.Focus(FocusState.Programmatic);
        _showingOptions = true;
        ShowOpacity(null);
        _showingOptions = false;
        await ViewModel.SetOpacityAsync(null);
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
        // The menu of the monitor itself changes the same settings.
        if (!Place.IsDropDownOpen && !ViewModel.IsBusy && await ViewModel.RefreshOptionsAsync()) ShowOptions();
    }
}
