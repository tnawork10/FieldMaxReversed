using FieldMaxReversed.Protocol;
using FieldMaxReversed.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace FieldMaxReversed.Web.Controllers;

/// <summary>JSON API the frontend talks to (dropdown, connect, status, read, zero).</summary>
[Route("api/fieldmax")]
public class FieldApiController(FieldMaxSession session) : Controller
{

    public record ConnectRequest(string DeviceId);
    public record PollingRequest(bool Enabled, int? PeriodMs);
    public record WavelengthRequest(int Nm);

    [HttpGet("devices")]
    public async Task<IActionResult> Devices(CancellationToken ct)
    {
        var devices = await session.DetectAsync(ct);
        return Json(devices.Select(d => new
        {
            id = d.Id,
            serial = d.SerialNumber,
            description = d.Description,
            kind = d.Kind.ToString(),
        }));
    }

    [HttpPost("connect")]
    public async Task<IActionResult> Connect([FromBody] ConnectRequest request, CancellationToken ct)
    {
        var (ok, message) = await session.ConnectAsync(request.DeviceId, ct);
        return Json(new { ok, message });
    }

    [HttpPost("disconnect")]
    public async Task<IActionResult> Disconnect(CancellationToken ct)
    {
        var (ok, message) = await session.DisconnectAsync(ct);
        return Json(new { ok, message });
    }

    [HttpGet("status")]
    public IActionResult Status()
    {
        var s = session.State;
        var r = session.LastReading;

        return Json(new
        {
            connected = session.IsConnected,
            device = session.Current?.Description,
            error = session.LastError,
            isPolling = session.IsPolling,
            pollingPeriodMs = (int)session.PollingPeriod.TotalMilliseconds,
            lastReadingUtc = session.LastReadingUtc,
            state = s is null ? null : new
            {
                meterType = s.MeterTypeRaw,
                probe = s.ProbeType.ToString(),
                probeCode = s.ProbeCode,
                wavelength = s.Wavelength,
                minWavelength = s.MinWavelength,
                maxWavelength = s.MaxWavelength,
                measurementMode = s.MeasurementModeRaw,
                range = s.Range,
                minRange = s.MinRange,
                maxRange = s.MaxRange,
                powerState = s.PowerState,
                autoRanging = s.AutoRangingEnabled,
                averaging = s.AverageModeEnabled,
                lastFault = s.LastFault,
            },
            lastReading = r.HasValue ? new
            {
                value = r.Value.Value,
                period = r.Value.Period,
                marker = r.Value.IsMarker,
                overrange = r.Value.IsOverrange,
                dropped = r.Value.IsDropped,
                attention = r.Value.IsAttentionMarker,
                raw = $"0x{r.Value.RawMeasure:X8}",
            } : null,
        });
    }

    [HttpPost("read")]
    public async Task<IActionResult> Read(CancellationToken ct)
    {
        var (ok, message, reading) = await session.ReadAsync(ct);
        return Json(new
        {
            ok,
            message,
            reading = reading.HasValue ? new
            {
                value = reading.Value.Value,
                period = reading.Value.Period,
                marker = reading.Value.IsMarker,
                raw = $"0x{reading.Value.RawMeasure:X8}",
            } : null,
        });
    }

    [HttpPost("zero")]
    public async Task<IActionResult> Zero(CancellationToken ct)
    {
        var (ok, message) = await session.ZeroAsync(ct);
        return Json(new { ok, message });
    }

    /// <summary>Set the meter wavelength (nm) via WOO&lt;nm&gt;.</summary>
    [HttpPost("set-wavelength")]
    public async Task<IActionResult> SetWaveLength([FromBody] WavelengthRequest request, CancellationToken ct)
    {
        var (ok, message, wavelength) = await session.SetWaveLengthAsync(request.Nm, ct);
        return Json(new { ok, message, wavelength });
    }

    /// <summary>Read the current wavelength (nm) via a bare WOO query.</summary>
    [HttpGet("read-wavelength")]
    public async Task<IActionResult> ReadWaveLength(CancellationToken ct)
    {
        var (ok, message, wavelength) = await session.ReadWaveLengthAsync(ct);
        return Json(new { ok, message, wavelength });
    }

    /// <summary>Start/stop background power polling at the given period (ms).</summary>
    [HttpPost("polling")]
    public async Task<IActionResult> Polling([FromBody] PollingRequest request, CancellationToken ct)
    {
        TimeSpan? period = request.PeriodMs is int ms && ms > 0 ? TimeSpan.FromMilliseconds(ms) : null;
        var (ok, message) = await session.SetPollingAsync(request.Enabled, period, ct);
        return Json(new
        {
            ok,
            message,
            isPolling = session.IsPolling,
            periodMs = (int)session.PollingPeriod.TotalMilliseconds,
        });
    }

    /// <summary>Lightweight latest-reading snapshot for the polling refresh.</summary>
    [HttpGet("reading")]
    public IActionResult Reading()
    {
        var r = session.LastReading;
        return Json(new
        {
            reading = r.HasValue ? new
            {
                value = r.Value.Value,
                period = r.Value.Period,
                marker = r.Value.IsMarker,
                overrange = r.Value.IsOverrange,
                dropped = r.Value.IsDropped,
                attention = r.Value.IsAttentionMarker,
                raw = $"0x{r.Value.RawMeasure:X8}",
            } : null,
            readingUtc = session.LastReadingUtc,
            isPolling = session.IsPolling,
            periodMs = (int)session.PollingPeriod.TotalMilliseconds,
        });
    }
}