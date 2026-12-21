namespace FieldMaxReversed;

/// <summary>Base for all FieldMaxReversed errors.</summary>
public class FieldMaxException : Exception
{
    public FieldMaxException(string message) : base(message) { }
    public FieldMaxException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>A read/reply did not complete within its timeout (cf. FieldMaxII-API.ai-gen.md §4.5).</summary>
public sealed class FieldMaxTimeoutException : FieldMaxException
{
    public FieldMaxTimeoutException(string message) : base(message) { }
}

/// <summary>A reply or data packet could not be parsed (bad checksum, truncated dmp, marker mismatch).</summary>
public sealed class FieldMaxParseException : FieldMaxException
{
    public FieldMaxParseException(string message) : base(message) { }
}

/// <summary>An operation requiring an open connection was attempted while disconnected.</summary>
public sealed class FieldMaxNotConnectedException : FieldMaxException
{
    public FieldMaxNotConnectedException(string message) : base(message) { }
}