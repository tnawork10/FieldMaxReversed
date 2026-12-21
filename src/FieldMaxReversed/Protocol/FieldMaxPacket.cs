using System.Buffers.Binary;

namespace FieldMaxReversed.Protocol;

/// <summary>
/// A decoded FieldMaxII measurement packet.
/// </summary>
/// <remarks>
/// Wire form is 8 bytes: header + 6 payload bytes + checksum. The decoded form is
/// 6 bytes <c>{ float Value (4) ; ushort Period (2) }</c>. <see cref="Period"/> is
/// widened to <see cref="int"/> here to match the native
/// <c>DataPacketType { float measure; VB_LONG period }</c> used by the C# wrapper.
/// Reverse-engineered from <c>FieldMax2Lib.cpp</c> (decode, cpp:1153) and
/// <c>FieldMaxII-API.ai-gen.md</c> §4.2 / §5.2.
/// </remarks>
public readonly struct DataPacket
{
    /// <summary>Overrange ("OL").</summary>
    public const int PSNAN = 0x7F800001;
    /// <summary>Data was dropped.</summary>
    public const int PQNAN = 0x7FC00000;
    /// <summary>Attention signal.</summary>
    public const int NSNAN = unchecked((int)0xFF800001);
    /// <summary>Reserved.</summary>
    public const int NQNAN = unchecked((int)0xFFC00000);

    /// <summary>Measured value (power/energy in the meter's units).</summary>
    public float Value { get; }
    /// <summary>Period (for energy / frequency measurements); carried as a WORD on the wire.</summary>
    public int Period { get; }
    /// <summary>Header attention bit (PACKET_ATTENTION_BIT, 0x40).</summary>
    public bool Attention { get; }

    public DataPacket(float value, int period = 0, bool attention = false)
    {
        Value = value;
        Period = period;
        Attention = attention;
    }

    /// <summary>Raw 32-bit pattern of <see cref="Value"/> (for marker comparison).</summary>
    public int RawMeasure => BitConverter.SingleToInt32Bits(Value);

    public bool IsOverrange => RawMeasure == PSNAN;
    public bool IsDropped => RawMeasure == PQNAN;
    public bool IsAttentionMarker => RawMeasure == NSNAN || Attention;
    /// <summary>True when the packet carries a special marker rather than a measurement.</summary>
    public bool IsMarker => IsOverrange || IsDropped || IsAttentionMarker;

    public override string ToString() =>
        IsOverrange ? "OL"
        : IsDropped ? "<dropped>"
        : IsAttentionMarker ? "<attention>"
        : Period != 0 ? $"{Value} / {Period}"
        : Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Codec for the 8-byte on-the-wire FieldMaxII data packet.
/// </summary>
/// <remarks>
/// Port of <c>decode</c> (FieldMax2Lib.cpp:1153) and the mirror of the streaming
/// encode side (<c>addPacketToStream</c>). Layout:
/// <list type="bullet">
/// <item><c>b[0]</c> header — bit7 (0x80) data-packet flag, bit6 (0x40) attention,
/// bits5..0 carry the MSB of each of the six payload bytes (payload[i] MSB → header bit 5-i).</item>
/// <item><c>b[1..6]</c> payload — low 7 bits of each decoded byte.</item>
/// <item><c>b[7]</c> checksum — <c>(sum(b[0..6])) &amp; 0x7F</c>.</item>
/// </list>
/// Multi-byte fields are little-endian (x86/ARM); <see cref="Encode(DataPacket)"/>/<see cref="TryDecode"/>
/// are exact round-trips over the six payload bytes plus the attention flag.
/// </remarks>
public static class FieldMaxPacketCodec
{
    public const int WireSize = 8;
    public const byte HeaderBit = 0x80;     // PACKET_HEADER_BIT
    public const byte AttentionBit = 0x40;   // PACKET_ATTENTION_BIT
    public const byte ChecksumMask = 0x7F;

    /// <summary><c>(sum(b[0..6])) &amp; 0x7F</c>.</summary>
    public static int Checksum(ReadOnlySpan<byte> wire)
    {
        int sum = 0;
        for (int i = 0; i < WireSize - 1; i++) sum += wire[i];
        return sum & ChecksumMask;
    }

    /// <summary>Decode an 8-byte wire packet. Returns false on a bad header bit or checksum.</summary>
    public static bool TryDecode(ReadOnlySpan<byte> wire, out DataPacket packet)
    {
        packet = default;
        if (wire.Length < WireSize) return false;
        if ((wire[0] & HeaderBit) == 0) return false;                 // header bit must be set

        int sum = 0;
        for (int i = 0; i < WireSize - 1; i++) sum += wire[i];
        if (wire[WireSize - 1] != (byte)(sum & ChecksumMask)) return false;

        // Restore the six payload bytes: each MSB lives in header bit (5 - i).
        Span<byte> decoded = stackalloc byte[6];
        byte mask = 0x20; // MSB >> 2
        for (int i = 0; i < 6; i++)
        {
            byte b = wire[1 + i];
            if ((wire[0] & mask) != 0) b |= 0x80;
            decoded[i] = b;
            mask >>= 1;
        }

        float value = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(decoded));
        ushort period = (ushort)(decoded[4] | (decoded[5] << 8));
        bool attention = (wire[0] & AttentionBit) != 0;
        packet = new DataPacket(value, period, attention);
        return true;
    }

    /// <summary>Encode a packet into an 8-byte wire buffer.</summary>
    public static void Encode(DataPacket packet, Span<byte> wire)
    {
        if (wire.Length < WireSize) throw new ArgumentException($"wire needs >= {WireSize} bytes", nameof(wire));

        Span<byte> decoded = stackalloc byte[6];
        BinaryPrimitives.WriteInt32LittleEndian(decoded, BitConverter.SingleToInt32Bits(packet.Value));
        ushort period = unchecked((ushort)packet.Period);
        decoded[4] = (byte)(period & 0xFF);
        decoded[5] = (byte)(period >> 8);

        byte header = HeaderBit;
        if (packet.Attention) header |= AttentionBit;
        for (int i = 0; i < 6; i++)
            if ((decoded[i] & 0x80) != 0) header |= (byte)(1 << (5 - i));

        wire[0] = header;
        for (int i = 0; i < 6; i++) wire[1 + i] = (byte)(decoded[i] & 0x7F);
        wire[WireSize - 1] = (byte)Checksum(wire);
    }

    /// <summary>Encode a packet into a fresh 8-byte array.</summary>
    public static byte[] Encode(DataPacket packet)
    {
        var wire = new byte[WireSize];
        Encode(packet, wire);
        return wire;
    }
}