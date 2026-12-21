namespace FieldMaxReversed.Transport;

/// <summary>
/// <see cref="IFieldMaxTransport"/> over any <see cref="Stream"/> (a pipe, a socket,
/// a file-backed replay, or a WinUSB stream adapter). Useful for driving the actual
/// USB device without <c>FieldMax2Lib.dll</c>, or for recording/replaying a session.
/// </summary>
public sealed class StreamTransport : IFieldMaxTransport
{
    private readonly Stream _stream;
    private readonly bool _ownsStream;

    public StreamTransport(Stream stream, bool ownsStream = true)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _ownsStream = ownsStream;
    }

    public Stream Stream => _stream;

    public bool IsOpen => _stream.CanRead;

    public string Name => "stream";

    public void Open() { /* caller-managed; nothing to do */ }

    public void Close() { /* leave the stream alive; Dispose owns it */ }

    public void Drain()
    {
        // Best-effort: drop whatever is immediately available without blocking.
        if (_stream.CanRead)
        {
            var scratch = new byte[256];
            try
            {
                while (_stream.Read(scratch, 0, scratch.Length) > 0) { }
            }
            catch { /* non-blocking best effort */ }
        }
    }

    public void Dispose()
    {
        if (_ownsStream) _stream.Dispose();
    }
}