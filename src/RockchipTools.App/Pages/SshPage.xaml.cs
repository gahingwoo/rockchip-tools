// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.Core;
using RockchipTools.Core.ViewModels;
using Windows.ApplicationModel.DataTransfer;

namespace RockchipTools.App.Pages;

public sealed partial class SshPage : Page
{
    private readonly ResourceLoader _texts = Texts.Of("Ssh");
    private readonly SshViewModel _model = new(App.Backend, SshAddress.Mine, Environment.UserName);
    private bool _showing;

    public SshPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await DoAsync(_model.LoadAsync);
    }

    private async Task DoAsync(Func<Task> work)
    {
        ErrorBar.IsOpen = DoneBar.IsOpen = false;
        BusyPanel.Visibility = Visibility.Visible;
        FixButton.IsEnabled = OnSwitch.IsEnabled = PasswordSwitch.IsEnabled = AddButton.IsEnabled = KeyList.IsHitTestVisible = false;
        await work();
        BusyPanel.Visibility = Visibility.Collapsed;
        Show();
    }

    private void Show()
    {
        var known = _model.State is not null;
        _showing = true;
        OnSwitch.IsOn = _model.IsOn;
        PasswordSwitch.IsOn = _model.State?.Password ?? true;
        _showing = false;
        FixButton.IsEnabled = true;
        OnSwitch.IsEnabled = known;
        PasswordSwitch.IsEnabled = AddButton.IsEnabled = KeyList.IsHitTestVisible = known;
        Commands.Text = string.Join('\n', _model.Commands);
        ConnectPanel.Visibility = _model.Commands.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        LoginPanel.Visibility = _model.IsOn ? Visibility.Visible : Visibility.Collapsed;
        KeyList.Children.Clear();
        foreach (var key in _model.Keys)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(new TextBlock { Text = SshKey.NameOf(key), VerticalAlignment = VerticalAlignment.Center });
            var remove = new HyperlinkButton { Content = _texts.GetString("Remove") };
            remove.Click += async (_, _) => await DoAsync(() => _model.ChangeAsync(SshChange.RemoveKey, key));
            row.Children.Add(remove);
            KeyList.Children.Add(row);
        }
        if (_model.ErrorCode is string code)
        {
            var text = _texts.GetString("Error_" + code);
            ErrorBar.Message = text.Length > 0 ? text : string.Format(_texts.GetString("Error_other"), code);
            ErrorBar.IsOpen = true;
        }
    }

    private async void OnFixClick(object sender, RoutedEventArgs e)
    {
        var done = false;
        await DoAsync(async () => done = await _model.ChangeAsync(SshChange.Fix));
        DoneBar.IsOpen = done;
    }

    private async void OnToggled(object sender, RoutedEventArgs e)
    {
        if (!_showing) await DoAsync(() => _model.ChangeAsync(OnSwitch.IsOn ? SshChange.On : SshChange.Off));
    }

    private async void OnPasswordToggled(object sender, RoutedEventArgs e)
    {
        if (!_showing) await DoAsync(() => _model.ChangeAsync(PasswordSwitch.IsOn ? SshChange.PasswordOn : SshChange.PasswordOff));
    }

    private async void OnAddClick(object sender, RoutedEventArgs e)
    {
        if (SshKey.Clean(KeyBox.Text) is not string key)
        {
            ErrorBar.Message = _texts.GetString("Error_bad_key");
            ErrorBar.IsOpen = true;
            return;
        }
        await DoAsync(async () => { if (await _model.ChangeAsync(SshChange.AddKey, key)) KeyBox.Text = ""; });
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (_model.Commands.Count == 0) return;
        var data = new DataPackage();
        data.SetText(_model.Commands[0]);
        Clipboard.SetContent(data);
    }
}
