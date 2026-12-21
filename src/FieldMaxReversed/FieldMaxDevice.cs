using System.Text;
using FieldMaxReversed.Protocol;
using FieldMaxReversed.Transport;

namespace FieldMaxReversed;

/// <summary>
/// High-level FieldMaxII controller over an <see cref="IFieldMaxTransport"/> — the
/// managed reimplementation of the FieldMax2Lib.dll device API
/// (cf. FieldMaxII-API.ai-gen.md §5.5 / §7.5).
/// </summary>
/// <remarks>
/// Lifecycle mirrors the reversed protocol: open → <c>PWR1</c> (verify "1") →
/// <c>Sync</c> (dsp→dst) → read data packets → <c>dsp</c> → close. Commands are
/// CR/LF-terminated text; measurements are 8-byte binary packets decoded by
/// <see cref="FieldMaxPacketCodec"/>. Queries that run while streaming go through
/// <see cref="QueryAsync"/> (dsp → drain → command → reply → dst) so stale packets
/// don't pollute the reply.
/// </remarks>
public sealed class FieldMaxDevice(IFieldMaxTransport transport) : IDisposable
{
    Stream? meterStream;

    /// <summary>
    /// The transport stream, captured lazily: WinUSB's stream only exists after
    /// <see cref="IFieldMaxTransport.Open"/>, so the constructor must not touch it.
    /// </summary>
    Stream MeterStream => meterStream ??= transport.Stream;
    static readonly Encoding Ascii = Encoding.ASCII;
    bool disposed;

    public bool IsConnected => transport.IsOpen;
    public string TransportName => transport.Name;

    /// <summary>Command-reply timeout (§4.5: PackagedSendReply waits 10×50 ms ≈ 500 ms).</summary>
    public TimeSpan ReplyTimeout { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Data-packet read timeout (the C# wrapper's GetData uses ~2 s).</summary>
    public TimeSpan DataTimeout { get; set; } = TimeSpan.FromSeconds(2);

    // ============================ Lifecycle ============================

    /// <summary>Open, power on (verify "1"), and enter streaming. Mirrors the connection manager's Connect.</summary>
    public async Task ConnectAsync(CancellationToken ct = default)
    {
        if (!transport.IsOpen) transport.Open();

        var reply = await RequestAsync(FieldMaxCommands.Pwr1, ct).ConfigureAwait(false);
        if (!reply.TrimStart().StartsWith('1'))
            throw new FieldMaxException($"Expected '1' from PWR1, got '{reply.Trim()}'.");

        await SyncAsync(ct).ConfigureAwait(false);
    }

    public async Task DisconnectAsync(CancellationToken ct = default)
    {
        if (!transport.IsOpen) return;
        try { await SendCommandAsync(FieldMaxCommands.Dsp, ct).ConfigureAwait(false); }
        catch (Exception) { /* best effort */ }
        transport.Close();
    }

    /// <summary>dsp → dst: stop then restart streaming (fm2LibSync, minus the optional flush).</summary>
    public async Task SyncAsync(CancellationToken ct = default)
    {
        await SendCommandAsync(FieldMaxCommands.Dsp, ct).ConfigureAwait(false);
        await SendCommandAsync(FieldMaxCommands.Dst, ct).ConfigureAwait(false);
    }

    // ============================ Commands ============================

    /// <summary>Send a text command with CR/LF appended (fm2LibSendCommand).</summary>
    public async Task SendCommandAsync(string command, CancellationToken ct = default)
    {
        var bytes = Ascii.GetBytes(command + "\r\n");
        await MeterStream.WriteAsync(bytes, 0, bytes.Length, ct).ConfigureAwait(false);
        await MeterStream.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Read one CR/LF-terminated reply line.</summary>
    public async Task<string> ReadReplyAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        var sb = new StringBuilder();
        var one = new byte[1];
        try
        {
            while (true)
            {
                int n = await MeterStream.ReadAsync(one, 0, 1, cts.Token).ConfigureAwait(false);
                if (n == 0) break;                 // stream closed

                byte b = one[0];
                if ((b & FieldMaxPacketCodec.HeaderBit) != 0)
                {
                    // A streamed data packet leaked into the reply window — consume the
                    // remaining 7 bytes so the ASCII reply stays clean. (WinUSB has no
                    // input-buffer discard, so this is where packets get demuxed out.)
                    bool eof = false;
                    for (int k = 1; k < FieldMaxPacketCodec.WireSize; k++)
                    {
                        if (await MeterStream.ReadAsync(one, 0, 1, cts.Token).ConfigureAwait(false) == 0) { eof = true; break; }
                    }
                    if (eof) break;
                    continue;
                }

                char c = (char)b;
                if (c == '\n') break;
                if (c != '\r') sb.Append(c);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new FieldMaxTimeoutException($"No reply within {timeout}. Partial: '{sb}'.");
        }
        return sb.ToString();
    }

    /// <summary>Send a command and read its reply (fm2LibPackagedSendReply).</summary>
    public Task<string> RequestAsync(string command, CancellationToken ct = default)
        => RequestAsync(command, ReplyTimeout, ct);

    public async Task<string> RequestAsync(string command, TimeSpan timeout, CancellationToken ct = default)
    {
        await SendCommandAsync(command, ct).ConfigureAwait(false);
        return await ReadReplyAsync(timeout, ct).ConfigureAwait(false);
    }

    /// <summary>dsp → drain → command → reply → dst. Use while streaming so stale packets don't pollute the reply.</summary>
    public async Task<string> QueryAsync(string command, CancellationToken ct = default)
    {
        await SendCommandAsync(FieldMaxCommands.Dsp, ct).ConfigureAwait(false);
        transport.Drain();
        await SendCommandAsync(command, ct).ConfigureAwait(false);
        var reply = await ReadReplyAsync(ReplyTimeout, ct).ConfigureAwait(false);
        await SendCommandAsync(FieldMaxCommands.Dst, ct).ConfigureAwait(false);
        return reply;
    }

    // ============================ Data ============================

    /// <summary>Read + decode one 8-byte data packet.</summary>
    public async Task<DataPacket> ReadPacketAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        var wire = new byte[FieldMaxPacketCodec.WireSize];
        int filled = 0;
        try
        {
            while (filled < wire.Length)
            {
                int n = await MeterStream.ReadAsync(wire, filled, wire.Length - filled, cts.Token).ConfigureAwait(false);
                if (n == 0) throw new FieldMaxTimeoutException($"Stream closed mid-packet ({filled}/{wire.Length} bytes).");
                filled += n;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new FieldMaxTimeoutException($"Packet read timed out after {filled}/{wire.Length} bytes.");
        }
        if (!FieldMaxPacketCodec.TryDecode(wire, out var packet))
            throw new FieldMaxParseException("Invalid data packet (bad header bit or checksum).");
        return packet;
    }

    public Task<DataPacket> ReadMeasurementAsync(CancellationToken ct = default)
        => ReadPacketAsync(DataTimeout, ct);

    /// <summary>Read the next measurement as a power value (NaN when the packet is a marker).</summary>
    public async Task<double> GetPowerAsync(CancellationToken ct = default)
    {
        var p = await ReadMeasurementAsync(ct).ConfigureAwait(false);
        return p.IsMarker ? double.NaN : p.Value;
    }

    // ============================ State / settings ============================

    /// <summary>Read the 32-field instrument state via dmp.</summary>
    public async Task<InstrumentState?> GetStateAsync(CancellationToken ct = default)
    {
        var reply = await QueryAsync(FieldMaxCommands.Dmp, ct).ConfigureAwait(false);
        return DmpParser.Parse(reply);
    }

    public Task SetMeterOnAsync(bool on, CancellationToken ct = default)
        => SendCommandAsync(on ? FieldMaxCommands.PwrOn : FieldMaxCommands.PwrOff, ct);

    public async Task SetWaveLengthAsync(int nm, CancellationToken ct = default)
    {
        var reply = await QueryAsync(FieldMaxCommands.WaveLength(nm), ct).ConfigureAwait(false);
        var first = reply.Split(',')[0].Trim();
        if (!int.TryParse(first, out var got) || got != nm)
            throw new FieldMaxParseException($"WOO{nm} reply mismatch: '{reply}'.");
    }

    public async Task<int> GetWaveLengthAsync(CancellationToken ct = default)
    {
        var reply = await QueryAsync(FieldMaxCommands.Woo, ct).ConfigureAwait(false);
        var first = reply.Split(',')[0].Trim();
        return int.TryParse(first, out var v) ? v : 0;
    }

    /// <summary>Zero cycle: send "zer"; true when the meter replies "OK".</summary>
    public async Task<bool> ZeroAsync(CancellationToken ct = default)
    {
        var reply = await QueryAsync(FieldMaxCommands.Zer, ct).ConfigureAwait(false);
        return reply.Trim().Equals("OK", StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        transport.Dispose();
    }
}