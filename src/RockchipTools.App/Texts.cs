// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.Windows.ApplicationModel.Resources;

namespace RockchipTools.App;

// The texts of one .resw file. A single name given to ResourceLoader is taken
// as the name of a .pri file, so the file and the map are both named here.
internal static class Texts
{
    public static ResourceLoader Of(string map) =>
        new(ResourceLoader.GetDefaultResourceFilePath(), map);

    public static bool IsChinese { get; } = Of("Shell").GetString("Language") == "zh-Hans";

    // As the scripts and the view models want it.
    public static string Language => IsChinese ? "zh-CN" : "en";
}
