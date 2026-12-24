// SPDX-License-Identifier: GPL-2.0-only
using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class DisksPage : Page
{
    private readonly ResourceLoader _strings = new ResourceLoader("Disks");

    public DisksViewModel ViewModel { get; }

    public DisksPage()
    {
        ViewModel = new DisksViewModel(App.Backend);
        InitializeComponent();
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModel.ErrorCode)) ShowError();
        };
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoadAsync();
    }

    private void ShowError()
    {
        string? code = ViewModel.ErrorCode;
        if (code is null)
        {
            ErrorBar.IsOpen = false;
            return;
        }
        ErrorBar.Title = _strings.GetString("ErrorTitle");
        ErrorBar.Message = string.Format(_strings.GetString("ErrorText"), code);
        ErrorBar.IsOpen = true;
    }
}
