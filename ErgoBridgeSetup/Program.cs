using System.Runtime.InteropServices;

namespace ErgoBridgeSetup;

/// <summary>
/// Window: <c>ErgoBridgeSetup [--rider kg] [--bike kg] [--gear n]</c> shows the values (from the command line, else
/// from the last run) and writes them on request. Silent: add <c>--silent</c> – writes, logs and ends with an exit
/// code (see <see cref="Options.Usage"/>). The values are stored in config.json when the program ends.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Messages go to the console the program was started from, if any (a WinExe has none of its own).
        var console = AttachConsole(AttachParentProcess);
        Options options;
        try
        {
            options = Options.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Storage.Log($"wrong arguments: {string.Join(' ', args)} ({ex.Message})");
            Report(console, args.Any(IsSilent), $"{ex.Message}{Environment.NewLine}{Environment.NewLine}{Options.Usage}", error: true);
            return 1;
        }
        if (options.Help)
        {
            Report(console, options.Silent, Options.Usage, error: false);
            return 0;
        }

        var settings = options.ApplyTo(Storage.Load()).Rounded();
        if (options.Silent)
            return RunSilent(settings, console);

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.Dark);
        using var form = new MainForm(settings);
        Application.Run(form);
        Storage.Save(form.Settings);
        return 0;
    }

    private static int RunSilent(BridgeSettings settings, bool console)
    {
        Storage.Log($"silent: writing {settings.LogText}");
        int exitCode;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var stored = BridgeClient.WriteAsync(settings, timeout.Token).GetAwaiter().GetResult();
            Storage.Log($"silent: the bridge stored {stored.LogText}");
            if (console)
                Console.WriteLine(Tr.F("The bridge stored: {0}", "Die Bridge hat gespeichert: {0}", stored));
            exitCode = 0;
        }
        catch (BridgeException ex)
        {
            Storage.Log($"silent: failed - {ex.LogText}");
            if (console)
                Console.Error.WriteLine(ex.Message);
            exitCode = ex.ExitCode;
        }
        catch (Exception ex) when (ex is IOException or COMException or UnauthorizedAccessException)
        {
            Storage.Log($"silent: failed - Bluetooth error {ex}");
            if (console)
                Console.Error.WriteLine(Tr.F("Bluetooth error: {0}", "Bluetooth-Fehler: {0}", ex.Message));
            exitCode = BridgeException.NotReachable;
        }
        catch (OperationCanceledException)
        {
            Storage.Log("silent: failed - no answer within 60 s");
            if (console)
                Console.Error.WriteLine(Tr.T("No answer from the bridge.", "Keine Antwort von der Bridge."));
            exitCode = BridgeException.NotReachable;
        }
        Storage.Save(settings);
        return exitCode;
    }

    private static bool IsSilent(string arg) =>
        arg.TrimStart('-', '/').ToLowerInvariant() is "silent" or "quiet" or "q";

    /// <summary>To the console if there is one; otherwise a message box, except in silent mode.</summary>
    private static void Report(bool console, bool silent, string text, bool error)
    {
        if (console)
            (error ? Console.Error : Console.Out).WriteLine(text);
        else if (!silent)
            MessageBox.Show(text, "ErgoBridgeSetup", MessageBoxButtons.OK, error ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }

    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);
}
