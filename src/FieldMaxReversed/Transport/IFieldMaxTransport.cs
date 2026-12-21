namespace FieldMaxReversed.Transport;

/// <summary>
/// A bidirectional byte-stream transport for the FieldMaxII protocol.
/// </summary>
/// <remarks>
/// On the original device this is the USB WinUSB bulk pair (write pipe = commands,
/// read pipe = replies + binary data packets). Implementations here present it as a
/// single <see cref="Stream"/> so the same protocol layer can run over a
/// <see cref="System.IO.Ports.SerialPort"/>, any <see cref="Stream"/>, or a simulation.
/// </remarks>
public interface IFieldMaxTransport : IDisposable
{
    /// <summary>Bidirectional byte stream: commands out, replies + data packets in.</summary>
    Stream Stream { get; }

    bool IsOpen { get; }

    /// <summary>Human-readable identifier (port name, "simulated", …).</summary>
    string Name { get; }

    void Open();

    void Close();

    /// <summary>
    /// Discard buffered inbound bytes — the managed equivalent of the DLL's
    /// "flush the read pipe to the bottom" (called between <c>dsp</c> and a command
    /// reply so stale data packets don't pollute the reply).
    /// </summary>
    void Drain();
}