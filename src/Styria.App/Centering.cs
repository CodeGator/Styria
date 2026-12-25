using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Styria.App;

/// <summary>
/// Moves a window the designer did not make itself, a system dialog or the user's app, over the
/// middle of the designer. On Windows only; elsewhere windows open where the system puts them.
/// </summary>
internal static class Centering
{
    /// <summary>Centers the dialog that a window is about to open.</summary>
    public static Task DialogAsync(IntPtr owner, CancellationToken stop) =>
        WatchAsync(owner, window => GetWindow(window, OwnerOfWindow) == owner, stop);

    /// <summary>Centers the first window of a program that was just started, or of one it starts.</summary>
    public static Task AppAsync(IntPtr owner, Process started, CancellationToken stop)
    {
        var id = started.Id;
        return WatchAsync(owner, window =>
        {
            GetWindowThreadProcessId(window, out var its);
            return GetWindow(window, OwnerOfWindow) == IntPtr.Zero && IsFrom((int)its, id);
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

    /// <summary>Whether a process is the given one or was started by it, however far down.</summary>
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
                process = (int)about.ParentId;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }

        return false;
    }

    private const uint OwnerOfWindow = 4;
    private const uint NearestMonitor = 2;
    private const uint KeepSize = 0x0001;
    private const uint KeepOrder = 0x0004;
    private const uint KeepActive = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr ExitStatus, PebAddress, Affinity, Priority, Id, ParentId;
    }

    private delegate bool Each(IntPtr window, IntPtr state);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(Each each, IntPtr state);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint which);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint otherwise);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr process, int what, ref ProcessInformation info, int size, out int written);
}
