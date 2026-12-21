using System.IO.Ports;

namespace FieldMaxReversed.Transport;

/// <summary>
/// <see cref="IFieldMaxTransport"/> over a <see cref="SerialPort"/>.
/// </summary>
/// <remarks>
/// The FieldMaxII protocol is a text-command + binary-packet byte stream, which maps
/// directly onto a serial connection. Defaults (115200 8N1, DTR/RTS asserted) suit a
/// USB-CDC / serial-enabled FieldMaxII; override the ctor arguments for other links.
/// </remarks>
public sealed class SerialPortTransport(
    string portName,
    int baudRate = 115200,
    int dataBits = 8,
    Parity parity = Parity.None,
    StopBits stopBits = StopBits.One,
    bool dtrEnable = true,
    bool rtsEnable = true,
    int readTimeoutMs = 2000,
    int writeTimeoutMs = 1000) : IFieldMaxTransport
{
    SerialPort port = new(portName, baudRate, parity, dataBits, stopBits)
    {
        DtrEnable = dtrEnable,
        RtsEnable = rtsEnable,
        ReadTimeout = readTimeoutMs,
        WriteTimeout = writeTimeoutMs,
        NewLine = "\r\n",
    };
    bool disposed;

    /// <summary>The underlying serial stream.</summary>
    public Stream Stream => port.BaseStream;

    public bool IsOpen => port is { IsOpen: true };

    public string Name => port.PortName;

    public void Open()
    {
        if (!port.IsOpen) port.Open();
    }

    public void Close()
    {
        if (port.IsOpen) port.Close();
    }

    public void Drain() => port.DiscardInBuffer();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        port.Dispose();
    }
}