using System.Runtime.InteropServices;
using FieldMaxReversed.Transport.WinUsb;
using Microsoft.Extensions.Logging;

namespace FieldMaxReversed.Transport.WinUsb;

/// <summary>
/// <see cref="IFieldMaxTransport"/> over a WinUSB FieldMaxII: commands go to bulk pipe 1,
/// replies + data packets come from bulk pipe 0. Mirrors what <c>FieldMax2Lib.dll</c> does
/// (WinUsb_Initialize + ReadPipe/WritePipe/ControlTransfer), minus the DLL's handle table.
/// </summary>
public sealed class WinUsbTransport(string devicePath, string serialNumber) : IFieldMaxTransport
{
    IntPtr deviceHandle;
    IntPtr interfaceHandle;
    WinUsbStream? stream;
    bool disposed;

    public Stream Stream => stream ?? throw new FieldMaxNotConnectedException($"WinUSB transport '{Name}' is not open.");

    public bool IsOpen => interfaceHandle != IntPtr.Zero;

    public string Name => $"WinUSB {serialNumber}";

    public void Open()
    {
        if (IsOpen) return;

        deviceHandle = IntPtr.Zero;
        foreach (var candidate in CreateFilePathCandidates(devicePath))
        {
            deviceHandle = WinUsbNative.CreateFileW(
                candidate,
                WinUsbNative.GENERIC_READ | WinUsbNative.GENERIC_WRITE,
                WinUsbNative.FILE_SHARE_READ | WinUsbNative.FILE_SHARE_WRITE,
                IntPtr.Zero,
                WinUsbNative.OPEN_EXISTING,
                WinUsbNative.FILE_ATTRIBUTE_NORMAL,
                IntPtr.Zero);
            if (deviceHandle != IntPtr.Zero && deviceHandle != WinUsbNative.InvalidHandle) break;
        }

        if (deviceHandle == IntPtr.Zero || deviceHandle == WinUsbNative.InvalidHandle)
            throw new FieldMaxException($"CreateFile failed for '{devicePath}' (Win32 error {Marshal.GetLastWin32Error()}).");

        if (!WinUsbNative.WinUsb_Initialize(deviceHandle, out interfaceHandle))
        {
            int err = Marshal.GetLastWin32Error();
            WinUsbNative.CloseHandle(deviceHandle);
            deviceHandle = IntPtr.Zero;
            throw new FieldMaxException($"WinUsb_Initialize failed for '{devicePath}' (Win32 error {err}).");
        }

        stream = new WinUsbStream(interfaceHandle);

        // APP OPEN notification (best effort — the protocol itself rides the bulk pipes).
        TryControlTransfer(new WinUsbNative.WINUSB_SETUP_PACKET
        {
            RequestType = 0x40, // host-to-device, vendor, device
            Request = WinUsbNative.VendorAppOpen,
            Value = 0,
            Index = 0,
            Length = 0,
        });
    }

    /// <summary>
    /// The locator may be a WMI device-instance path (<c>USB\VID_…</c>); CreateFile also
    /// accepts the <c>\\.\\</c> and <c>\\?\</c> prefixed forms. Try each in turn.
    /// </summary>
    static IEnumerable<string> CreateFilePathCandidates(string path)
    {
        // A device-instance path (USB\VID_…) isn't openable; resolve its device-interface
        // paths (\\?\usb#…) first — those are what CreateFile/WinUsb_Initialize accept.
        foreach (var interfacePath in WinUsbNative.GetDeviceInterfacePaths(path))
            yield return interfacePath;

        yield return path;
        if (!path.StartsWith(@"\\?\\", StringComparison.Ordinal) && !path.StartsWith(@"\\.\\", StringComparison.Ordinal))
        {
            yield return @"\\.\" + path;
            yield return @"\\?\" + path;
        }
    }

    public void Close()
    {
        if (!IsOpen) return;

        TryControlTransfer(new WinUsbNative.WINUSB_SETUP_PACKET
        {
            RequestType = 0x40,
            Request = WinUsbNative.VendorAppClose,
            Value = 0,
            Index = 0,
            Length = 0,
        });

        stream?.Dispose();
        stream = null;

        if (interfaceHandle != IntPtr.Zero) { WinUsbNative.WinUsb_PipeReset(interfaceHandle, WinUsbNative.ReadPipe); }
        if (deviceHandle != IntPtr.Zero) WinUsbNative.CloseHandle(deviceHandle);

        interfaceHandle = IntPtr.Zero;
        deviceHandle = IntPtr.Zero;
    }

    /// <summary>
    /// WinUSB has no input-buffer discard like a serial port; pending packets are handled
    /// by <see cref="FieldMaxDevice.ReadReplyAsync"/> skipping data-packet headers instead.
    /// </summary>
    public void Drain() { }

    void TryControlTransfer(WinUsbNative.WINUSB_SETUP_PACKET packet)
    {
        if (interfaceHandle == IntPtr.Zero) return;
        try
        {
            WinUsbNative.WinUsb_ControlTransfer(interfaceHandle, packet, Array.Empty<byte>(), 0, out _, IntPtr.Zero);
        }
        catch (Exception)
        {
            // best effort
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Close();
    }
}

/// <summary>
/// A <see cref="Stream"/> over the WinUSB bulk pipes: <c>Write</c> → pipe 1,
/// <c>Read</c> → pipe 0 (synchronous transfers).
/// </summary>
sealed class WinUsbStream(IntPtr interfaceHandle) : Stream
{
    bool disposed;

    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override void Flush() { }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (count == 0) return 0;
        ObjectDisposedException.ThrowIf(disposed, this);

        // WinUsb_ReadPipe fills Buffer[0..n]; stage into a temp when offset != 0 or count < buffer.Length.
        byte[] stage = (offset == 0 && count == buffer.Length) ? buffer : new byte[count];
        if (!WinUsbNative.WinUsb_ReadPipe(interfaceHandle, WinUsbNative.ReadPipe, stage, (uint)count, out uint transferred, IntPtr.Zero))
            throw new FieldMaxException($"WinUsb_ReadPipe failed (Win32 error {Marshal.GetLastWin32Error()}).");

        if (stage != buffer) Buffer.BlockCopy(stage, 0, buffer, offset, (int)transferred);
        return (int)transferred;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        if (count == 0) return;
        ObjectDisposedException.ThrowIf(disposed, this);

        byte[] stage = (offset == 0 && count == buffer.Length) ? buffer : new byte[count];
        if (stage != buffer) Buffer.BlockCopy(buffer, offset, stage, 0, count);

        if (!WinUsbNative.WinUsb_WritePipe(interfaceHandle, WinUsbNative.WritePipe, stage, (uint)count, out _, IntPtr.Zero))
            throw new FieldMaxException($"WinUsb_WritePipe failed (Win32 error {Marshal.GetLastWin32Error()}).");
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        disposed = true;
        base.Dispose(disposing);
    }
}