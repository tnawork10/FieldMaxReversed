using FieldMaxReversed.Transport;
using Xunit;

namespace FieldMaxReversed.Tests;

/// <summary>End-to-end tests of <see cref="FieldMaxDevice"/> over the simulated meter.</summary>
public class DeviceTests
{
    private static async Task<FieldMaxDevice> CreateConnectedAsync()
    {
        var device = new FieldMaxDevice(new SimulatedFieldMaxMeter());
        await device.ConnectAsync();
        return device;
    }

    [Fact]
    public async Task Connect_PowersOnAndEntersStreaming()
    {
        using var device = await CreateConnectedAsync();
        Assert.True(device.IsConnected);
    }

    [Fact]
    public async Task ReadMeasurement_ReturnsSimulatedValue()
    {
        using var device = await CreateConnectedAsync();
        // The simulator's dst burst starts at 1.0 with step 0.05.
        var first = await device.ReadMeasurementAsync();
        Assert.Equal(1.0f, first.Value);
        Assert.False(first.IsMarker);

        var second = await device.ReadMeasurementAsync();
        Assert.Equal(1.05f, second.Value);
    }

    [Fact]
    public async Task ReadMeasurement_TimesOutWhenNoData()
    {
        var meter = new SimulatedFieldMaxMeter();
        using var device = new FieldMaxDevice(meter);
        await device.ConnectAsync();
        meter.Drain(); // stop continuous generation + drop buffered output
        device.DataTimeout = TimeSpan.FromMilliseconds(120);

        await Assert.ThrowsAsync<FieldMaxTimeoutException>(
            () => device.ReadMeasurementAsync());
    }

    [Fact]
    public async Task GetState_ParsesInstrumentState()
    {
        using var device = await CreateConnectedAsync();
        var state = await device.GetStateAsync();
        Assert.NotNull(state);
        Assert.Equal("TO", state!.MeterTypeRaw);
        Assert.Equal(1064, state.Wavelength);
        Assert.True(state.PowerState);
    }

    [Fact]
    public async Task SetAndGetCurrentWaveLength()
    {
        using var device = await CreateConnectedAsync();
        await device.SetWaveLengthAsync(1064);
        Assert.Equal(1064, await device.GetWaveLengthAsync());
    }

    [Fact]
    public async Task SetWaveLength_EchoesRequestedValue()
    {
        using var device = await CreateConnectedAsync();
        await device.SetWaveLengthAsync(633);
        Assert.Equal(633, await device.GetWaveLengthAsync());
    }

    [Fact]
    public async Task Zero_RepliesOk()
    {
        using var device = await CreateConnectedAsync();
        Assert.True(await device.ZeroAsync());
    }

    [Fact]
    public async Task Disconnect_ClosesTransport()
    {
        var device = await CreateConnectedAsync();
        await device.DisconnectAsync();
        Assert.False(device.IsConnected);
        device.Dispose();
    }

    [Fact]
    public async Task Query_DuringStreaming_KeepsReplyClean()
    {
        // After Connect the queue holds a packet burst; a dmp query must drain it
        // and still return a parseable state (not packet bytes).
        using var device = await CreateConnectedAsync();
        var state = await device.GetStateAsync();
        Assert.NotNull(state);
        Assert.Equal(1064, state!.Wavelength);
    }
}