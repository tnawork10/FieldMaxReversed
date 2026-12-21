using System.Management;
using System.Runtime.Versioning;
using FieldMaxReversed.Devices;

namespace FieldMaxReversed.Transport.WinUsb;

/// <summary>
/// Detects FieldMaxII meters attached over WinUSB (<c>VID_0D4D&amp;PID_0033</c>) via WMI
/// (<c>Win32_PnPEntity</c>). The serial number is the last segment of the device-instance
/// path (<c>USB\VID_0D4D&amp;PID_0033\&lt;serial&gt;</c>). Only present devices (Status "OK")
/// are listed; the instance path is kept as the transport locator.
/// </summary>
/// <remarks>
/// SetupAPI interface enumeration was tried first, but the meter's WinUSB interface class
/// GUID isn't a standard one and NULL-classGUID set creation failed on this host — WMI's
/// <c>Win32_PnPEntity</c> is the reliable cross-version way to list present PnP devices.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WinUsbDeviceSource : IFieldMaxDeviceSource
{
    public Task<IReadOnlyList<FieldMaxDeviceInfo>> DetectAsync(CancellationToken cancellationToken = default)
    {
        var list = new List<FieldMaxDeviceInfo>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT DeviceID, Name, Status FROM Win32_PnPEntity " +
                "WHERE DeviceID LIKE '%VID_0D4D%PID_0033%'");

            using var results = searcher.Get();
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    var deviceId = mo["DeviceID"] as string;
                    var status = mo["Status"] as string;
                    var name = mo["Name"] as string;

                    if (string.IsNullOrEmpty(deviceId)) continue;
                    if (!string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase)) continue; // present only

                    string serial = ExtractSerial(deviceId);
                    list.Add(new FieldMaxDeviceInfo
                    {
                        Id = $"winusb:{serial}",
                        SerialNumber = serial,
                        Description = $"{name ?? "FieldMaxII"} — WinUSB {serial}",
                        Kind = FieldMaxDeviceKind.WinUsb,
                        DevicePath = deviceId,
                    });
                }
            }
        }
        catch (Exception)
        {
            // WMI unavailable / query failed — degrade to an empty list (other sources still feed the dropdown).
        }
        return Task.FromResult<IReadOnlyList<FieldMaxDeviceInfo>>(list);
    }

    /// <summary>Serial = last backslash segment of the device-instance path.</summary>
    internal static string ExtractSerial(string deviceId)
    {
        var parts = deviceId.Split('\\');
        return parts.Length >= 2 ? parts[^1].ToUpperInvariant() : deviceId.ToUpperInvariant();
    }
}