# Decision: UI toolkit

Chosen: **WinUI 3 with C# on .NET 10, unpackaged, Windows App SDK
self-contained, published as a native program (Native AOT).** View models live in a plain
`net8.0` library without UI types; the elevated helper is a separate exe.

## Options against the criteria

| Criterion | WinUI 3 (C#) | WinUI 3 (C++/WinRT) | WPF (.NET) | Win32 C++ |
| --- | --- | --- | --- | --- |
| Native look on 10 and 11 | Yes, same Fluent controls on both; the SDK runs from Windows 10 1809 [1] | Same | Fluent theme is "for Windows 11", default stays Aero2, setting it in code is experimental [3] | Old look, NavigationView would be hand made |
| ARM64 native | Yes | Yes | Yes | Yes |
| Start under 2 s on A72, 4 GB | Measured in CI, see below; on a board not yet | Likely best of the XAML options, not measured | Not measured | Fastest |
| Works without GPU driver | Expected through the software rasteriser, not found stated in the docs, must be proven on a board with the basic display driver | Same | Has a documented software mode | Yes (GDI) |
| Download size | Largest: SDK files and .NET runtime sit next to the exe [2] | SDK files only, hybrid CRT [2] | .NET runtime only | Smallest |
| Build on GitHub Windows runners | msbuild, cross builds ARM64 on x64 | Same, slower | dotnet build | msbuild |
| Admin part separate | Separate helper exe in every option | | | |
| Tests of view models, two languages, screen reader, scaling, touch | Plain xunit on a Linux runner; resw; UI Automation and scaling built in | Tests need a Windows runner | xunit; resx | All by hand |

## Why

Only WinUI 3 gives the same native navigation view, dark and light,
scaling, touch targets and screen reader support on Windows 10 19041 and
Windows 11 without drawing controls ourselves. C# over C++/WinRT because
this project is written without a local Windows build: the view models
compile and are tested on any runner, and mistakes cost fewer CI rounds.
Self-contained because the boards often have no Store and no network yet;
nothing has to be installed first and the folder can be copied [2]. The
Microsoft files shipped are the redistributable Windows App SDK and .NET
runtime files only.

## What can overturn it

1. Start time on a Cortex-A72 board above 2 s. First steps: ReadyToRun,
   trimming. If still too slow, move the window to C++/WinRT; the page
   XAML and the JSON interface stay.
2. No picture with the basic display driver. Then the fallback is WPF with
   software rendering for the repair pages. Test this first on a board.

## Checked in Microsoft's documentation (2026-12-24)

1. Windows App SDK overview: APIs run "on Windows 11 and earlier versions
   starting from Windows 10, version 1809".
   learn.microsoft.com/windows/apps/windows-app-sdk/
2. Self-contained deployment: `WindowsAppSDKSelfContained`; for unpackaged
   apps the SDK files are copied next to the exe and can be xcopy
   deployed; .NET must be published self-contained too; no single-file
   exe; C++ needs the hybrid CRT.
   learn.microsoft.com/windows/apps/package-and-deploy/self-contained-deploy/deploy-self-contained-apps
3. What's new in WPF for .NET 9: Fluent theme and `ThemeMode`.
   learn.microsoft.com/dotnet/desktop/wpf/whats-new/net90

Not checked in the documentation yet: software rendering of WinUI 3
without a GPU driver, WPF software mode details, download sizes in MB,
start times. These rows above are expectations, not facts.

## A native program (after 0.1.0)

0.1.0 was slow to start. Measured in CI on Windows on ARM (job "How fast it
starts"), until the window is on the screen, medians:

| | 0.1.0 | ReadyToRun | Native AOT |
| --- | ---: | ---: | ---: |
| methods compiled at the start | 2590 | 276 | 0 |
| processor time, files not in memory | 1500 ms | 750 ms | 200 to 430 ms |
| time, files in memory, beside 0.1.0 each time | | 442 to 220 ms | 411 to 107 ms |
| package (zip) | 78 MB | 90 MB | 37 MB |

The Windows App SDK and the Windows projection come without machine code, so
each start compiled them. ReadyToRun makes them larger: a first start, which
has to read them all, got no faster. That one is mostly the disk and the virus
scanner with the libraries of WinUI: in two runs the native program had its
window after 2.0 instead of 3.2 seconds, and after 3.2 as before. What to watch in a native program: a list
that XAML shows and a cast of what XAML made have to be named (`Native.cs`,
`DynamicWindowsRuntimeCast`); the pictures of the CI run show when one is
missing.

# Decision: the program says itself that it knows DPI

0.1.0 had no manifest of its own. Its published exe had one made by the Windows
App SDK with the classes of WinUI, and nothing about DPI, so Windows drew the
window at 100 % and stretched it. `src/RockchipTools.App/app.manifest` says
PerMonitorV2; the SDK merges it into its own. CI reads it back from the
published exe (`tools/check_manifest.py`) and asks the open window, also at the
scalings the runner's screen offers.

# Decision: one Rockchip Tools (0.1.0)

woa-rockchip released a bundle with the same name (monitor, NPU tools). This
program takes it over:

- **Folder** `Program Files\Rockchip Tools`. The program is in `versions\`; the
  monitor, `npu\` and `setup\` lie beside it under the paths the bundle had,
  because Charsiu Desktop and scripts look there. `Program Files\RK3576` is a
  link to it, for the released Charsiu Desktop.
- **Setup work** by the bundle's own functions (`rk3576-setup.ps1`, pinned in
  CI), called by `app-setup.ps1`, so there is one copy of that code.
- **Settings** of the monitor stay in `HKCU\Software\RK3576\Monitor`.
- The **desktop folder** of Maskrom Studio with the same name becomes one
  shortcut to the window, which has what was in it.
