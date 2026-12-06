namespace ErgoBridgeSetup;

/// <summary>
/// Three fields (rider, bike, start gear), what the bridge has stored, and two buttons: write the fields to the
/// bridge, or take the bridge's values into the fields. Reads the bridge once when it opens.
/// </summary>
internal sealed class MainForm : Form
{
    private readonly NumericUpDown _rider = Field(BridgeSettings.MinRiderKg, BridgeSettings.MaxRiderKg, 1, 0.5m);
    private readonly NumericUpDown _bike = Field(BridgeSettings.MinBikeKg, BridgeSettings.MaxBikeKg, 1, 0.5m);
    private readonly NumericUpDown _gear = Field(BridgeSettings.MinGear, BridgeSettings.MaxGear, 0, 1);
    private readonly Label _onBridge = new() { AutoSize = true, MaximumSize = new Size(420, 0), Text = Tr.T("On the bridge: not read yet", "Auf der Bridge: noch nicht gelesen") };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(420, 0) };
    private readonly Button _write = new() { AutoSize = true, Text = Tr.T("Write to the bridge", "Auf die Bridge schreiben") };
    private readonly Button _read = new() { AutoSize = true, Text = Tr.T("Read again", "Neu lesen") };
    private readonly Button _take = new() { AutoSize = true, Text = Tr.T("Take the bridge's values", "Werte der Bridge übernehmen"), Enabled = false };
    private BridgeSettings? _bridgeValues;
    private bool _busy;

    public BridgeSettings Settings => new BridgeSettings(_rider.Value, _bike.Value, (int)_gear.Value).Rounded();

    public MainForm(BridgeSettings settings)
    {
        Text = "ErgoBridgeSetup";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 10f);

        _rider.Value = settings.RiderKg;
        _bike.Value = settings.BikeKg;
        _gear.Value = settings.StartGear;

        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill, Padding = new Padding(16) };
        AddRow(grid, Tr.T("Rider's weight", "Gewicht Fahrer"), _rider, "kg");
        AddRow(grid, Tr.T("Bike's weight", "Gewicht Rad"), _bike, "kg");
        AddRow(grid, Tr.T("Start gear", "Startgang"), _gear, Tr.T("1 (easy) – 28 (hard)", "1 (leicht) – 28 (schwer)"));

        var hint = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            ForeColor = SystemColors.GrayText,
            Text = Tr.T("For the bridge's simulation mode (routes in MyWhoosh and similar apps). The bridge keeps the values when switched off.",
                "Für den Simulationsmodus der Bridge (Strecken in MyWhoosh und ähnlichen Apps). Die Bridge behält die Werte auch ausgeschaltet."),
            Margin = new Padding(3, 12, 3, 3),
        };
        grid.Controls.Add(hint, 0, grid.RowCount);
        grid.SetColumnSpan(hint, 3);
        grid.RowCount++;

        _onBridge.Margin = new Padding(3, 12, 3, 3);
        grid.Controls.Add(_onBridge, 0, grid.RowCount);
        grid.SetColumnSpan(_onBridge, 3);
        grid.RowCount++;

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 12, 0, 0) };
        buttons.Controls.AddRange([_write, _take, _read]);
        grid.Controls.Add(buttons, 0, grid.RowCount);
        grid.SetColumnSpan(buttons, 3);
        grid.RowCount++;

        _status.Margin = new Padding(3, 8, 3, 3);
        grid.Controls.Add(_status, 0, grid.RowCount);
        grid.SetColumnSpan(_status, 3);
        grid.RowCount++;

        Controls.Add(grid);
        AcceptButton = _write;

        _write.Click += async (_, _) => await RunAsync(Tr.T("Writing …", "Schreibe …"), async cancel =>
        {
            var stored = await BridgeClient.WriteAsync(Settings, cancel);
            Storage.Log($"window: the bridge stored {stored.LogText}");
            ShowBridge(stored);
            return Tr.T("Done: the bridge stored the values.", "Erledigt: Die Bridge hat die Werte gespeichert.");
        });
        _read.Click += async (_, _) => await ReadBridgeAsync();
        _take.Click += (_, _) =>
        {
            if (_bridgeValues is not { } b)
                return;
            _rider.Value = b.RiderKg;
            _bike.Value = b.BikeKg;
            _gear.Value = b.StartGear;
        };
        Shown += async (_, _) => await ReadBridgeAsync();
    }

    private Task ReadBridgeAsync() => RunAsync(Tr.T("Looking for the ErgoBridge …", "Suche die ErgoBridge …"), async cancel =>
    {
        ShowBridge(await BridgeClient.ReadAsync(cancel));
        return "";
    });

    private void ShowBridge(BridgeSettings values)
    {
        _bridgeValues = values;
        _onBridge.Text = Tr.F("On the bridge: {0}", "Auf der Bridge: {0}", values);
        _take.Enabled = true;
    }

    private async Task RunAsync(string working, Func<CancellationToken, Task<string>> action)
    {
        if (_busy)
            return;
        _busy = true;
        _write.Enabled = _read.Enabled = false;
        _status.ForeColor = ForeColor;
        _status.Text = working;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            _status.Text = await action(timeout.Token);
        }
        catch (BridgeException ex)
        {
            Storage.Log($"window: {ex.LogText}");
            _status.ForeColor = Color.Orange;
            _status.Text = ex.Message;
        }
        catch (OperationCanceledException)
        {
            _status.ForeColor = Color.Orange;
            _status.Text = Tr.T("No answer from the bridge.", "Keine Antwort von der Bridge.");
        }
        catch (Exception ex) when (ex is IOException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            Storage.Log($"window: {ex}");
            _status.ForeColor = Color.Orange;
            _status.Text = Tr.F("Bluetooth error: {0}", "Bluetooth-Fehler: {0}", ex.Message);
        }
        finally
        {
            _write.Enabled = _read.Enabled = true;
            _take.Enabled = _bridgeValues is not null;
            _busy = false;
        }
    }

    private static NumericUpDown Field(decimal min, decimal max, int decimals, decimal step) => new()
    {
        Minimum = min,
        Maximum = max,
        DecimalPlaces = decimals,
        Increment = step,
        Width = 90,
        TextAlign = HorizontalAlignment.Right,
    };

    private static void AddRow(TableLayoutPanel grid, string label, Control field, string unit)
    {
        var row = grid.RowCount++;
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 12, 3) }, 0, row);
        grid.Controls.Add(field, 1, row);
        grid.Controls.Add(new Label { Text = unit, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText, Margin = new Padding(6, 6, 3, 3) }, 2, row);
    }
}
