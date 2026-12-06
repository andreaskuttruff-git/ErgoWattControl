using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;

namespace ErgoBridgeSetup;

/// <summary>Why talking to the bridge failed; <see cref="ExitCode"/> is what the silent run returns.</summary>
internal sealed class BridgeException(string message, string logText, int exitCode) : Exception(message)
{
    public const int NotReachable = 2;
    public const int NotTaken = 3;

    public string LogText { get; } = logText;
    public int ExitCode { get; } = exitCode;
}

/// <summary>
/// Finds the ErgoBridge over Bluetooth LE (Windows' WinRT stack, as ErgoWattControl's FTMS link), and reads or
/// writes its settings characteristic. Each call opens its own short connection; the bridge allows several, so a
/// training app may stay connected meanwhile.
/// </summary>
internal static class BridgeClient
{
    public const string BridgeName = "ErgoBridge";
    private static readonly TimeSpan ScanTime = TimeSpan.FromSeconds(10);
    private static readonly Guid FtmsUuid = BluetoothUuidHelper.FromShortId(0x1826);
    private static readonly Guid BridgeService = new("c7b6d000-4e2a-4f69-9a5e-2d0e8b3f1a01");
    private static readonly Guid SettingsChar = new("c7b6d002-4e2a-4f69-9a5e-2d0e8b3f1a01");

    public static async Task<BridgeSettings> ReadAsync(CancellationToken cancel)
    {
        using var session = await Session.OpenAsync(cancel);
        return await session.ReadAsync(cancel);
    }

    /// <summary>Writes, then reads back what the bridge stored; throws when it differs.</summary>
    public static async Task<BridgeSettings> WriteAsync(BridgeSettings settings, CancellationToken cancel)
    {
        var wanted = settings.Rounded();
        using var session = await Session.OpenAsync(cancel);
        var result = await session.Characteristic.WriteValueWithResultAsync(wanted.Encode().AsBuffer(),
            GattWriteOption.WriteWithResponse).AsTask(cancel);
        if (result.Status != GattCommunicationStatus.Success)
            throw new BridgeException(Tr.T("The bridge refused the values.", "Die Bridge hat die Werte abgelehnt."),
                $"write failed ({result.Status}, protocol error {result.ProtocolError})", BridgeException.NotTaken);
        // The bridge stores them in its main loop (every 20 ms) and then shows what it stored.
        await Task.Delay(300, cancel);
        var stored = await session.ReadAsync(cancel);
        if (stored != wanted)
            throw new BridgeException(Tr.T("The bridge didn't take the values.", "Die Bridge hat die Werte nicht übernommen."),
                $"read back {stored.LogText} instead of {wanted.LogText}", BridgeException.NotTaken);
        return stored;
    }

    private sealed class Session : IDisposable
    {
        private readonly BluetoothLEDevice _device;
        private readonly GattDeviceService _service;
        public GattCharacteristic Characteristic { get; }

        private Session(BluetoothLEDevice device, GattDeviceService service, GattCharacteristic characteristic)
        {
            _device = device;
            _service = service;
            Characteristic = characteristic;
        }

        public static async Task<Session> OpenAsync(CancellationToken cancel)
        {
            var address = await FindAsync(cancel);
            var device = await BluetoothLEDevice.FromBluetoothAddressAsync(address).AsTask(cancel)
                ?? throw NotReachable($"device {address:X12} not reachable");
            GattDeviceService? service = null;
            try
            {
                // One uncached discovery of all services (a freshly flashed bridge may have new characteristics). Not
                // per UUID: Windows refuses that on an ESP32 with 0x80070016, as ErgoWattControl's FTMS link found.
                var services = await device.GetGattServicesAsync(BluetoothCacheMode.Uncached).AsTask(cancel);
                if (services.Status != GattCommunicationStatus.Success)
                    throw NotReachable($"service query failed ({services.Status})");
                foreach (var candidate in services.Services)
                {
                    if (service is null && candidate.Uuid == BridgeService)
                        service = candidate;
                    else
                        candidate.Dispose();
                }
                if (service is null)
                    throw OldFirmware("no ErgoBridge service");
                // Cached: the services were just discovered uncached; Windows fetches what it hasn't got yet.
                var chars = await service.GetCharacteristicsForUuidAsync(SettingsChar, BluetoothCacheMode.Cached).AsTask(cancel);
                if (chars.Status != GattCommunicationStatus.Success)
                    throw NotReachable($"characteristic query failed ({chars.Status})");
                if (chars.Characteristics.Count == 0)
                    throw OldFirmware("no settings characteristic");
                return new Session(device, service, chars.Characteristics[0]);
            }
            catch
            {
                service?.Dispose();
                device.Dispose();
                throw;
            }
        }

        public async Task<BridgeSettings> ReadAsync(CancellationToken cancel)
        {
            var result = await Characteristic.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(cancel);
            if (result.Status != GattCommunicationStatus.Success)
                throw NotReachable($"read failed ({result.Status})");
            var bytes = result.Value.ToArray();
            return BridgeSettings.Decode(bytes)
                ?? throw new BridgeException(Tr.T("The bridge sent settings this tool doesn't understand.",
                        "Die Bridge hat Einstellungen geschickt, die dieses Programm nicht versteht."),
                    $"unreadable settings {Convert.ToHexString(bytes)}", BridgeException.NotTaken);
        }

        public void Dispose()
        {
            // Releasing the service and the device ends the connection (otherwise only when the GC runs).
            _service.Dispose();
            _device.Dispose();
        }
    }

    private static async Task<ulong> FindAsync(CancellationToken cancel)
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync().AsTask(cancel);
        if (adapter is null || !adapter.IsLowEnergySupported)
            throw NotReachable("no Bluetooth LE adapter",
                Tr.T("This PC has no Bluetooth LE.", "Dieser PC hat kein Bluetooth LE."));
        var radio = await adapter.GetRadioAsync().AsTask(cancel);
        if (radio is not null && radio.State != RadioState.On)
            throw NotReachable($"Bluetooth radio is {radio.State}",
                Tr.T("Bluetooth is switched off.", "Bluetooth ist ausgeschaltet."));

        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        watcher.AdvertisementFilter.Advertisement.ServiceUuids.Add(FtmsUuid);
        var found = new TaskCompletionSource<ulong>(TaskCreationOptions.RunContinuationsAsynchronously);
        watcher.Received += (_, e) =>
        {
            if (e.Advertisement.LocalName == BridgeName)
                found.TrySetResult(e.BluetoothAddress);
        };
        watcher.Stopped += (_, e) =>
        {
            if (e.Error != BluetoothError.Success)
                found.TrySetException(NotReachable($"Bluetooth scan stopped ({e.Error})",
                    Tr.T("Bluetooth is switched off or busy.", "Bluetooth ist ausgeschaltet oder belegt.")));
        };
        watcher.Start();
        try
        {
            var done = await Task.WhenAny(found.Task, Task.Delay(ScanTime, cancel));
            cancel.ThrowIfCancellationRequested();
            if (done != found.Task)
                throw NotReachable("no ErgoBridge found",
                    Tr.T("No ErgoBridge found. Is it switched on and within reach?",
                        "Keine ErgoBridge gefunden. Ist sie eingeschaltet und in Reichweite?"));
            return await found.Task;
        }
        finally
        {
            watcher.Stop();
        }
    }

    private static BridgeException NotReachable(string log, string? message = null) =>
        new(message ?? Tr.T("The ErgoBridge is not reachable.", "Die ErgoBridge ist nicht erreichbar."), log,
            BridgeException.NotReachable);

    private static BridgeException OldFirmware(string log) =>
        new(Tr.T("The bridge's firmware is too old: it needs version 0.3.1 or newer.",
            "Die Firmware der Bridge ist zu alt: nötig ist Version 0.3.1 oder neuer."), log, BridgeException.NotTaken);
}
