namespace FieldMaxReversed.Devices;

/// <summary>
/// Discovers connectable FieldMaxII devices (serial numbers / ports / WinUSB paths).
/// Implementations must not throw for "nothing found" — return an empty list.
/// </summary>
public interface IFieldMaxDeviceSource
{
    Task<IReadOnlyList<FieldMaxDeviceInfo>> DetectAsync(CancellationToken cancellationToken = default);
}