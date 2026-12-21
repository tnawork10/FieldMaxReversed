# Sources & provenance

Every protocol fact in this repo traces to one of the artifacts below (all under
`vpg-una-dual/Libs/fieldmax` unless noted). The ai-gen doc is the linchpin: it was
produced by **disassembling the shipped DLL** and reconciling it against the vendor
source, so where the two disagree it records which is authoritative.

## Primary sources

| Source | What it gives | Trust |
|---|---|---|
| `Docs/FieldMaxII-API.ai-gen.md` | Disassembly-verified API/protocol analysis: handle semantics, WinUSB rewrite vs old source, packet encoding, command set, `dmp` format, timeouts, the C# wrapper mapping. | **Authoritative** for the shipped DLL's behavior. |
| `Docs/FieldMax2Lib.cpp` | The vendor's ~2005 USBDRVD implementation. Source of the `decode` algorithm (line 1153), `addPacketToStream` ring buffer, `DEVICEHANDLES` struct, internal commands (`dsp`/`dst`/`pwr*`/`dmp`/`zer`), timeouts. | Authoritative for **protocol content** (packets/commands); handle mechanics are the *old* version. |
| `Docs/FieldMax2Lib.h` | Export signatures, VB types, `DataPacketType`/`InstrumentStateType` layouts, enums, `MAX_USB_CONNECTIONS=127`, vendor-request codes. | Authoritative for signatures/constants (rev 19). |
| `Docs/fieldmaxiito-user-manual.pdf` | 2024 user manual. §6 "Host Interface" confirms the DLL-based (LabVIEW/ActiveX) host connection; §5.3 Remote Control mode; fault codes; sensor/probe info. | Authoritative for operation/hardware. |
| `Docs/Meter Settings Commands.pdf` | "FieldMaxII Low-Level Remote Commands" — the full Meter Settings command set (AFS…WOO) with extensions/ranges, query-vs-set semantics. | Authoritative for the command set. |

## Shipped binary & host app

| Source | What it gives |
|---|---|
| `C:\Windows\SysWOW64\FieldMax2Lib.dll` (47 KB, x86) + repo copies under `Sources/Ipg.AU.FieldMaxIIDevice/Drivers/FieldMax2Lib/{x86,x64}` | The actual loaded DLL. 22 exports (`_fm2LibXxx@N`). Imports `WINUSB.DLL`, `SETUPAPI`, `KERNEL32`, `VCRUNTIME140` + UCRT api-sets → **WinUSB rewrite on the shared UCRT heap** (why unloading it doesn't return its heap). |
| `C:\Program Files (x86)\Coherent\FieldMaxII PC` | The LabVIEW 8.2 host app (`FieldMaxII PC.exe`, `lvanlys.dll`, `Drivers/FieldMax2Lib`, `Drivers/Winusb/FiledMax2.inf`, `data/FieldMaxII.chm`). Confirms the host interface = LabVIEW VI → ActiveX `FieldMax2Lib.dll` → WinUSB. |
| `Drivers/FieldMaxII_v1_custom_version_setup.exe` + `Winusb/FiledMax2.inf` | The custom WinUSB driver installer (the stock Coherent driver doesn't suit the FieldMaxII-TO). |

## Managed reference (vpg-una-dual)

| Source | What it gives |
|---|---|
| `Sources/Ipg.AU.FieldMaxIIDevice/DLLWrapper/FieldMaxIIDLLWrapper.cs` | The existing P/Invoke wrapper — the mapping this repo reimplements without the DLL (`InitDriver`/`DeInitDriver`, `OpenDriver(handle)==handle`, `Request`=`PackagedSendReply`, `GetPower`=`GetData`, etc.). |
| `ConnectionManager/FieldMaxIIConnectionManager.cs`, `FieldMaxIIDevice.cs` | Connect/Disconnect lifecycle, retry/semaphore, the device API surface mirrored by `FieldMaxDevice`. |

## Live device

`Get-PnpDevice` on the dev machine shows **`FieldMaxII` = `USB\VID_0D4D&PID_0033`**
(WinUSB "USBDevice"), **no COM port** — which is why the `SerialPort` transport here is
protocol-complete but targets a serial/CDC link or a stream adapter rather than the
currently-attached USB device.

## Fact → code map

| Reversed fact | Implementation |
|---|---|
| 8-byte packet layout + `decode` bit-algorithm | `Protocol/FieldMaxPacket.cs` (`FieldMaxPacketCodec`) |
| Markers `PSNAN/PQNAN/NSNAN/NQNAN` | `DataPacket` constants + `IsOverrange/IsDropped/IsAttention` |
| Internal + Meter Settings commands | `Protocol/FieldMaxCommands.cs` |
| `dmp` 32-field dump + `+++` terminator | `Protocol/FieldMaxModels.cs` (`DmpParser`, `InstrumentState`) |
| Probe-code → ProbeType mapping | `InstrumentState.MapProbe` |
| Lifecycle (PWR1 → Sync → GetData → close) | `FieldMaxDevice` (`ConnectAsync`/`SyncAsync`/`ReadPacketAsync`/`DisconnectAsync`) |
| `dsp`/`dst` + flush/drain | `FieldMaxDevice.SyncAsync`/`QueryAsync` + `IFieldMaxTransport.Drain` |
| Timeouts (§4.5) | `FieldMaxDevice.ReplyTimeout`/`DataTimeout` |
| Vendor requests `0xB0`..`0xB3` | `FieldMaxCommands` constants (USB control endpoint; omitted on serial) |