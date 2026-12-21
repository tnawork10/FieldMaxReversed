namespace FieldMaxReversed.Devices;

/// <summary>
/// Offers N in-process simulated meters so the UI/demo/tests work without hardware.
/// </summary>
public sealed class SimulatedDeviceSource(int count = 2) : IFieldMaxDeviceSource
{
    public Task<IReadOnlyList<FieldMaxDeviceInfo>> DetectAsync(CancellationToken cancellationToken = default)
    {
        int total = Math.Max(0, count);
        var list = new List<FieldMaxDeviceInfo>(total);
        for (int i = 1; i <= total; i++)
        {
            var serial = $"FM2-SIM-{i:D4}";
            list.Add(new FieldMaxDeviceInfo
            {
                Id = $"simulated:{serial}",
                SerialNumber = serial,
                Description = $"Simulated FieldMaxII #{i} ({serial})",
                Kind = FieldMaxDeviceKind.Simulated,
            });
        }
        return Task.FromResult<IReadOnlyList<FieldMaxDeviceInfo>>(list);
    }
}