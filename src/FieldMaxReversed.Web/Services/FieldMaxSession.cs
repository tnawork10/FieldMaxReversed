using FieldMaxReversed.Devices;
using FieldMaxReversed.Protocol;

namespace FieldMaxReversed.Web.Services;

/// <summary>
/// The web app's shared FieldMaxII session: detects devices, owns the single connected
/// <see cref="FieldMaxDevice"/>, and caches the latest instrument state / reading.
/// All operations are serialized through a semaphore (single-user dev tool).
/// </summary>
public sealed class FieldMaxSession(IEnumerable<IFieldMaxDeviceSource> sources, ILogger<FieldMaxSession> logger)
{
    readonly IFieldMaxDeviceSource devices = new CompositeDeviceSource(sources);
    readonly SemaphoreSlim gate = new(1, 1);

    FieldMaxDevice? device;
    FieldMaxDeviceInfo? current;
    InstrumentState? state;
    DataPacket? lastReading;
    string? lastError;

    public bool IsConnected => device?.IsConnected == true;
    public FieldMaxDeviceInfo? Current => current;
    public InstrumentState? State => state;
    public DataPacket? LastReading => lastReading;
    public string? LastError => lastError;

    // --- background power polling ---
    TimeSpan pollingPeriod = TimeSpan.FromMilliseconds(500);
    bool isPolling;
    DateTime lastReadingUtc;
    CancellationTokenSource? pollCts;
    Task? pollTask;

    public bool IsPolling => isPolling;
    public TimeSpan PollingPeriod => pollingPeriod;
    public DateTime LastReadingUtc => lastReadingUtc;

    public Task<IReadOnlyList<FieldMaxDeviceInfo>> DetectAsync(CancellationToken ct = default)
        => devices.DetectAsync(ct);

    public async Task<(bool Ok, string Message)> ConnectAsync(string deviceId, CancellationToken ct = default)
    {
        logger.LogInformation(nameof(ConnectAsync));

        await gate.WaitAsync(ct);
        try
        {
            await DisconnectCoreAsync(CancellationToken.None);

            var found = await devices.DetectAsync(ct);
            var info = found.FirstOrDefault(d => d.Id == deviceId)
                       ?? throw new FieldMaxException($"Device '{deviceId}' was not found.");

            current = info;
            var transport = FieldMaxTransportFactory.Create(info);
            device = new FieldMaxDevice(transport);

            await device.ConnectAsync(ct);
            state = await device.GetStateAsync(ct);
            lastReading = null;
            lastError = null;
            return (true, $"Connected to {info.Description}.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, ex.Message);
            lastError = ex.Message;
            try { device?.Dispose(); } catch { /* ignore */ }
            device = null;
            current = null;
            return (false, ex.Message);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> DisconnectAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            await DisconnectCoreAsync(ct);
            return (true, "Disconnected.");
        }
        finally
        {
            gate.Release();
        }
    }

    async Task DisconnectCoreAsync(CancellationToken ct)
    {
        if (isPolling) await StopPollingAsync();

        if (device is not null)
        {
            try { await device.DisconnectAsync(ct); } catch { /* best effort */ }
            try { device.Dispose(); } catch { /* ignore */ }
        }
        device = null;
        current = null;
        state = null;
        lastReading = null;
    }

    public async Task<(bool Ok, string Message, DataPacket? Reading)> ReadAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (device is null) return (false, "Not connected.", null);

            var packet = await device.ReadMeasurementAsync(ct);
            lastReading = packet;
            string message = packet.IsMarker
                ? $"Marker packet: {packet}"
                : $"Reading: {packet.Value:R}{(packet.Period != 0 ? $" (period {packet.Period})" : "")}";
            return (true, message, packet);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, lastReading);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> ZeroAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (device is null) return (false, "Not connected.");

            bool ok = await device.ZeroAsync(ct);
            try { state = await device.GetStateAsync(ct); } catch { /* state refresh is best effort */ }
            return (ok, ok ? "Zero cycle completed (OK)." : "Zero cycle did not confirm (no OK reply).");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, ex.Message);
            return (false, ex.Message);
        }
        finally
        {
            gate.Release();
        }
    }

    // ============================ Wavelength ============================

    /// <summary>Set the meter wavelength (WOO&lt;nm&gt;); the device verifies the echo, then the cached state is refreshed.</summary>
    public async Task<(bool Ok, string Message, int Wavelength)> SetWaveLengthAsync(int nm, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (device is null) return (false, "Not connected.", nm);

            await device.SetWaveLengthAsync(nm, ct);
            try { state = await device.GetStateAsync(ct); } catch { /* state refresh is best effort */ }
            logger.LogInformation("Wavelength set to {Nm} nm.", nm);
            return (true, $"Wavelength set to {nm} nm.", nm);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, ex.Message);
            return (false, ex.Message, nm);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Read the current wavelength (bare WOO query).</summary>
    public async Task<(bool Ok, string Message, int Wavelength)> ReadWaveLengthAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (device is null) return (false, "Not connected.", 0);

            int nm = await device.GetWaveLengthAsync(ct);
            return (true, $"Current wavelength: {nm} nm.", nm);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, ex.Message);
            return (false, ex.Message, 0);
        }
        finally
        {
            gate.Release();
        }
    }

    // ============================ Polling ============================

    /// <summary>Start/stop background power polling at <paramref name="period"/>.</summary>
    public async Task<(bool Ok, string Message)> SetPollingAsync(bool enabled, TimeSpan? period, CancellationToken ct = default)
    {
        if (period is { } p && p > TimeSpan.Zero)
            pollingPeriod = p;

        if (!enabled)
        {
            if (!isPolling) return (true, "Not polling.");
            await StopPollingAsync();
            return (true, "Polling stopped.");
        }

        if (device is null) return (false, "Not connected — connect a device first.");
        if (isPolling) return (true, $"Already polling every {pollingPeriod.TotalMilliseconds:0} ms.");

        isPolling = true;
        pollCts = new CancellationTokenSource();
        pollTask = Task.Run(() => PollLoopAsync(pollCts.Token));
        logger.LogInformation("Power polling started every {Period} ms.", pollingPeriod.TotalMilliseconds);
        return (true, $"Polling power every {pollingPeriod.TotalMilliseconds:0} ms.");
    }

    async Task StopPollingAsync()
    {
        isPolling = false;
        var cts = pollCts;
        var task = pollTask;
        pollCts = null;
        pollTask = null;
        if (cts is not null) cts.Cancel();
        if (task is not null)
        {
            try { await task; }
            catch (OperationCanceledException) { /* expected on stop */ }
            catch (Exception ex) { logger.LogDebug(ex, "Poll loop ended with an error."); }
        }
    }

    async Task PollLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await gate.WaitAsync(ct);
                try
                {
                    if (device is not null)
                    {
                        lastReading = await device.ReadMeasurementAsync(ct);
                        lastReadingUtc = DateTime.UtcNow;
                    }
                }
                finally
                {
                    gate.Release();
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;   // transient read error — keep polling
                logger.LogDebug(ex, "Poll read failed.");
            }

            try
            {
                await Task.Delay(pollingPeriod, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}