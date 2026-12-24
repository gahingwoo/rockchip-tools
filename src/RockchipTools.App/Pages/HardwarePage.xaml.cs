// SPDX-License-Identifier: GPL-2.0-only
using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.Core;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App.Pages;

public sealed partial class HardwarePage : Page
{
    private static ResourceLoader? s_loader;

    public HardwareViewModel ViewModel { get; }

    public HardwarePage()
    {
        ViewModel = new HardwareViewModel(App.Backend);
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoadAsync();
    }

    // Empty string when the key is unknown or the resources cannot be read.
    private static string Lookup(string key)
    {
        try
        {
            s_loader ??= Texts.Of("Hardware");
            return s_loader.GetString(key) ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    // Texts that came with the setting, in the language of the window.
    private static string? Pick(LocalizedText? text) =>
        text is null ? null : Texts.IsChinese ? text.Zh : text.En;

    public static string TitleOf(string id, LocalizedText? title) => Pick(title) ?? NameFor(id);

    public static string DescriptionOf(string id, LocalizedText? text) => Pick(text) ?? SentenceFor(id);

    public static Visibility HasDescription(string id, LocalizedText? text) =>
        DescriptionOf(id, text).Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    // A setting the resources do not know still shows, with its id as name.
    public static string NameFor(string id)
    {
        string name = Lookup(id + "/Name");
        return name.Length > 0 ? name : id;
    }

    public static string SentenceFor(string id) => Lookup(id + "/Sentence");

    public static string DefaultFor(string kind, string value)
    {
        string shown = value;
        if (kind == "bool")
        {
            shown = Lookup(HardwareViewModel.IsTrue(value) ? "ValueOn" : "ValueOff");
            if (shown.Length == 0) shown = value;
        }
        string format = Lookup("DefaultFormat");
        return format.Contains("{0}") ? format.Replace("{0}", shown) : shown;
    }

    public static string ErrorFor(string? code)
    {
        if (string.IsNullOrEmpty(code)) return string.Empty;
        string format = Lookup("ErrorFormat");
        return format.Contains("{0}") ? format.Replace("{0}", code) : code;
    }

    public static Visibility HasText(string? text) =>
        string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
}
