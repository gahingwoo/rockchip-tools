// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.Windows.ApplicationModel.Resources;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.App;

// Texts by key for a view model; empty for a key that is not there.
internal sealed class PageTexts(ResourceLoader loader) : IUpdateTexts
{
    public string Get(string key)
    {
        try { return loader.GetString(key) ?? ""; }
        catch (Exception) { return ""; }
    }
}
