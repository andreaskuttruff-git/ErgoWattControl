using System.Globalization;
using System.Text.Json.Serialization;

namespace ErgoBridgeSetup;

/// <summary>
/// What the bridge's simulation mode needs about the rider. Same limits and Bluetooth layout as the firmware
/// (ErgoBridge lib/ride/src/RiderSettings.*): 6 bytes – layout version 1, rider weight in 0.1 kg (uint16), bike weight
/// in 0.1 kg (uint16), start gear (uint8), little-endian.
/// </summary>
internal sealed record BridgeSettings(decimal RiderKg, decimal BikeKg, int StartGear)
{
    public const decimal MinRiderKg = 20, MaxRiderKg = 220;
    public const decimal MinBikeKg = 0, MaxBikeKg = 30;
    public const int MinGear = 1, MaxGear = 28;
    public const int Length = 6;
    public const byte LayoutVersion = 1;

    /// <summary>The firmware's defaults: what a bridge has before anything was set.</summary>
    public static BridgeSettings Default { get; } = new(75, 10, 8);

    [JsonIgnore]
    public bool IsValid =>
        RiderKg is >= MinRiderKg and <= MaxRiderKg && BikeKg is >= MinBikeKg and <= MaxBikeKg &&
        StartGear is >= MinGear and <= MaxGear;

    /// <summary>Weights to the 0.1 kg the bridge stores.</summary>
    public BridgeSettings Rounded() =>
        this with { RiderKg = Math.Round(RiderKg, 1), BikeKg = Math.Round(BikeKg, 1) };

    public byte[] Encode()
    {
        var rider = (ushort)Math.Round(RiderKg * 10);
        var bike = (ushort)Math.Round(BikeKg * 10);
        return [LayoutVersion, (byte)rider, (byte)(rider >> 8), (byte)bike, (byte)(bike >> 8), (byte)StartGear];
    }

    /// <summary>Null for a wrong length, an unknown layout or values out of range.</summary>
    public static BridgeSettings? Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length != Length || data[0] != LayoutVersion)
            return null;
        var s = new BridgeSettings((data[1] | data[2] << 8) / 10m, (data[3] | data[4] << 8) / 10m, data[5]);
        return s.IsValid ? s : null;
    }

    /// <summary>For the log, which is English.</summary>
    [JsonIgnore]
    public string LogText => string.Create(CultureInfo.InvariantCulture, $"rider {RiderKg:0.#} kg, bike {BikeKg:0.#} kg, start gear {StartGear}");

    public override string ToString() => string.Format(CultureInfo.CurrentCulture, Tr.T("rider {0:0.#} kg, bike {1:0.#} kg, start gear {2}",
        "Fahrer {0:0.#} kg, Rad {1:0.#} kg, Startgang {2}"), RiderKg, BikeKg, StartGear);
}
