// SPDX-License-Identifier: GPL-2.0-only
// A native program has only the types somebody names. The lists the view models
// hand to XAML are made in the Core library, which knows nothing of WinRT, so
// they are named here; casts of what XAML made carry DynamicWindowsRuntimeCast.
using RockchipTools.Core.ViewModels;
using WinRT;

[assembly: GeneratedWinRTExposedExternalType(typeof(List<DisplayRow>))]
[assembly: GeneratedWinRTExposedExternalType(typeof(DisplayRow[]))]
[assembly: GeneratedWinRTExposedExternalType(typeof(List<UpdateRow>))]
[assembly: GeneratedWinRTExposedExternalType(typeof(UpdateRow[]))]
[assembly: GeneratedWinRTExposedExternalType(typeof(List<DeviceRow>))]
[assembly: GeneratedWinRTExposedExternalType(typeof(DeviceRow[]))]
[assembly: GeneratedWinRTExposedExternalType(typeof(List<HardwareGroup>))]
[assembly: GeneratedWinRTExposedExternalType(typeof(HardwareGroup[]))]
[assembly: GeneratedWinRTExposedExternalType(typeof(List<HardwareRow>))]
[assembly: GeneratedWinRTExposedExternalType(typeof(HardwareRow[]))]
[assembly: GeneratedWinRTExposedExternalType(typeof(HardwareRow))]
[assembly: GeneratedWinRTExposedExternalType(typeof(List<NpuModelRow>))]
[assembly: GeneratedWinRTExposedExternalType(typeof(NpuModelRow[]))]
[assembly: GeneratedWinRTExposedExternalType(typeof(List<string>))]
