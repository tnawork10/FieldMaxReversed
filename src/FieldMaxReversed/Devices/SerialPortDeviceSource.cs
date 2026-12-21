using System.IO.Ports;

namespace FieldMaxReversed.Devices;

/// <summary>
/// Offers every COM port as a candidate FieldMaxII link (USB-CDC / serial-enabled meter).
/// </summary>
public sealed class SerialPortDeviceSource : IFieldMaxDeviceSource
{
    public Task<IReadOnlyList<FieldMaxDeviceInfo>> DetectAsync(CancellationToken cancellationToken = default)
    {
        var list = SerialPort.GetPortNames()
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Select(p => new FieldMaxDeviceInfo
            {
                Id = $"serial:{p}",
                SerialNumber = p,
                Description = $"Serial port {p}",
                Kind = FieldMaxDeviceKind.SerialPort,
                PortName = p,
            })
            .ToList();
        return Task.FromResult<IReadOnlyList<FieldMaxDeviceInfo>>(list);
    }
}