# FieldMaxReversed

A managed, **pure-C# reimplementation** of the Coherent **FieldMaxII** power/energy meter
protocol — reverse-engineered from the vendor's native `FieldMax2Lib.dll`, its headers,
the user manuals, and the LabVIEW host app — and drivable over a **SerialPort** (or any
byte stream) with no native DLL dependency.

Companion to [`vpg-una-dual`](../vpg-una-dual) `Libs/fieldmax`, which drives the same
meter through Coherent's `FieldMax2Lib.dll` via P/Invoke. That DLL keeps its device
descriptors in a static slot array, runs a background status thread, and allocates from
the shared UCRT heap — state that is awkward to free once rooted (see the OOM analysis
in `vpg-una-dual`). This repo owns the protocol instead: the transport is pluggable, the
lifecycle is explicit, and there is no native heap to leak.

## What's in the box

| Path | What it is |
|---|---|
| `src/FieldMaxReversed` | The driver library: packet codec, command set, state model, transport abstraction, `FieldMaxDevice` controller. |
| `src/FieldMaxReversed/Protocol` | `FieldMaxPacketCodec` (8-byte packet encode/decode), `FieldMaxCommands`, `InstrumentState` + `DmpParser`. |
| `src/FieldMaxReversed/Transport` | `IFieldMaxTransport`, `SerialPortTransport`, `StreamTransport`, `SimulatedFieldMaxMeter`. |
| `src/FieldMaxReversed.Demo` | Console demo (simulated meter by default, or `--com COMx`). |
| `tests/FieldMaxReversed.Tests` | xUnit suite — codec round-trips, `dmp` parsing, end-to-end device tests. |
| `docs/PROTOCOL.md` | The full reversed protocol. |
| `docs/SOURCES.md` | Provenance of every reversed fact. |

## Quick start

```bash
dotnet build
dotnet test                                                  # 33 tests
dotnet run --project src/FieldMaxReversed.Demo             # simulated meter (no hardware)
dotnet run --project src/FieldMaxReversed.Demo -- --com COM4 --baud 115200   # real meter on a serial port
```

## The protocol in one paragraph

The meter speaks a **text-command + binary-packet** protocol over a bidirectional byte
stream. Commands are ASCII strings (`PWR1`, `WOO1064`, `dmp`, `zer`, `dsp`/`dst`) with
CR/LF appended; the meter replies with ASCII lines. Measurements stream as **8-byte
binary packets** — a header byte (data flag `0x80`, attention `0x40`, plus the MSBs of
the payload), six payload bytes, and a checksum `(sum(b[0..6])) & 0x7F` — which decode
to `{ float value; ushort period }`. Special markers (`PSNAN`/`PQNAN`/`NSNAN`) flag
overrange/dropped/attention. `dsp`/`dst` pause/resume streaming; `dmp` returns a
32-field state dump terminated by `+++`. On the original USB device these ride WinUSB
bulk pipes plus a control endpoint for vendor requests (`0xB0`..`0xB3`); over a serial
link the same byte stream carries commands, replies and packets.

## Driving it

```csharp
using FieldMaxReversed;
using FieldMaxReversed.Transport;

using var device = new FieldMaxDevice(new SerialPortTransport("COM4"));
await device.ConnectAsync();                 // PWR1 + Sync (dsp→dst)

var packet = await device.ReadMeasurementAsync();   // one 8-byte packet -> DataPacket
Console.WriteLine(packet.Value);                    // measured power/energy

var state = await device.GetStateAsync();           // dmp -> InstrumentState
await device.SetWaveLengthAsync(1064);
await device.ZeroAsync();
```

Swap `SerialPortTransport` for `StreamTransport` (any `Stream`) or the
`SimulatedFieldMaxMeter` (tests/offline) — the `FieldMaxDevice` API is identical.

## Status & caveats

- **The live FieldMaxII enumerates as USB (WinUSB), `VID_0D4D&PID_0033` — not a COM
  port.** So the `SerialPort` path targets a serial/CDC-enabled link or a stream adapter
  (e.g. a WinUSB `StreamTransport`); the protocol core is transport-agnostic via
  `IFieldMaxTransport`, and the simulated meter proves the full stack offline.
- The codec is an exact port of the DLL's `decode` (little-endian payload; the six
  payload bytes carry 7 bits each with their MSBs recovered from the header).
- Vendor requests (`0xB0`..`0xB3`) are USB control-transfer concepts; on a plain serial
  stream they are omitted (the session handshake is `PWR1` + `dsp`/`dst`).
- Source of truth for the protocol: `docs/PROTOCOL.md` + `docs/SOURCES.md`.