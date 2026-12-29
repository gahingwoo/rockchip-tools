// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class GraphicsBar : UserControl
{
    private static readonly PageTexts s_texts = new(Texts.Of("Drivers"));

    // One for the life of the program: a reinstall goes on while the user looks
    // at another page.
    public static DriversViewModel Shared { get; } =
        new(App.Backend, s_texts, new PageTexts(Texts.Of("Updates")), Texts.Language);

    public DriversViewModel ViewModel => Shared;

    public bool Not(bool value) => !value;

    public GraphicsBar()
    {
        InitializeComponent();
        OffBar.Title = s_texts.Get("OffTitle");
        ReinstallButton.Content = s_texts.Get("OffReinstall");
        OnButton.Content = s_texts.Get("OffTurnOn");
        SaveButton.Content = s_texts.Get("OffSave");
        SavedBar.Title = s_texts.Get("Saved");
        RestartBar.Message = s_texts.Get("RestartText");
        RestartButton.Content = s_texts.Get("RestartButton");
        // Reads the devices; the page itself goes first.
        Loaded += async (_, _) =>
        {
            App.ControlChanged += OnControlChanged;
            await Startup.Quiet;
            if (!Shared.IsWorking) await Shared.LoadAsync();
        };
        Unloaded += (_, _) => App.ControlChanged -= OnControlChanged;
    }

    private async void OnControlChanged()
    {
        Shared.ControlChanged();
        if (!Shared.IsWorking) await Shared.LoadAsync();
    }

    private async void OnReinstallClick(object sender, RoutedEventArgs e)
    {
        if (Shared.Graphics is { } gpu) await Shared.ReinstallAsync([gpu.Id]);
    }

    private async void OnOnClick(object sender, RoutedEventArgs e)
    {
        if (Shared.Graphics is { } gpu) await Shared.TurnAsync(gpu.Id, true);
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e) => await Shared.SaveDiagnosticsAsync();

    private void OnRestartClick(object sender, RoutedEventArgs e) => App.RestartWindows();
}
