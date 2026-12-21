namespace FieldMaxReversed.Devices;

/// <summary>
/// Runs several <see cref="IFieldMaxDeviceSource"/>s and concatenates their results.
/// A source that throws is skipped (detection degrades, never breaks).
/// </summary>
public sealed class CompositeDeviceSource(IEnumerable<IFieldMaxDeviceSource> sources) : IFieldMaxDeviceSource
{
    public async Task<IReadOnlyList<FieldMaxDeviceInfo>> DetectAsync(CancellationToken cancellationToken = default)
    {
        var all = new List<FieldMaxDeviceInfo>();
        foreach (var source in sources ?? Array.Empty<IFieldMaxDeviceSource>())
        {
            try
            {
                var found = await source.DetectAsync(cancellationToken).ConfigureAwait(false);
                all.AddRange(found);
            }
            catch (Exception)
            {
                // a failing source must not break the whole dropdown
            }
        }
        return all;
    }
}