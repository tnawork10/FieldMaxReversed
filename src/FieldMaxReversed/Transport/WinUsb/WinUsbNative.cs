using System.Runtime.InteropServices;

namespace FieldMaxReversed.Transport.WinUsb;

/// <summary>P/Invoke surface for setupapi / kernel32 / winusb (the FieldMax's native transport).</summary>
internal static class WinUsbNative
{
    // --- constants ---
    public const uint DIGCF_PRESENT = 0x00000002;
    public const uint DIGCF_DEVICEINTERFACE = 0x00000010;
    public const uint GENERIC_READ = 0x8000_0000;
    public const uint GENERIC_WRITE = 0x4000_0000;
    public const uint FILE_SHARE_READ = 0x0000_0001;
    public const uint FILE_SHARE_WRITE = 0x0000_0002;
    public const uint OPEN_EXISTING = 3;
    public const uint FILE_ATTRIBUTE_NORMAL = 0x80;

    /// <summary>FieldMaxII USB identifiers (VID_0D4D / PID_0033).</summary>
    public const string FieldMaxVidPid = "vid_0d4d&pid_0033";

    public const byte ReadPipe = 0;   // PIPE 0 — replies + data packets (bulk IN)
    public const byte WritePipe = 1;  // PIPE 1 — commands (bulk OUT)

    // Vendor requests on the control endpoint.
    public const byte VendorGetSerialNumber = 0xB0;
    public const byte VendorAppOpen = 0xB1;
    public const byte VendorAppClose = 0xB2;

    // --- setupapi ---

    [StructLayout(LayoutKind.Sequential)]
    public struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SP_DEVICE_INTERFACE_DETAIL_DATA
    {
        public int cbSize;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 512)]
        public string DevicePath;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr SetupDiGetClassDevsW(IntPtr ClassGuid, string? Enumerator, IntPtr HdevInfoList, uint Flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    public static extern bool SetupDiEnumDeviceInterfaces(
        IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid, int MemberIndex,
        ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    public static extern bool SetupDiGetDeviceInterfaceDetailW(
        IntPtr DeviceInfoSet, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData,
        ref SP_DEVICE_INTERFACE_DETAIL_DATA DeviceInterfaceDetailData, uint DeviceInterfaceDetailDataSize,
        ref uint RequiredSize, IntPtr DeviceInfoData);

    [DllImport("setupapi.dll")]
    public static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

    // --- kernel32 ---

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateFileW(
        string FileName, uint DesiredAccess, uint ShareMode, IntPtr SecurityAttributes,
        uint CreationDisposition, uint FlagsAndAttribute, IntPtr TemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr Handle);

    // --- winusb ---

    [StructLayout(LayoutKind.Sequential)]
    public struct WINUSB_SETUP_PACKET
    {
        public byte RequestType;
        public byte Request;
        public ushort Value;
        public ushort Index;
        public ushort Length;
    }

    [DllImport("winusb.dll", SetLastError = true)]
    public static extern bool WinUsb_Initialize(IntPtr DeviceHandle, out IntPtr InterfaceHandle);

    [DllImport("winusb.dll", SetLastError = true)]
    public static extern bool WinUsb_ReadPipe(
        IntPtr InterfaceHandle, byte PipeID, byte[] Buffer, uint BufferLength,
        out uint LengthTransferred, IntPtr Overlapped);

    [DllImport("winusb.dll", SetLastError = true)]
    public static extern bool WinUsb_WritePipe(
        IntPtr InterfaceHandle, byte PipeID, byte[] Buffer, uint BufferLength,
        out uint LengthTransferred, IntPtr Overlapped);

    [DllImport("winusb.dll", SetLastError = true)]
    public static extern bool WinUsb_ControlTransfer(
        IntPtr InterfaceHandle, WINUSB_SETUP_PACKET SetupPacket, byte[] Buffer, uint BufferLength,
        out uint LengthTransferred, IntPtr Overlapped);

    [DllImport("winusb.dll", SetLastError = true)]
    public static extern bool WinUsb_PipeReset(IntPtr InterfaceHandle, byte PipeID);

    // --- cfgmgr32: resolve a device-instance ID to its device-interface paths ---

    public const uint CM_GET_DEVICE_INTERFACE_LIST_PRESENT = 0;
    public const uint CR_SUCCESS = 0;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    public static extern uint CM_Get_Device_Interface_List_SizeW(
        ref uint RequiredLength, IntPtr InterfaceClassGuid, string DeviceId, uint Flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    public static extern uint CM_Get_Device_Interface_ListW(
        string DeviceId, IntPtr InterfaceClassGuid, System.Text.StringBuilder InterfaceList,
        uint BufferLength, uint Flags);

    /// <summary>
    /// Device-interface paths for a device-instance ID (e.g. <c>USB\VID_0D4D&amp;PID_0033\…</c>).
    /// A NULL class GUID requests every interface class; the returned buffer is a
    /// double-NUL-terminated list. <c>CreateFile</c>/<c>WinUsb_Initialize</c> need one of these
    /// <c>\\?\usb#…</c> paths — the instance path alone is not openable.
    /// </summary>
    public static string[] GetDeviceInterfacePaths(string deviceId)
    {
        uint length = 0;
        uint result = CM_Get_Device_Interface_List_SizeW(ref length, IntPtr.Zero, deviceId, CM_GET_DEVICE_INTERFACE_LIST_PRESENT);
        if (result != CR_SUCCESS || length == 0) return Array.Empty<string>();

        for (int attempt = 0; attempt < 2; attempt++)
        {
            var buffer = new System.Text.StringBuilder((int)length);
            result = CM_Get_Device_Interface_ListW(deviceId, IntPtr.Zero, buffer, length, CM_GET_DEVICE_INTERFACE_LIST_PRESENT);
            if (result == CR_SUCCESS)
                return buffer.ToString().Split('\0', StringSplitOptions.RemoveEmptyEntries);
            length *= 2;   // under-sized buffer — grow once and retry
        }
        return Array.Empty<string>();
    }

    public static IntPtr InvalidHandle => new(-1);
}