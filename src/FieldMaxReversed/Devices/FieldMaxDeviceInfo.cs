namespace FieldMaxReversed.Devices;

/// <summary>How a detected FieldMaxII can be reached.</summary>
public enum FieldMaxDeviceKind
{
    /// <summary>An in-process <see cref="Transport.SimulatedFieldMaxMeter"/>.</summary>
    Simulated,
    /// <summary>A serial / USB-CDC port.</summary>
    SerialPort,
    /// <summary>A WinUSB device (the meter's native USB interface).</summary>
    WinUsb,
}

/// <summary>
/// A detectable FieldMaxII connection candidate: a stable <see cref="Id"/>, the meter's
/// serial number, a human description, and whatever locator the transport factory needs.
/// </summary>
public sealed record FieldMaxDeviceInfo
{
    /// <summary>Stable identifier for the dropdown / connect call (e.g. <c>winusb:0095G17R</c>).</summary>
    public required string Id { get; init; }

    public required string SerialNumber { get; init; }

    public required string Description { get; init; }

    public required FieldMaxDeviceKind Kind { get; init; }

    /// <summary>COM port name (SerialPort devices).</summary>
    public string? PortName { get; init; }

    /// <summary>Windows device-interface path (WinUsb devices).</summary>
    public string? DevicePath { get; init; }

    public override string ToString() => Description;
}