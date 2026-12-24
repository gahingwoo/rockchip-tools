// SPDX-License-Identifier: GPL-2.0-only
using System;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
        await ViewModel.SampleAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _timer?.Stop();
    }

    private async void OnTick(DispatcherQueueTimer sender, object args)
    {
        await ViewModel.SampleAsync();
    }
}
