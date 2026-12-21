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
/// <c>&lt;set&gt;,&lt;min&gt;,&lt;max&gt;</c>. <c>dst</c> queues a burst of data packets.
/// </remarks>
public sealed class SimulatedFieldMaxMeter : IFieldMaxTransport
{
    readonly SimulatedMeterStream _stream;
    int _wavelength = 1064;
    bool _disposed;

    public SimulatedFieldMaxMeter(string serialNumber = "FM2-SIM-0001")
    {
        SerialNumber = serialNumber;
        _stream = new SimulatedMeterStream(this);
    }

    public string SerialNumber { get; }

    public Stream Stream => _stream;
    public bool IsOpen => _stream.Opened;
    public string Name => "simulated";

    public void Open() => _stream.Opened = true;
    public void Close() => _stream.Opened = false;
    public void Drain() => _stream.Drain();

    /// <summary>Queue <paramref name="count"/> encoded data packets (simulated streaming).</summary>
    public void EmitDataPackets(int count, float startValue = 1.0f, float step = 0.05f)
        => _stream.EmitPackets(count, startValue, step);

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

        // Internal streaming control — no reply; dst starts a burst of packets.
        if (cmd.Equals("dsp", StringComparison.OrdinalIgnoreCase)) return null;
        if (cmd.Equals("dst", StringComparison.OrdinalIgnoreCase)) { EmitDataPackets(8); return null; }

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
            if (int.TryParse(arg, out var nm)) { _wavelength = nm; return $"{nm},190,11000\r\n"; }
            return $"{_wavelength},190,11000\r\n";   // bare query -> last set / default
        }

        if (cmd.StartsWith("RNG", StringComparison.OrdinalIgnoreCase))
            return "0.03,0.003,30\r\n";

        // Generic Meter-Settings query (BKL/AUT/SMM/… sent bare) — echo a plausible value.
        return "1\r\n";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stream.Dispose();
    }
}

/// <summary>
/// The simulator's byte stream. The device writes command bytes here (dispatched on
/// CR/LF); replies and data packets are queued for the device to read. Reads poll
/// (yielding to the cancellation token) so device-side timeouts work.
/// </summary>
sealed class SimulatedMeterStream : Stream
{
    readonly SimulatedFieldMaxMeter _meter;
    readonly Queue<byte> _out = new();
    readonly List<byte> _cmd = new();
    readonly object _gate = new();
    bool _disposed;

    internal SimulatedMeterStream(SimulatedFieldMaxMeter meter) => _meter = meter;

    internal bool Opened { get; set; }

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
                if (_cmd.Count > 0)
                {
                    var line = Encoding.ASCII.GetString(_cmd.ToArray());
                    _cmd.Clear();
                    var resp = _meter.HandleCommand(line);
                    if (resp != null) Enqueue(Encoding.ASCII.GetBytes(resp));
                }
            }
            else _cmd.Add(b);
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        lock (_gate)
        {
            while (_out.Count == 0)
            {
                if (!Opened || _disposed) return 0;
                Monitor.Wait(_gate, 200);
            }
            int n = Math.Min(count, _out.Count);
            for (int i = 0; i < n; i++) buffer[offset + i] = _out.Dequeue();
            return n;
        }
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        while (true)
        {
            int n;
            lock (_gate)
            {
                if (_out.Count > 0)
                {
                    n = Math.Min(count, _out.Count);
                    for (int i = 0; i < n; i++) buffer[offset + i] = _out.Dequeue();
                    return n;
                }
                if (!Opened || _disposed) return 0;
            }
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
        }
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        while (true)
        {
            int n;
            lock (_gate)
            {
                if (_out.Count > 0)
                {
                    n = Math.Min(buffer.Length, _out.Count);
                    for (int i = 0; i < n; i++) buffer.Span[i] = _out.Dequeue();
                    return n;
                }
                if (!Opened || _disposed) return 0;
            }
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
        }
    }

    void Enqueue(byte[] bytes)
    {
        lock (_gate)
        {
            foreach (var b in bytes) _out.Enqueue(b);
            Monitor.PulseAll(_gate);
        }
    }

    internal void Drain()
    {
        lock (_gate) _out.Clear();
    }

    internal void EmitPackets(int count, float startValue, float step)
    {
        lock (_gate)
        {
            for (int i = 0; i < count; i++)
            {
                var p = new DataPacket(startValue + i * step);
                foreach (var b in FieldMaxPacketCodec.Encode(p)) _out.Enqueue(b);
            }
            Monitor.PulseAll(_gate);
        }
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            _disposed = true;
            lock (_gate) Monitor.PulseAll(_gate);
        }
        base.Dispose(disposing);
    }
}