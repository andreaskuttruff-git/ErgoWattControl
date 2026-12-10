using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ErgoWattControl;

/// <summary>
/// Whether Windows or Visual Studio is installing updates right now, or Windows waits for a restart after updates –
/// either can slow the PC down or restart it in the middle of a training. Only looked at: the app can't hold updates
/// back, it can only say so before the ride.
/// </summary>
internal static class WindowsUpdates
{
    internal enum State { None, Installing, RestartPending }

    /// <summary>Installing wins: that is what disturbs the ride now.</summary>
    internal static State Combine(bool installing, bool restartPending) =>
        installing ? State.Installing : restartPending ? State.RestartPending : State.None;

    /// <summary>The current state. Slow (COM, process list): call it off the UI thread. Never throws.</summary>
    internal static State Check()
    {
        try
        {
            return Combine(WindowsInstalling() || VisualStudioInstalling(), RestartPending());
        }
        catch (Exception ex)
        {
            LogOnce("Checking for updates", ex);
            return State.None;
        }
    }

    // Checked every two minutes while recording: a check that fails keeps failing, so each kind is logged once per run.
    private static readonly HashSet<string> Logged = [];

    private static void LogOnce(string what, Exception ex)
    {
        lock (Logged)
            if (!Logged.Add(what))
                return;
        AppPaths.Log(what, ex);
    }

    // Set by Windows Update (also for .NET and other Microsoft products) and by component servicing until the restart.
    private static readonly string[] RestartKeys =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired",
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending",
    ];

    private static bool RestartPending()
    {
        try
        {
            foreach (var key in RestartKeys)
            {
                using var found = Registry.LocalMachine.OpenSubKey(key);
                if (found is not null)
                    return true;
            }
        }
        catch (Exception ex)
        {
            LogOnce("Checking for a pending Windows restart", ex);
        }
        return false;
    }

    /// <summary>Windows Update's own installer says it is busy (Windows, .NET and other Microsoft updates).</summary>
    private static bool WindowsInstalling()
    {
        object? installer = null;
        try
        {
            if (Type.GetTypeFromProgID("Microsoft.Update.Installer") is not { } type)
                return false;
            installer = Activator.CreateInstance(type);
            return installer is not null
                && type.InvokeMember("IsBusy", BindingFlags.GetProperty, null, installer, null) is true;
        }
        catch (Exception ex)
        {
            LogOnce("Asking Windows Update whether it is installing", ex);
            return false;
        }
        finally
        {
            if (installer is not null && Marshal.IsComObject(installer))
                Marshal.ReleaseComObject(installer);
        }
    }

    /// <summary>
    /// The Visual Studio Installer installs or updates: its setup.exe runs (the installer's window alone doesn't count,
    /// it may just be open).
    /// </summary>
    private static bool VisualStudioInstalling()
    {
        var found = false;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    found = found || process.ProcessName.Equals("setup", StringComparison.OrdinalIgnoreCase)
                        && IsVisualStudioInstaller(ImagePath(process));
                }
                catch (InvalidOperationException) { } // ended meanwhile
            }
        }
        return found;
    }

    internal static bool IsVisualStudioInstaller(string? path) =>
        path is not null && path.Contains(@"\Microsoft Visual Studio\Installer\", StringComparison.OrdinalIgnoreCase);

    /// <summary>The exe path, also of an elevated process (Process.MainModule can't read those).</summary>
    private static string? ImagePath(Process process)
    {
        const uint QueryLimitedInformation = 0x1000;
        var handle = OpenProcess(QueryLimitedInformation, false, process.Id);
        if (handle == IntPtr.Zero)
            return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString(0, size) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
