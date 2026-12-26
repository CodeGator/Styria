using System.Diagnostics;
using System.Runtime.InteropServices;
using static Styria.App.NativeMethods;

namespace Styria.App;

/// <summary>This class moves other windows over the middle of the designer.</summary>
/// <remarks>
/// It centers system dialogs and the user's app, which the designer does not make itself. It works on
/// Windows only; elsewhere windows open where the system puts them.
/// </remarks>
internal static class Centering
{
    /// <summary>This method centers a dialog that a window is about to open.</summary>
    /// <param name="owner">The handle of the window that opens the dialog.</param>
    /// <param name="stop">Stops the wait.</param>
    public static Task DialogAsync(IntPtr owner, CancellationToken stop) =>
        WatchAsync(owner, window => GetWindow(window, OwnerOfWindow) == owner, stop);

    /// <summary>This method centers the first window of a program that was just started.</summary>
    /// <param name="owner">The handle of the window that started the program.</param>
    /// <param name="started">The program that was started.</param>
    /// <param name="stop">Stops the wait.</param>
    /// <remarks>It also covers a window of a program that the first one starts.</remarks>
    public static Task AppAsync(IntPtr owner, Process started, CancellationToken stop)
    {
        var id = started.Id;
        return WatchAsync(owner, window =>
        {
            return GetWindowThreadProcessId(window, out var its) != 0
                && GetWindow(window, OwnerOfWindow) == IntPtr.Zero && IsFrom(checked((int)its), id);
        }, stop);
    }

    private static async Task WatchAsync(IntPtr owner, Func<IntPtr, bool> wanted, CancellationToken stop)
    {
        if (!OperatingSystem.IsWindows() || owner == IntPtr.Zero)
            return;
        // Looked for often, so that it is moved before it is noticed somewhere else.
        var waited = Stopwatch.StartNew();
        while (!stop.IsCancellationRequested && waited.Elapsed < TimeSpan.FromSeconds(60))
        {
            var found = IntPtr.Zero;
            EnumWindows((window, _) =>
            {
                if (!IsWindowVisible(window) || !GetWindowRect(window, out var r) || r.Right - r.Left < 50 || !wanted(window))
                    return true;
                found = window;
                return false;
            }, IntPtr.Zero);

            if (found != IntPtr.Zero)
            {
                // A dialog may still be settling where it was last time, so it is put there twice.
                Center(owner, found);
                await Task.Delay(150, CancellationToken.None);
                Center(owner, found);
                return;
            }

            await Task.Delay(20, CancellationToken.None);
        }
    }

    private static void Center(IntPtr owner, IntPtr window)
    {
        if (IsZoomed(window) || !GetWindowRect(owner, out var over) || !GetWindowRect(window, out var it))
            return;
        var screen = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(owner, NearestMonitor), ref screen))
            return;

        // Kept on the screen, its title bar above all, when it is larger than the designer.
        var width = it.Right - it.Left;
        var height = it.Bottom - it.Top;
        var x = Math.Max(screen.Work.Left, Math.Min((over.Left + over.Right - width) / 2, screen.Work.Right - width));
        var y = Math.Max(screen.Work.Top, Math.Min((over.Top + over.Bottom - height) / 2, screen.Work.Bottom - height));
        SetWindowPos(window, IntPtr.Zero, x, y, 0, 0, KeepSize | KeepOrder | KeepActive);
    }

    /// <summary>This method tells whether a process is another one, or was started by it.</summary>
    /// <param name="process">The id of the process.</param>
    /// <param name="ancestor">The id of the process it may have been started by.</param>
    /// <returns>True if the process is the ancestor or descends from it; otherwise, false.</returns>
    /// <remarks>It follows the chain of parents, however far down.</remarks>
    private static bool IsFrom(int process, int ancestor)
    {
        for (var depth = 0; depth < 6 && process > 0; depth++)
        {
            if (process == ancestor)
                return true;
            try
            {
                using var one = Process.GetProcessById(process);
                var about = new ProcessInformation();
                if (NtQueryInformationProcess(one.Handle, 0, ref about, Marshal.SizeOf<ProcessInformation>(), out _) != 0)
                    return false;
                process = checked((int)about.ParentId);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException)
            {
                return false;
            }
        }

        return false;
    }
}
