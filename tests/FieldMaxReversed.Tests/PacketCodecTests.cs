using FieldMaxReversed.Protocol;
using Xunit;

namespace FieldMaxReversed.Tests;

public class PacketCodecTests
{
    [Fact]
    public void KnownVector_DecodesToOne()
    {
        // Hand-computed wire form for DataPacket(1.0f, period 0):
        //   1.0f == 0x3F800000 -> LE payload bytes 00 00 80 3F, period 00 00
        //   header = 0x80 | bit3 (payload[2] MSB) = 0x88
        //   payload on wire (MSB stripped) = 00 00 00 3F 00 00
        //   checksum = (0x88+0x3F) & 0x7F = 0x47
        byte[] wire = { 0x88, 0x00, 0x00, 0x00, 0x3F, 0x00, 0x00, 0x47 };

        Assert.True(FieldMaxPacketCodec.TryDecode(wire, out var packet));
        Assert.Equal(1.0f, packet.Value);
        Assert.Equal(0, packet.Period);
        Assert.False(packet.Attention);
    }

    [Theory]
    [InlineData(0.0f, 0)]
    [InlineData(1.0f, 0)]
    [InlineData(-3.75f, 0)]
    [InlineData(123.456f, 7)]
    [InlineData(0.001f, 65535)]
    [InlineData(float.MaxValue, 1234)]
    [InlineData(float.Epsilon, 1)]
    public void RoundTrip_PreservesValueAndPeriod(float value, int period)
    {
        var original = new DataPacket(value, period);
        var wire = FieldMaxPacketCodec.Encode(original);
        Assert.Equal(FieldMaxPacketCodec.WireSize, wire.Length);

        Assert.True(FieldMaxPacketCodec.TryDecode(wire, out var decoded));
        Assert.Equal(value, decoded.Value);
        Assert.Equal(period & 0xFFFF, decoded.Period);
        Assert.False(decoded.Attention);
    }

    [Fact]
    public void RoundTrip_PreservesAttentionFlag()
    {
        var original = new DataPacket(42.0f, 3, attention: true);
        var wire = FieldMaxPacketCodec.Encode(original);
        Assert.True((wire[0] & FieldMaxPacketCodec.AttentionBit) != 0);

        Assert.True(FieldMaxPacketCodec.TryDecode(wire, out var decoded));
        Assert.True(decoded.Attention);
        Assert.Equal(42.0f, decoded.Value);
    }

    [Theory]
    [InlineData(DataPacket.PSNAN)]
    [InlineData(DataPacket.PQNAN)]
    [InlineData(DataPacket.NSNAN)]
    public void RoundTrip_PreservesMarkerBits(int markerBits)
    {
        var value = BitConverter.Int32BitsToSingle(markerBits);
        var original = new DataPacket(value);
        var wire = FieldMaxPacketCodec.Encode(original);

        Assert.True(FieldMaxPacketCodec.TryDecode(wire, out var decoded));
        Assert.Equal(markerBits, decoded.RawMeasure);
    }

    [Fact]
    public void Decode_RejectsMissingHeaderBit()
    {
        var wire = FieldMaxPacketCodec.Encode(new DataPacket(1.0f));
        wire[0] &= 0x7F; // clear bit7 (PACKET_HEADER_BIT)
        Assert.False(FieldMaxPacketCodec.TryDecode(wire, out _));
    }

    [Fact]
    public void Decode_RejectsBadChecksum()
    {
        var wire = FieldMaxPacketCodec.Encode(new DataPacket(2.5f));
        wire[7] ^= 0x01; // corrupt the checksum
        Assert.False(FieldMaxPacketCodec.TryDecode(wire, out _));
    }

    [Fact]
    public void Decode_RejectsShortBuffer()
    {
        Assert.False(FieldMaxPacketCodec.TryDecode(new byte[FieldMaxPacketCodec.WireSize - 1], out _));
    }

    [Fact]
    public void Checksum_MatchesSpec()
    {
        // (sum(b[0..6])) & 0x7F
        byte[] wire = { 0x88, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x00 };
        int expected = (0x88 + 1 + 2 + 3 + 4 + 5 + 6) & 0x7F;
        Assert.Equal(expected, FieldMaxPacketCodec.Checksum(wire));
    }

    [Fact]
    public void Encode_RoundTripsRandomizedPackets()
    {
        var rng = new Random(1234);
        for (int t = 0; t < 500; t++)
        {
            float value = (float)((rng.NextDouble() * 2000.0) - 1000.0);
            int period = rng.Next(0, 65536);
            bool attention = rng.Next(2) == 0;
            var original = new DataPacket(value, period, attention);

            var wire = FieldMaxPacketCodec.Encode(original);
            Assert.True(FieldMaxPacketCodec.TryDecode(wire, out var decoded));
            Assert.Equal(value, decoded.Value);
            Assert.Equal(period, decoded.Period);
            Assert.Equal(attention, decoded.Attention);
        }
    }

    [Fact]
    public void Markers_AreRecognized()
    {
        var over = new DataPacket(BitConverter.Int32BitsToSingle(DataPacket.PSNAN));
        Assert.True(over.IsOverrange);
        Assert.True(over.IsMarker);

        var dropped = new DataPacket(BitConverter.Int32BitsToSingle(DataPacket.PQNAN));
        Assert.True(dropped.IsDropped);

        var normal = new DataPacket(5.0f);
        Assert.False(normal.IsMarker);
    }
}