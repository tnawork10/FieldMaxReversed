using System.Text;
using FieldMaxReversed.Protocol;

namespace FieldMaxReversed.Transport;

/// <summary>
/// An in-process simulation of a FieldMaxII meter. It speaks the remote-command
/// protocol (text commands + replies, binary data packets) over a <see cref="Stream"/>,
/// so the driver, demo and tests run without hardware.
/// </summary>
/// <remarks>
/// Command handling mirrors the reversed protocol: <c>dsp</c>/<c>dst</c> control
/// streaming, <c>pwr1</c> replies "1", <c>dmp</c> returns the 32-field state dump
/// terminated by <c>+++</c>, <c>zer</c> replies "OK", <c>WOO…</c>/<c>RNG…</c> reply
/// <c>&lt;set&gt;,&lt;min&gt;,&lt;max&gt;</c>. <c>dst</c> arms continuous packet generation.
/// </remarks>
public sealed class SimulatedFieldMaxMeter(string serialNumber = "FM2-SIM-0001") : IFieldMaxTransport
{
    SimulatedMeterStream? stream;
    int wavelength = 1064;
    bool disposed;

    public string SerialNumber { get; } = serialNumber;

    /// <summary>The simulator's byte stream. Created on first use — a primary-constructor
    /// class cannot reference <c>this</c> from a field initializer, and the stream needs
    /// the meter back-reference to dispatch commands.</summary>
    SimulatedMeterStream MeterStream => stream ??= new SimulatedMeterStream(this);

    public Stream Stream => MeterStream;
    public bool IsOpen => stream?.Opened == true;
    public string Name => "simulated";

    public void Open() => MeterStream.Opened = true;
    public void Close() => MeterStream.Opened = false;
    public void Drain() => MeterStream.Drain();

    /// <summary>Queue <paramref name="count"/> encoded data packets (simulated streaming).</summary>
    public void EmitDataPackets(int count, float startValue = 1.0f, float step = 0.05f)
        => MeterStream.EmitPackets(count, startValue, step);

    /// <summary>The 32-field dmp state dump the simulator returns (overridable).</summary>
    public string StateDump { get; set; } = DefaultDump;

    /// <summary>Probe 4 (thermopile), meter TO, wavelength 1064 nm, power on, etc.</summary>
    public const string DefaultDump =
        "4,TO,0,OFF,A,10,100,1064,190,11000," +  // fields 0..9
        "0,2.5,0,10,100,0,1.0,10,W,1," +          // fields 10..19
        "0.03,0.003,30,1,1,1,1,2," +              // fields 20..27
        "1,1,0,0";                                // fields 28..31

    /// <summary>Dispatch one command line; returns the reply (or null for no reply).</summary>
    internal string? HandleCommand(string line)
    {
        var cmd = line.Trim();
        if (cmd.Length == 0) return null;

        // Internal streaming control — no reply. dst arms continuous packet generation,
        // dsp disarms it (the device re-sends dst after every query).
        if (cmd.Equals("dsp", StringComparison.OrdinalIgnoreCase)) { MeterStream.Streaming = false; return null; }
        if (cmd.Equals("dst", StringComparison.OrdinalIgnoreCase)) { MeterStream.Streaming = true; return null; }

        if (cmd.Equals("pwr1", StringComparison.OrdinalIgnoreCase) ||
            cmd.Equals("pwr", StringComparison.OrdinalIgnoreCase) ||
            cmd.Equals("pwr0", StringComparison.OrdinalIgnoreCase))
            return "1\r\n";

        if (cmd.Equals("zer", StringComparison.OrdinalIgnoreCase))
            return "OK\r\n";

        if (cmd.Equals("dmp", StringComparison.OrdinalIgnoreCase))
            return StateDump + "+++\r\n";

        if (cmd.StartsWith("WOO", StringComparison.OrdinalIgnoreCase))
        {
            var arg = cmd[3..];
            if (int.TryParse(arg, out var nm)) { wavelength = nm; return $"{nm},190,11000\r\n"; }
            return $"{wavelength},190,11000\r\n";   // bare query -> last set / default
        }

        if (cmd.StartsWith("RNG", StringComparison.OrdinalIgnoreCase))
            return "0.03,0.003,30\r\n";

        // Generic Meter-Settings query (BKL/AUT/SMM/… sent bare) — echo a plausible value.
        return "1\r\n";
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        stream?.Dispose();
    }
}

/// <summary>
/// The simulator's byte stream. The device writes command bytes here (dispatched on
/// CR/LF); replies and data packets are queued for the device to read. Reads poll
/// (yielding to the cancellation token) so device-side timeouts work.
/// </summary>
sealed class SimulatedMeterStream(SimulatedFieldMaxMeter meter) : Stream
{
    readonly Queue<byte> pending = new();
    readonly List<byte> cmd = new();
    readonly object gate = new();
    bool disposed;

    internal bool Opened { get; set; }

    /// <summary>When true, every empty read fabricates the next measurement packet (mimics the
    /// real meter's continuous <c>dst</c> streaming) so polling keeps producing values.</summary>
    internal bool Streaming { get; set; }

    int emitCount;
    const float EmitStart = 1.0f, EmitStep = 0.05f;

    /// <summary>Queue the next simulated measurement packet. Caller must hold <c>gate</c>.</summary>
    void GenerateNext()
    {
        var p = new DataPacket(EmitStart + emitCount * EmitStep);
        emitCount++;
        foreach (var b in FieldMaxPacketCodec.Encode(p)) pending.Enqueue(b);
        Monitor.PulseAll(gate);
    }

    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override void Write(byte[] buffer, int offset, int count)
    {
        for (int i = 0; i < count; i++)
        {
            byte b = buffer[offset + i];
            if (b is (byte)'\r' or (byte)'\n')
            {
                if (cmd.Count > 0)
                {
                    var line = Encoding.ASCII.GetString(cmd.ToArray());
                    cmd.Clear();
                    var resp = meter.HandleCommand(line);
                    if (resp != null) Enqueue(Encoding.ASCII.GetBytes(resp));
                }
            }
            else cmd.Add(b);
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        lock (gate)
        {
            while (pending.Count == 0)
            {
                if (!Opened || disposed) return 0;
                if (Streaming) { GenerateNext(); continue; }
                Monitor.Wait(gate, 200);
            }
            int n = Math.Min(count, pending.Count);
            for (int i = 0; i < n; i++) buffer[offset + i] = pending.Dequeue();
            return n;
        }
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        while (true)
        {
            int n;
            lock (gate)
            {
                if (pending.Count > 0)
                {
                    n = Math.Min(count, pending.Count);
                    for (int i = 0; i < n; i++) buffer[offset + i] = pending.Dequeue();
                    return n;
                }
                if (!Opened || disposed) return 0;
                if (Streaming) { GenerateNext(); continue; }
            }
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
        }
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        while (true)
        {
            int n;
            lock (gate)
            {
                if (pending.Count > 0)
                {
                    n = Math.Min(buffer.Length, pending.Count);
                    for (int i = 0; i < n; i++) buffer.Span[i] = pending.Dequeue();
                    return n;
                }
                if (!Opened || disposed) return 0;
                if (Streaming) { GenerateNext(); continue; }
            }
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
        }
    }

    void Enqueue(byte[] bytes)
    {
        lock (gate)
        {
            foreach (var b in bytes) pending.Enqueue(b);
            Monitor.PulseAll(gate);
        }
    }

    internal void Drain()
    {
        // Discard buffered output AND disarm continuous generation, so a following read
        // genuinely sees no data (the device re-arms streaming with dst).
        lock (gate) { pending.Clear(); Streaming = false; }
    }

    internal void EmitPackets(int count, float startValue, float step)
    {
        lock (gate)
        {
            for (int i = 0; i < count; i++)
            {
                var p = new DataPacket(startValue + i * step);
                foreach (var b in FieldMaxPacketCodec.Encode(p)) pending.Enqueue(b);
            }
            Monitor.PulseAll(gate);
        }
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (!disposed)
        {
            disposed = true;
            lock (gate) Monitor.PulseAll(gate);
        }
        base.Dispose(disposing);
    }
}