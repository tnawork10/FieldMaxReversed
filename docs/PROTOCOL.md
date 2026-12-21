# FieldMaxII protocol (reversed)

Consolidated from `FieldMaxII-API.ai-gen.md` (disassembly-verified), `FieldMax2Lib.cpp/.h`
(the vendor's ~2005 USBDRVD source), `fieldmaxiito-user-manual.pdf` (2024), and
`Meter Settings Commands.pdf`. See `SOURCES.md` for per-fact provenance.

> **Important:** the `Docs/FieldMax2Lib.cpp/.h` in `vpg-una-dual` are the *old* USBDRVD
> implementation. The **shipped** `FieldMax2Lib.dll` is a newer **WinUSB** rewrite with
> different handle semantics (index-based, refcounted `Init`/`DeInit`, static descriptor
> slots). The protocol *content* below (packets, commands, `dmp`) is common to both; the
> handle/transport mechanics differ. This repo models the protocol, not the DLL's handles.

## 1. Transport & channels

On the USB device (WinUSB):

- **Pipe 0 (READ)** — replies + binary data packets from the meter.
- **Pipe 1 (WRITE)** — commands to the meter.
- **Control endpoint** — vendor requests `0xB0`..`0xB3` (§4).
- Per-device ring buffer of **64 packets** (`MAX_PACKET_COUNT`); overflow drops packets.
  A null packet (8 zero bytes) ends a read batch.

Over a **serial** link (this repo's `SerialPortTransport`/`StreamTransport`) the same
byte stream is bidirectional: commands out, replies + packets in. `dsp`/`dst` and the
`Drain()` (flush) keep replies from colliding with streamed packets.

## 2. Data packet (8 bytes on the wire)

```
b[0]      header   bit7 (0x80) PACKET_HEADER_BIT  — data-packet flag (must be set)
                   bit6 (0x40) PACKET_ATTENTION_BIT — attention signal
                   bits5..0    the MSB of each of the six payload bytes
b[1..6]   payload  low 7 bits of each decoded byte
b[7]      checksum (sum(b[0..6])) & 0x7F
```

Decoded form is **6 bytes** `{ float value (4) ; ushort period (2) }`, little-endian.
The C# `DataPacket` widens `period` to `int` to match the native
`DataPacketType { float measure; VB_LONG period }`.

**Decode** (port of `decode`, `FieldMax2Lib.cpp:1153`):

1. `b[0] & 0x80` must be set, else invalid.
2. `b[7] == (sum(b[0..6]) & 0x7F)`, else invalid (→ `PQNAN` in `GetData`).
3. For `i` in `0..5`: `dst[i] = b[1+i]`; if `b[0] & mask` then `dst[i] |= 0x80`, where
   `mask` starts at `0x20` and shifts right each step (`0x20,0x10,0x08,0x04,0x02,0x01`).
   I.e. payload byte `i`'s MSB is recovered from header bit `5-i`.

**Encode** is the exact inverse (MSB → header bit `5-i`, payload stores `& 0x7F`).

### Markers (in the 32-bit `measure` field)

| Constant | Value | Meaning |
|---|---|---|
| `PSNAN` | `0x7F800001` | Overrange ("OL") |
| `PQNAN` | `0x7FC00000` | Data was dropped |
| `NSNAN` | `0xFF800001` | Attention signal |
| `NQNAN` | `0xFFC00000` | (reserved) |

## 3. Commands

Text commands; the transport appends CR/LF (the DLL's `fm2LibSendCommand` does this).
Intercepted commands (`dsp`/`dst`/`pwr*`) are case-insensitive.

### Internal control

| Command | Action |
|---|---|
| `dsp` | stop data streaming (native byte `0x03`) |
| `dst` | start data streaming (native byte `0x02`; flush first, attention packets kept) |
| `pwr0` / `pwr` / `pwr1` | power control (codes `0x04`/`0x05`/`0x06`); `PWR1` expects reply "1" |
| `dmp` | full state dump — 32 fields + `+++` (§5) |
| `zer` | zero cycle — replies "OK" / other |

### Meter Settings (bare = query, with extension = set)

`AFS`(1/2/5) `DCD`(mm) `DCM`(0/1) `ACF`(factor) `ACM`(0/1) `AUT`(0/1) `SMM`(0/1)
`SMP`(pulses) `SMS`(s) `BKL`(0/1) `HLD`(0/1) `JWM`(J/W) `PWR`(0/1) `RNG`(range)
`HTZ`(0/1) `SAO` `SLD` `SHD` `SLM` `STA`(OFF/MAX/MIN/MEAN/STDV) `SRM`(M/A) `SBP`(pulses)
`SBS`(s) `TRG`(% ) `WOO`(nm).

Query replies for `RNG`/`WOO` are `<set>,<min>,<max>` (e.g. `WOO1064` → `1064,190,11000`).

## 4. Vendor requests (USB control endpoint)

| Code | Name | Purpose |
|---|---|---|
| `0xB0` | `VENDOR_GET_SERIAL_NUMBER` | read serial (9 bytes old API, 16 in shipped DLL) |
| `0xB1` | `VENDOR_APP_OPEN` | sent on `fm2LibOpenDriver` |
| `0xB2` | `VENDOR_APP_CLOSE` | sent on `fm2LibCloseDriver` |
| `0xB3` | `VENDOR_SET_SERIAL_NUMBER` | write serial (9 bytes) |

These are control-transfer concepts; a plain serial stream omits them (session handshake
is `PWR1` + `dsp`/`dst`).

## 5. `dmp` state dump (32 fields)

Comma/CR-separated, terminated by `+++` (the DLL's parse buffer is 256 bytes). Field
order (§6.3 of the ai-gen doc):

`0` probe-code · `1` meterType (TOP/TO/P) · `2` lastFault · `3` statisticsMode ·
`4` batchRestartMode (M/A) · `5` batchSizeSeconds · `6` batchSizePulses · `7` wavelength ·
`8` minWavelength · `9` maxWavelength · `10` areaCorrectionEnabled · `11`
areaCorrectionDiameter · `12` averageModeEnabled · `13` averageWindowSizeSeconds ·
`14` averageWindowSizePulses · `15` attenuationCorrectionModeEnabled · `16`
attenuationCorrectionFactor · `17` triggerLevel · `18` measurementMode (J/W) · `19`
autoRangingEnabled · `20` range · `21` minRange · `22` maxRange · `23`
speedupDigitalDisplay · `24` speedupHostData · `25` speedupAnalogOutput · `26`
speedupMeter · `27` analogOutFullscaleVoltage (1/2/5) · `28` powerState · `29` backlight ·
`30` hertzMode · `31` holdMode.

Probe-code → `ProbeType`: `0..14`→Thermopile, `17`→Optical, `18`→Pyroelectric,
`22`→Thermopile, else None.

## 6. Lifecycle

```
Init (USB: app-open 0xB1; status thread + refcount in the DLL)
  → OpenDriver(index)        // occupy slot, open pipes, read serial, start streamer
  → PWR1                     // verify reply "1"
  → Sync = dsp → flush → dst // enter streaming
  → loop: GetDataCount / GetData (8-byte packets) → values + markers
  → CloseDriver(index)       // app-close 0xB2, stop streamer, clear slot
DeInit (refcount → 0: stop status thread)
```

`fm2LibSync` = `dsp` → flush → `dst`. In this repo `FieldMaxDevice.SyncAsync` is
`dsp` → `dst`, and `QueryAsync` wraps a command in `dsp` → `Drain` → command → reply →
`dst` so streamed packets don't pollute the reply.

## 7. Timeouts (from the .cpp / ai-gen §4.5)

| Operation | Timeout |
|---|---|
| data-queue mutex | 5000 ms |
| status-array mutex | 100 ms |
| pipe write | 100 ms |
| `GetString` read | 500 ms (first) / 200 ms (subsequent) |
| `PackagedSendReply` | 10 × 50 ms |
| `GetInstrumentState(2)` | 10 × 50 ms |
| `CloseDriver` thread-exit wait | 5000 ms |
| status-thread poll | 500 ms |

`FieldMaxDevice` exposes `ReplyTimeout` (default 500 ms) and `DataTimeout` (2 s).

## 8. Native types (for reference)

`VB_BYTE`=u8 · `VB_INTEGER`=i16 · `VB_LONG`=i32 · `VB_BOOLEAN`=**u16** · `VB_STRING`=char* ·
`VB_SINGLE`=f32 · `VB_DOUBLE`=f64. `VB_TRUE=-1`, `VB_FALSE=0` (shipped DLL returns 1/0).
`MAX_USB_CONNECTIONS = 127`. Exports are `__stdcall`; x86 names are decorated
(`_fm2LibXxx@N`), x64 undecorated.