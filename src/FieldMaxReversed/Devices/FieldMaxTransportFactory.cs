using FieldMaxReversed.Transport;
using FieldMaxReversed.Transport.WinUsb;

namespace FieldMaxReversed.Devices;

/// <summary>Builds the <see cref="IFieldMaxTransport"/> for a detected device.</summary>
public static class FieldMaxTransportFactory
{
    public static IFieldMaxTransport Create(FieldMaxDeviceInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return info.Kind switch
        {
            FieldMaxDeviceKind.Simulated => new SimulatedFieldMaxMeter(info.SerialNumber),
            FieldMaxDeviceKind.SerialPort => new SerialPortTransport(
                info.PortName ?? throw new FieldMaxException($"Device '{info.Id}' has no port name.")),
            FieldMaxDeviceKind.WinUsb => new WinUsbTransport(
                info.DevicePath ?? throw new FieldMaxException($"Device '{info.Id}' has no device path."),
                info.SerialNumber),
            _ => throw new FieldMaxException($"Unknown device kind '{info.Kind}'."),
        };
    }
}