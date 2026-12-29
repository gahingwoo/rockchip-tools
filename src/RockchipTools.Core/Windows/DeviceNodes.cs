// SPDX-License-Identifier: GPL-2.0-only
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using RockchipTools.Core.Devices;

namespace RockchipTools.Core;

// The state of a device from the configuration manager. It only looks.
[SupportedOSPlatform("windows")]
public sealed class DeviceNodes : IDeviceNodes
{
    private const uint Started = 0x8, HasProblem = 0x400;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int CM_Locate_DevNodeW(out uint node, string instance, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);

    public DeviceNode? Find(string instance) =>
        CM_Locate_DevNodeW(out var node, instance, 0) == 0 && CM_Get_DevNode_Status(out var status, out var problem, node, 0) == 0
            ? new DeviceNode((status & Started) != 0, (status & HasProblem) != 0 ? problem : 0) : null;
}

[SupportedOSPlatform("windows")]
public static class FileOwner
{
    // Does an administrator, the system or Windows' installer own it?
    public static bool IsAdmins(string path)
    {
        FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        var owner = info is DirectoryInfo d
            ? d.GetAccessControl(System.Security.AccessControl.AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier))
            : ((FileInfo)info).GetAccessControl(System.Security.AccessControl.AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier));
        return owner?.Value is "S-1-5-18" or "S-1-5-32-544" or "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
    }
}
