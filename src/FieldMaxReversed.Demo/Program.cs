using System.IO.Ports;
using FieldMaxReversed;
using FieldMaxReversed.Protocol;
using FieldMaxReversed.Transport;

// ---------------------------------------------------------------------------
// FieldMaxReversed demo — drives a FieldMaxII over the reversed protocol.
//
//   FieldMaxReversed.Demo            → simulated meter (no hardware needed)
//   FieldMaxReversed.Demo --com COM4 → real meter on a serial port
//   FieldMaxReversed.Demo --com COM4 --baud 9600
// ---------------------------------------------------------------------------

string mode = "sim";
string? comName = null;
int baud = 115200;
for (int i = 0; i < args.Length; i++)
{
    switch (args[i].ToLowerInvariant())
    {
        case "--sim": mode = "sim"; break;
        case "--com":
        case "--port":
            mode = "serial";
            if (i + 1 < args.Length) comName = args[++i];
            break;
        case "--baud":
            if (i + 1 < args.Length) baud = int.Parse(args[++i]);
            break;
    }
}

if (mode == "serial" && comName is null)
{
    var ports = SerialPort.GetPortNames();
    Console.WriteLine(ports.Length > 0
        ? $"Available COM ports: {string.Join(", ", ports)}\nUsage: --com <port> [--baud <n>]"
        : "No COM ports found. Usage: --com <port> [--baud <n>]");
    return;
}

IFieldMaxTransport transport = mode == "serial" && comName is not null
    ? new SerialPortTransport(comName, baud)
    : new SimulatedFieldMaxMeter();

Console.WriteLine($"FieldMaxReversed demo");
Console.WriteLine($"  transport : {transport.Name}  ({(mode == "serial" ? $"serial {comName}@{baud}" : "simulated")})");
Console.WriteLine();

using var device = new FieldMaxDevice(transport);

try
{
    await device.ConnectAsync();
    Console.WriteLine($"Connected. IsConnected = {device.IsConnected}");

    int count = mode == "sim" ? 5 : 10;
    Console.WriteLine($"\n--- Measurements ({count}) ---");
    for (int i = 0; i < count; i++)
    {
        try
        {
            var p = await device.ReadMeasurementAsync();
            Console.WriteLine($"  [{i,2}] {p,-22}  raw=0x{p.RawMeasure:X8}  marker={p.IsMarker}");
        }
        catch (FieldMaxTimeoutException ex)
        {
            Console.WriteLine($"  [{i,2}] timeout — {ex.Message}");
            break;
        }
    }

    Console.WriteLine("\n--- Instrument state (dmp) ---");
    var state = await device.GetStateAsync();
    if (state is null)
    {
        Console.WriteLine("  <unparseable state>");
    }
    else
    {
        Console.WriteLine($"  Meter          : {state.MeterTypeRaw}");
        Console.WriteLine($"  Probe          : {state.ProbeType} (code {state.ProbeCode})");
        Console.WriteLine($"  Wavelength     : {state.Wavelength} nm  (sensor range {state.MinWavelength}..{state.MaxWavelength})");
        Console.WriteLine($"  Power / Range  : on={state.PowerState}  range={state.Range} ({state.MinRange}..{state.MaxRange})");
        Console.WriteLine($"  AutoRange/Avg  : {state.AutoRangingEnabled} / {state.AverageModeEnabled}");
        Console.WriteLine($"  Last fault     : {state.LastFault}");
    }

    Console.WriteLine("\n--- Settings ---");
    await device.SetWaveLengthAsync(1064);
    var wl = await device.GetWaveLengthAsync();
    Console.WriteLine($"  Wavelength set to 1064 nm; read back = {wl} nm");

    bool zeroed = await device.ZeroAsync();
    Console.WriteLine($"  Zero cycle         : {(zeroed ? "OK" : "failed")}");

    await device.DisconnectAsync();
    Console.WriteLine("\nDisconnected. Done.");
}
catch (FieldMaxException ex)
{
    Console.Error.WriteLine($"\nFieldMax error: {ex.Message}");
    if (mode == "serial")
        Console.Error.WriteLine("(Is the meter connected and powered on this COM port?)");
}