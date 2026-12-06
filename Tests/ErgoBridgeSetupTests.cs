extern alias BridgeTool;

using BridgeTool::ErgoBridgeSetup;

namespace ErgoWattControl.Tests;

/// <summary>ErgoBridgeSetup: the Bluetooth layout (must match the firmware's RiderSettings) and the command line.</summary>
public class ErgoBridgeSetupTests
{
    [Fact]
    public void Encodes_like_the_firmware()
    {
        // Same bytes as the firmware's test_rider_settings_round_trip: 130.4 kg = 1304, 12.5 kg = 125, gear 3.
        Assert.Equal(new byte[] { 1, 0x18, 0x05, 0x7D, 0x00, 3 }, new BridgeSettings(130.4m, 12.5m, 3).Encode());
    }

    [Fact]
    public void Decodes_what_it_encodes()
    {
        var s = new BridgeSettings(98.7m, 0m, 28);
        Assert.Equal(s, BridgeSettings.Decode(s.Encode()));
    }

    [Theory]
    [InlineData(new byte[] { 2, 0x18, 0x05, 0x7D, 0x00, 3 })] // unknown layout
    [InlineData(new byte[] { 1, 0x18, 0x05, 0x7D, 0x00 })]    // too short
    [InlineData(new byte[] { 1, 100, 0, 0x7D, 0x00, 3 })]     // 10 kg rider
    [InlineData(new byte[] { 1, 0x18, 0x05, 0x2D, 0x01, 3 })] // 30.1 kg bike
    [InlineData(new byte[] { 1, 0x18, 0x05, 0x7D, 0x00, 0 })] // gear 0
    public void Rejects_what_the_firmware_rejects(byte[] data) => Assert.Null(BridgeSettings.Decode(data));

    [Fact]
    public void Parses_the_usual_spellings()
    {
        var o = Options.Parse(["--rider", "130,5", "-bike=12", "/gear:3", "--silent"]);
        Assert.Equal(130.5m, o.RiderKg);
        Assert.Equal(12m, o.BikeKg);
        Assert.Equal(3, o.StartGear);
        Assert.True(o.Silent);
    }

    [Fact]
    public void Values_left_out_come_from_the_last_run()
    {
        var o = Options.Parse(["--gear", "1"]);
        Assert.Equal(new BridgeSettings(130m, 12m, 1), o.ApplyTo(new BridgeSettings(130m, 12m, 8)));
    }

    [Theory]
    [InlineData("--rider", "19")]
    [InlineData("--rider", "abc")]
    [InlineData("--bike", "31")]
    [InlineData("--gear", "2.5")]
    [InlineData("--gear", "29")]
    [InlineData("--speed", "3")]
    public void Rejects_wrong_arguments(string name, string value) =>
        Assert.Throws<ArgumentException>(() => Options.Parse([name, value]));

    [Fact]
    public void A_missing_value_is_an_error() => Assert.Throws<ArgumentException>(() => Options.Parse(["--rider"]));

    [Fact]
    public void Config_survives_a_round_trip()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ErgoBridgeSetupTests-" + Guid.NewGuid());
        var old = Storage.Folder;
        Storage.Folder = folder;
        try
        {
            Assert.Equal(BridgeSettings.Default, Storage.Load());
            Storage.Save(new BridgeSettings(131.5m, 11m, 2));
            Assert.Equal(new BridgeSettings(131.5m, 11m, 2), Storage.Load());
        }
        finally
        {
            Storage.Folder = old;
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void BridgeSync_takes_the_ride_values()
    {
        var ride = new RideValues { RiderWeightKg = 130, BikeWeightKg = 11, StartGear = 3 };
        Assert.Equal(new byte[] { 1, 0x14, 0x05, 0x6E, 0x00, 3 }, BridgeSync.Wanted(ride)!.Encode());
    }

    [Fact]
    public void BridgeSync_leaves_out_weights_the_bridge_doesnt_take()
    {
        Assert.Null(BridgeSync.Wanted(new RideValues { RiderWeightKg = 240, BikeWeightKg = 11 }));
        Assert.Null(BridgeSync.Wanted(new RideValues { RiderWeightKg = 130, BikeWeightKg = 35 }));
    }
}
