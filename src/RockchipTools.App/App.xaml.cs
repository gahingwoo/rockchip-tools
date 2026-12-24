// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using RockchipTools.Core;

namespace RockchipTools.App;

public partial class App : Application
{
    // The window never changes the system itself. Until the script
    // functions (rktool.exe, docs/interface.md) exist, fixed data is shown.
    public static IToolBackend Backend { get; private set; } = new FakeBackend();

    private Window? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }
}
