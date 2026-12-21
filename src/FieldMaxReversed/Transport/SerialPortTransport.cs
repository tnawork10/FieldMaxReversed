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
public sealed class SerialPortTransport : IFieldMaxTransport
{
    private readonly SerialPort _port;
    private bool _disposed;

    public SerialPortTransport(
        string portName,
        int baudRate = 115200,
        int dataBits = 8,
        Parity parity = Parity.None,
        StopBits stopBits = StopBits.One,
        bool dtrEnable = true,
        bool rtsEnable = true,
        int readTimeoutMs = 2000,
        int writeTimeoutMs = 1000)
    {
        _port = new SerialPort(portName, baudRate, parity, dataBits, stopBits)
        {
            DtrEnable = dtrEnable,
            RtsEnable = rtsEnable,
            ReadTimeout = readTimeoutMs,
            WriteTimeout = writeTimeoutMs,
            NewLine = "\r\n",
        };
    }

    /// <summary>The underlying serial stream.</summary>
    public Stream Stream => _port.BaseStream;

    public bool IsOpen => _port is { IsOpen: true };

    public string Name => _port.PortName;

    public void Open()
    {
        if (!_port.IsOpen) _port.Open();
    }

    public void Close()
    {
        if (_port.IsOpen) _port.Close();
    }

    public void Drain() => _port.DiscardInBuffer();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _port.Dispose();
    }
}