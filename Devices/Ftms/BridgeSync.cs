using ErgoBridgeSetup;

namespace ErgoWattControl;

/// <summary>
/// Matches the ErgoBridge's stored rider weight, bike weight and start gear (used by its simulation mode in MyWhoosh
/// and similar apps) with the app's ride values. Opens its own short Bluetooth connection (BridgeClient, shared with
/// ErgoBridgeSetup), so it works while the app rides on the bridge too.
/// </summary>
internal static class BridgeSync
{
    /// <summary>What the bridge should store; null when the weights are outside what it takes.</summary>
    public static BridgeSettings? Wanted(RideValues ride)
    {
        var s = new BridgeSettings((decimal)ride.RiderWeightKg, (decimal)ride.BikeWeightKg, ride.StartGear).Rounded();
        return s.IsValid ? s : null;
    }

    /// <summary>Reads the bridge and writes only when it differs. Returns a line for the user; never throws.</summary>
    public static async Task<(bool Ok, string Message)> SyncAsync(RideValues ride, CancellationToken cancel)
    {
        if (Wanted(ride) is not { } wanted)
            return (false, L.F("Bridge_SyncRange", BridgeSettings.MinRiderKg, BridgeSettings.MaxRiderKg,
                BridgeSettings.MinBikeKg, BridgeSettings.MaxBikeKg));
        try
        {
            var stored = await BridgeClient.ReadAsync(cancel);
            if (stored == wanted)
                return (true, L.T("Bridge_SyncSame"));
            var written = await BridgeClient.WriteAsync(wanted, cancel);
            AppPaths.Note($"ErgoBridge: stored {written.LogText} (had {stored.LogText})");
            return (true, L.F("Bridge_SyncDone", written.RiderKg, written.BikeKg, written.StartGear));
        }
        catch (BridgeException ex)
        {
            AppPaths.Note($"ErgoBridge: matching failed - {ex.LogText}");
            return (false, ex.Message);
        }
        catch (OperationCanceledException)
        {
            return (false, L.T("Bridge_SyncNoAnswer"));
        }
        catch (Exception ex) when (ex is IOException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            AppPaths.Log("ErgoBridge: matching failed", ex);
            return (false, L.F("Bridge_SyncError", ex.Message));
        }
    }

    /// <summary>Runs <see cref="SyncAsync"/> in the background with a time limit, result in the log only.</summary>
    public static void InBackground(RideValues ride, string reason)
    {
        var copy = ride.Copy();
        _ = Task.Run(async () =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var (_, message) = await SyncAsync(copy, timeout.Token);
            AppPaths.Note($"ErgoBridge matching ({reason}): {message}");
        });
    }
}
