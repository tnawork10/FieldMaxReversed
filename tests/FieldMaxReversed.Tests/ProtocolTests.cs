using FieldMaxReversed.Protocol;
using FieldMaxReversed.Transport;
using Xunit;

namespace FieldMaxReversed.Tests;

public class ProtocolTests
{
    [Fact]
    public void DmpParser_ParsesDefaultDump()
    {
        var state = DmpParser.Parse(SimulatedFieldMaxMeter.DefaultDump + "+++\r\n");
        Assert.NotNull(state);
        Assert.Equal(4, state!.ProbeCode);
        Assert.Equal(ProbeType.Thermopile, state.ProbeType);   // code 4 -> thermopile
        Assert.Equal("TO", state.MeterTypeRaw);
        Assert.Equal(1064, state.Wavelength);
        Assert.Equal(190, state.MinWavelength);
        Assert.Equal(11000, state.MaxWavelength);
        Assert.True(state.PowerState);
        Assert.True(state.Backlight);
        Assert.Equal(2, state.AnalogOutFullscaleVoltage);
        Assert.Equal("W", state.MeasurementModeRaw);
        Assert.Equal(0.03f, state.Range);
        Assert.Equal(2.5f, state.AreaCorrectionDiameter);
    }

    [Fact]
    public void DmpParser_HandlesCrSeparatedFields()
    {
        // Some firmware dumps separate fields with CR instead of commas.
        var crDump = SimulatedFieldMaxMeter.DefaultDump.Replace(',', '\r');
        var state = DmpParser.Parse(crDump + "+++\r\n");
        Assert.NotNull(state);
        Assert.Equal(1064, state!.Wavelength);
    }

    [Fact]
    public void DmpParser_ReturnsNullWhenTruncated()
    {
        Assert.Null(DmpParser.Parse("4,TO,0,OFF+++"));      // only 4 fields
        Assert.Null(DmpParser.Parse(""));
        Assert.Null(DmpParser.Parse(null));
    }

    [Fact]
    public void ProbeCodeMapping_MatchesSpec()
    {
        Assert.Equal(ProbeType.Thermopile, InstrumentState.MapProbe(0));
        Assert.Equal(ProbeType.Thermopile, InstrumentState.MapProbe(14));
        Assert.Equal(ProbeType.Optical, InstrumentState.MapProbe(17));
        Assert.Equal(ProbeType.Pyroelectric, InstrumentState.MapProbe(18));
        Assert.Equal(ProbeType.Thermopile, InstrumentState.MapProbe(22));
        Assert.Equal(ProbeType.None, InstrumentState.MapProbe(99));
    }

    [Fact]
    public void CommandBuilders_UseInvariantCulture()
    {
        Assert.Equal("WOO1064", FieldMaxCommands.WaveLength(1064));
        Assert.Equal("PWR1", FieldMaxCommands.PwrOn);
        Assert.Equal("PWR0", FieldMaxCommands.PwrOff);
        Assert.StartsWith("RNG", FieldMaxCommands.Range(0.03));
    }

    [Fact]
    public void VendorRequestCodes_MatchHeader()
    {
        Assert.Equal(0xB0, FieldMaxCommands.VendorGetSerialNumber);
        Assert.Equal(0xB1, FieldMaxCommands.VendorAppOpen);
        Assert.Equal(0xB2, FieldMaxCommands.VendorAppClose);
        Assert.Equal(0xB3, FieldMaxCommands.VendorSetSerialNumber);
    }
}