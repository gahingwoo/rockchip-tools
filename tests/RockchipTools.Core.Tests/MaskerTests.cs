// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Tests;

public class MaskerTests
{
    private static string Mask(string text) => new Masker(new PersonalNames(
        ["MYBOX"], ["alice", "Bob Smith", "a", "user", "张三"], ["Blue House"], ["SN12345678", "00000000"], ["10.35.15.99"])).Mask(text);

    [Theory]
    [InlineData("MyBox and mybox.lan", "<computer> and <computer>.lan")]
    [InlineData(@"\\MYBOX\share MYBOX\Alice", @"\\<computer>\share <computer>\<user1>")]
    [InlineData("was DESKTOP-AB12CD3 before", "was <computer> before")]
    [InlineData("Alice, ALICE; malice alice2", "<user1>, <user1>; malice alice2")]
    [InlineData(@"C:\Users\Bob Smith\x c:\users\alice", @"C:\Users\<user2>\x c:\users\<user1>")]
    [InlineData(@"C:\Users\a\x a user of a USB stick", @"C:\Users\<user3>\x a user of a USB stick")]
    [InlineData(@"MYBOX\user is a user", @"<computer>\<user4> is a user")]
    [InlineData(@"C:\\Users\\gone\\x C:/Users/GONE/y", @"C:\\Users\\<user6>\\x C:/Users/<user6>/y")]
    [InlineData(@"C:\Users\Public\x C:\Users\Default\y", @"C:\Users\Public\x C:\Users\Default\y")]
    [InlineData("用户张三已登录", "用户<user5>已登录")]
    [InlineData("S-1-5-21-1-2-3-1001 S-1-5-18", "<sid1> S-1-5-18")]
    [InlineData("02:11:22:aa:bb:cc 02-11-22-AA-BB-CC 02:11:22:aa:bb:cd", "<mac1> <mac1> <mac2>")]
    [InlineData(@"BTHENUM\DEV_021122AABBCC\7&1a&0&021122AABBCC_C00000000", @"BTHENUM\DEV_<mac1>\7&1a&0&<mac1>_C00000000")]
    [InlineData("192.168.1.7, 10.0.0.5:80 at 10.0.0.5.", "<ip1>, <ip2>:80 at <ip2>.")]
    [InlineData("fe80::1a2b:3c4d and 2001:db8:0:1:2:3:4:5", "<ip1> and <ip2>")]
    [InlineData("12/29/2026 server 10.1.2.3", "12/29/2026 server <ip1>")]
    [InlineData("mail to Some.One@example.org", "mail to <mail1>")]
    [InlineData("joined Blue House; SSID : Next Door 5G", "joined <network1>; SSID : <network2>")]
    [InlineData("board sn12345678, SerialNumber: Z9X8Y7", "board <serial1>, SerialNumber: <serial2>")]
    [InlineData(@"USB\VID_0BDA&PID_8153\ABC001 USBSTOR#Disk&Ven_X&Prod_Y&Rev_1#ABC001&0#", @"USB\VID_0BDA&PID_8153\<serial1> USBSTOR#Disk&Ven_X&Prod_Y&Rev_1#<serial1>&0#")]
    public void ReplacesWhatIsPersonal(string text, string masked) => Assert.Equal(masked, Mask(text));

    [Theory]
    [InlineData("gpu 10.35.15.994 2026-12-29")]
    [InlineData("wifi 10.35.15.99 2026-12-29")]
    [InlineData("Driver Version: 06/21/2026 10.35.1.2")]
    [InlineData("驱动程序版本:     06/21/2026 10.35.1.2")]
    [InlineData("DriverVer = 06/21/2026,10.35.1.2; DriverVersion: 10.35.1.2; File version - 1.2.3.4")]
    [InlineData("Windows 10.0.26100.1 127.0.0.1 0.0.0.0")]
    [InlineData(@"ACPI\VEN_RKCP&DEV_0D20 PCI\VEN_10EC&DEV_8125&SUBSYS_012310EC&REV_05\4&1a2b3c4d&0&0000")]
    [InlineData(@"USB\VID_0BDA&PID_8153&REV_3100 USB\ROOT_HUB30\5&2f1c&0&0 C:\usb\rkusb\rkusb.inf")]
    [InlineData("{4d36e968-e325-11ce-bfc1-08002be10318} rk.inf_arm64_1a2b3c4d5e6f7890")]
    [InlineData("0x00000116 (0xffffe00012345678, 0xfffff80112345678, 0x00000000c000009a, 0x0000000000000004) 00000000")]
    [InlineData("2026-12-29 10:11:12.123 std::dead::beef 12:34:56")]
    public void LeavesWhatDebuggingNeeds(string text) => Assert.Equal(text, Mask(text));

    [Fact]
    public void ANameStaysTheSameInEveryFile()
    {
        var m = new Masker(new PersonalNames([], [], [], [], []));
        Assert.Equal("<mac1>", m.Mask("02:11:22:33:44:55"));
        Assert.Equal("<mac2> <mac1>", m.Mask("02:11:22:33:44:56 02-11-22-33-44-55"));
        Assert.Equal("<mac1> a computer", m.Mask("<mac1> a computer"));
    }

    [Fact]
    public void FindsTheSerialNumbersOfTheMachine()
    {
        byte[] system = [1, 27, 0, 0, 1, 2, 0, 3, .. Enumerable.Range(1, 16).Select(i => (byte)i), 6, 0, 0, .. "Maker\0Board\0SN-0042\0\0"u8];
        byte[] end = [127, 4, 9, 0, 0, 0];
        Assert.Equal(new[] { "SN-0042", "04030201-0605-0807-090a-0b0c0d0e0f10", "01020304-0506-0708-090a-0b0c0d0e0f10" },
            Smbios.Serials([.. new byte[8], .. system, .. end]));
        Assert.Empty(Smbios.Serials([]));
        Assert.Empty(Smbios.Serials([.. new byte[8], 1, 27, 0]));
    }

    [Fact]
    public void AnEventIsItsMessageAndItsData()
    {
        var e = EventEntry.Parse("""
            <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='Microsoft-Windows-Kernel-Power'/>
            <EventID>41</EventID><Level>1</Level><TimeCreated SystemTime='2026-12-29T08:00:00.1234567Z'/><Computer>MYBOX</Computer></System>
            <EventData><Data Name='BugcheckCode'>278</Data><Data Name='Empty'></Data><Data>plain</Data><Binary>4D00</Binary></EventData></Event>
            """);
        Assert.Equal(("Microsoft-Windows-Kernel-Power", "41", "critical"), (e.Provider, e.Id, e.Level));
        Assert.EndsWith(" Microsoft-Windows-Kernel-Power 41 critical\n  One.\n  Two.\n    BugcheckCode: 278\n    Data: plain\n", e.Describe("One.\r\n\r\nTwo."));
    }
}
