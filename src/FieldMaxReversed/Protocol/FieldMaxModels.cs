using System.Globalization;

namespace FieldMaxReversed.Protocol;

/// <summary>Sensor probe family (FieldMaxII-API.ai-gen.md §5.3).</summary>
public enum ProbeType : short { None = 0, Thermopile = 1, Pyroelectric = 2, Optical = 3 }

/// <summary>Meter model (FieldMaxII-API.ai-gen.md §5.3).</summary>
public enum MeterType : short { None = 0, TOP = 1, TO = 2, P = 3 }

/// <summary>Statistics mode (§5.3).</summary>
public enum StatisticsMode : short { None = 0, Off = 1, Max = 2, Min = 3, Mean = 4, Stdv = 5 }

/// <summary>Statistics batch restart mode (§5.3).</summary>
public enum BatchRestartMode : short { None = 0, Manual = 1, Auto = 2 }

/// <summary>Measurement mode (§5.3).</summary>
public enum MeasurementMode : short { None = 0, Joules = 1, Watts = 2 }

/// <summary>Analog-out full-scale voltage. NOTE: enum value != volts (§5.3).</summary>
public enum AnalogOutFullscaleVoltage : short { None = 0, OneVolt = 1, TwoVolt = 2, FiveVolt = 3 }

/// <summary>
/// The 32-field instrument state returned by the <c>dmp</c> command
/// (FieldMaxII-API.ai-gen.md §6.3, separators <c>,</c>/CR, terminator <c>+++</c>).
/// </summary>
public sealed class InstrumentState
{
    // Field indices per §6.3 (0-based, in order).
    public int ProbeCode { get; init; }                       // 0
    public string MeterTypeRaw { get; init; } = "";           // 1  TOP/TO/P
    public int LastFault { get; init; }                       // 2
    public string StatisticsModeRaw { get; init; } = "";      // 3  OFF/MAX/MIN/MEAN/STDV
    public string BatchRestartModeRaw { get; init; } = "";    // 4  M/A
    public int BatchSizeSeconds { get; init; }                // 5
    public int BatchSizePulses { get; init; }                 // 6
    public int Wavelength { get; init; }                      // 7
    public int MinWavelength { get; init; }                   // 8
    public int MaxWavelength { get; init; }                   // 9
    public bool AreaCorrectionEnabled { get; init; }          // 10
    public float AreaCorrectionDiameter { get; init; }        // 11 mm
    public bool AverageModeEnabled { get; init; }             // 12
    public int AverageWindowSizeSeconds { get; init; }        // 13
    public int AverageWindowSizePulses { get; init; }         // 14
    public bool AttenuationCorrectionModeEnabled { get; init; } // 15
    public float AttenuationCorrectionFactor { get; init; }   // 16
    public int TriggerLevel { get; init; }                    // 17
    public string MeasurementModeRaw { get; init; } = "";     // 18 J/W
    public bool AutoRangingEnabled { get; init; }             // 19
    public float Range { get; init; }                         // 20
    public float MinRange { get; init; }                      // 21
    public float MaxRange { get; init; }                      // 22
    public bool SpeedupDigitalDisplay { get; init; }          // 23
    public bool SpeedupHostData { get; init; }                // 24
    public bool SpeedupAnalogOutput { get; init; }            // 25
    public bool SpeedupMeter { get; init; }                   // 26
    public int AnalogOutFullscaleVoltage { get; init; }       // 27 (1/2/5)
    public bool PowerState { get; init; }                     // 28
    public bool Backlight { get; init; }                      // 29
    public bool HertzMode { get; init; }                      // 30
    public bool HoldMode { get; init; }                       // 31

    /// <summary>Maps the numeric probe code (§5.3) to a <see cref="ProbeType"/>.</summary>
    public static ProbeType MapProbe(int code) => code switch
    {
        >= 0 and <= 14 => ProbeType.Thermopile,
        17 => ProbeType.Optical,
        18 => ProbeType.Pyroelectric,
        22 => ProbeType.Thermopile,
        _ => ProbeType.None,
    };

    public ProbeType ProbeType => MapProbe(ProbeCode);
}

/// <summary>
/// Parses the <c>dmp</c> state dump: 32 comma/CR-separated fields terminated by <c>+++</c>
/// (FieldMaxII-API.ai-gen.md §6.3; the DLL's parse buffer is 256 bytes).
/// </summary>
public static class DmpParser
{
    public const string Terminator = "+++";
    public const int FieldCount = 32;

    /// <summary>Parse a dmp reply. Returns null when fewer than 32 fields are present.</summary>
    public static InstrumentState? Parse(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply)) return null;

        var parts = reply.Split(new[] { ',', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var fields = new List<string>(FieldCount);
        foreach (var raw in parts)
        {
            var token = raw.Trim();
            if (token.EndsWith(Terminator, StringComparison.Ordinal))
                token = token[..^Terminator.Length];
            if (token.Length > 0) fields.Add(token);
            if (fields.Count >= FieldCount) break;
        }
        if (fields.Count < FieldCount) return null;

        bool B(int i) => fields[i] == "1";
        int I(int i) => int.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? (int)v : 0;
        float F(int i) => float.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0f;

        return new InstrumentState
        {
            ProbeCode = I(0),
            MeterTypeRaw = fields[1],
            LastFault = I(2),
            StatisticsModeRaw = fields[3],
            BatchRestartModeRaw = fields[4],
            BatchSizeSeconds = I(5),
            BatchSizePulses = I(6),
            Wavelength = I(7),
            MinWavelength = I(8),
            MaxWavelength = I(9),
            AreaCorrectionEnabled = B(10),
            AreaCorrectionDiameter = F(11),
            AverageModeEnabled = B(12),
            AverageWindowSizeSeconds = I(13),
            AverageWindowSizePulses = I(14),
            AttenuationCorrectionModeEnabled = B(15),
            AttenuationCorrectionFactor = F(16),
            TriggerLevel = I(17),
            MeasurementModeRaw = fields[18],
            AutoRangingEnabled = B(19),
            Range = F(20),
            MinRange = F(21),
            MaxRange = F(22),
            SpeedupDigitalDisplay = B(23),
            SpeedupHostData = B(24),
            SpeedupAnalogOutput = B(25),
            SpeedupMeter = B(26),
            AnalogOutFullscaleVoltage = I(27),
            PowerState = B(28),
            Backlight = B(29),
            HertzMode = B(30),
            HoldMode = B(31),
        };
    }
}