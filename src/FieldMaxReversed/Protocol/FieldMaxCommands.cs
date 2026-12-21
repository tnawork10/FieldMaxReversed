using System.Globalization;

namespace FieldMaxReversed.Protocol;

/// <summary>
/// Command vocabulary reverse-engineered from <c>FieldMax2Lib.cpp</c> (§6.2 internal
/// commands), <c>Meter Settings Commands.pdf</c> ("FieldMaxII Low-Level Remote Commands")
/// and <c>FieldMaxII-API.ai-gen.md</c> §6.
/// </summary>
/// <remarks>
/// Meter-Settings commands are sent <b>bare to query</b> the current value and
/// <b>with an extension to set</b> it (e.g. <c>BKL</c> queries, <c>BKL1</c> sets).
/// Text commands get CR/LF appended by the transport layer (the DLL's
/// <c>fm2LibSendCommand</c> does this automatically).
/// </remarks>
public static class FieldMaxCommands
{
    // --- Internal control commands (intercepted case-insensitively by the DLL) ---
    public const string Dsp = "dsp";   // stop data streaming            (native byte 0x03)
    public const string Dst = "dst";   // start data streaming            (native byte 0x02)
    public const string Pwr0 = "pwr0"; // power control, code 0           (0x04)
    public const string Pwr = "pwr";   // power control                   (0x05)
    public const string Pwr1 = "pwr1"; // power on — meter replies "1"    (0x06)
    public const string Dmp = "dmp";   // full state dump (32 fields + "+++")
    public const string Zer = "zer";   // zero cycle — replies "OK"/other

    // --- Vendor requests (USB control endpoint; not part of the serial byte stream) ---
    public const byte VendorGetSerialNumber = 0xB0; // read serial number (16 bytes)
    public const byte VendorAppOpen = 0xB1;         // sent on OpenDriver
    public const byte VendorAppClose = 0xB2;        // sent on CloseDriver
    public const byte VendorSetSerialNumber = 0xB3; // write serial number (9 bytes)

    // --- Meter Settings commands ---
    public const string Afs = "AFS";    // analog-out full-scale voltage (1/2/5)
    public const string Dcd = "DCD";    // area-correction diameter (mm, 0.01..999.99)
    public const string Dcm = "DCM";    // area correction on/off
    public const string Acf = "ACF";    // attenuation correction factor (1.0..999.99)
    public const string Acm = "ACM";    // attenuation correction on/off
    public const string Aut = "AUT";    // auto-range on/off (power sensor only)
    public const string Smm = "SMM";    // averaging on/off
    public const string Smp = "SMP";    // averaging sample size, pulses (2..1000)
    public const string Sms = "SMS";    // averaging sample size, seconds (1..60)
    public const string Bkl = "BKL";    // backlight on/off
    public const string Hld = "HLD";    // hold mode on/off (FieldMaxII-TO)
    public const string Jwm = "JWM";    // measurement mode J/W (FieldMaxII-TOP)
    public const string PwrCmd = "PWR"; // meter power on/off (0/1)
    public const string Rng = "RNG";    // range — reply "&lt;set&gt;,&lt;min&gt;,&lt;max&gt;"
    public const string Htz = "HTZ";    // repeat-frequency (Hz) display on/off
    public const string Sao = "SAO";    // speed-up analog output
    public const string Sld = "SLD";    // speed-up digital display
    public const string Shd = "SHD";    // speed-up host (USB) data
    public const string Slm = "SLM";    // speed-up tuning-bar display
    public const string Sta = "STA";    // statistics OFF/MAX/MIN/MEAN/STDV
    public const string Srm = "SRM";    // statistics batch restart M/A
    public const string Sbp = "SBP";    // batch size, pulses (2..99999)
    public const string Sbs = "SBS";    // batch size, seconds (1..99999)
    public const string Trg = "TRG";    // trigger level, % (2..20)
    public const string Woo = "WOO";    // wavelength correction, nm — reply "&lt;set&gt;,&lt;min&gt;,&lt;max&gt;"

    // --- Convenience builders (invariant culture) ---
    public static string PwrOn => PwrCmd + "1";
    public static string PwrOff => PwrCmd + "0";
    public static string WaveLength(int nm) => Woo + nm.ToString(CultureInfo.InvariantCulture);
    public static string Range(double value) => Rng + value.ToString("R", CultureInfo.InvariantCulture);
    public static string AttenuationCorrectionFactor(double factor) => Acf + factor.ToString("R", CultureInfo.InvariantCulture);
}