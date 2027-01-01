// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class HardwarePage : Page
{
    private static readonly PageTexts s_texts = new(Texts.Of("Hardware"));

    // One for the life of the program, so that the restart is still asked for later.
    private static HardwareViewModel? s_viewModel;

    public static string RuntimeText => s_texts.Get("RuntimeText");
    public static string RuntimeLink => s_texts.Get("RuntimeLink");

    public HardwareViewModel ViewModel { get; }

    public HardwarePage()
    {
        ViewModel = s_viewModel ??= new HardwareViewModel(App.Backend, s_texts, new PageTexts(Texts.Of("Updates")), Texts.Language,
            new PageTexts(Texts.Of("Drivers")));
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            ViewModel.PropertyChanged += OnChanged;
            App.ControlChanged += OnControlChanged;
            await ViewModel.LoadAsync();
            Startup.PageValues("Hardware");
            Startup.PageReady("Hardware");
        };
        Unloaded += (_, _) =>
        {
            ViewModel.PropertyChanged -= OnChanged;
            App.ControlChanged -= OnControlChanged;
        };
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.IsBusy)) ViewModel.BusyChanged();
    }

    private async void OnControlChanged() => await ViewModel.LoadAsync();

    private async void OnSaveClick(object sender, RoutedEventArgs e) => await ViewModel.SaveAsync();

    private async void OnResetClick(object sender, RoutedEventArgs e) => await ViewModel.ResetAsync();

    private void OnRestartClick(object sender, RoutedEventArgs e) => App.RestartWindows();
}
