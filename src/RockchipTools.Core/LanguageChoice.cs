// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core;

// The language the user chose for the window; none: the one of Windows.
public sealed class LanguageChoice(string folder)
{
    public static readonly IReadOnlyList<string> Known = ["en-US", "zh-Hans"];

    private string FileName => Path.Combine(folder, "language.txt");

    public string? Read()
    {
        try { return File.ReadAllText(FileName).Trim() is var l && Known.Contains(l) ? l : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public void Write(string? language)
    {
        Directory.CreateDirectory(folder);
        if (language is null) File.Delete(FileName);
        else File.WriteAllText(FileName, language);
    }
}
