using System.Runtime.InteropServices;

namespace Styria.App;

/// <summary>
/// The Windows functions the designer calls. They are kept here, apart from the code that uses
/// them, and are only to be called on Windows.
/// </summary>
internal static partial class NativeMethods
{
    /// <summary>Gets the owner of a window.</summary>
    public const uint OwnerOfWindow = 4;

    /// <summary>Picks the monitor nearest a window, when it is on none.</summary>
    public const uint NearestMonitor = 2;

    /// <summary>Leaves a window the size it is.</summary>
    public const uint KeepSize = 0x0001;

    /// <summary>Leaves a window where it is in the order of windows.</summary>
    public const uint KeepOrder = 0x0004;

    /// <summary>Leaves a window as active or inactive as it is.</summary>
    public const uint KeepActive = 0x0010;

    /// <summary>Called for each window that <see cref="EnumWindows"/> finds.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="state">The value that was given to <see cref="EnumWindows"/>.</param>
    /// <returns>True to go on to the next window; false to stop.</returns>
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public delegate bool Each(IntPtr window, IntPtr state);

    /// <summary>A rectangle, in screen coordinates.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        /// <summary>The left edge.</summary>
        public int Left;

        /// <summary>The top edge.</summary>
        public int Top;

        /// <summary>The right edge.</summary>
        public int Right;

        /// <summary>The bottom edge.</summary>
        public int Bottom;
    }

    /// <summary>What is known of a monitor.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        /// <summary>The size of this structure, which must be set before it is used.</summary>
        public int Size;

        /// <summary>The whole of the monitor.</summary>
        public Rect Monitor;

        /// <summary>The part of the monitor that is not taken by the task bar.</summary>
        public Rect Work;

        /// <summary>The monitor's flags.</summary>
        public uint Flags;
    }

    /// <summary>What is known of a process.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessInformation
    {
        /// <summary>The exit status.</summary>
        public IntPtr ExitStatus;

        /// <summary>Where the process environment block is.</summary>
        public IntPtr PebAddress;

        /// <summary>The processors it may run on.</summary>
        public IntPtr Affinity;

        /// <summary>The priority.</summary>
        public IntPtr Priority;

        /// <summary>The process's id.</summary>
        public IntPtr Id;

        /// <summary>The id of the process that started it.</summary>
        public IntPtr ParentId;
    }

    /// <summary>Calls a function for each top-level window.</summary>
    /// <param name="each">The function to call.</param>
    /// <param name="state">A value to give it.</param>
    /// <returns>True if all the windows were visited; otherwise, false.</returns>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumWindows(Each each, IntPtr state);

    /// <summary>Whether a window is visible.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <returns>True if it is visible; otherwise, false.</returns>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(IntPtr window);

    /// <summary>Whether a window is maximized.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <returns>True if it is maximized; otherwise, false.</returns>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsZoomed(IntPtr window);

    /// <summary>Gets a window related to another, such as its owner.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="which">How it is related, such as <see cref="OwnerOfWindow"/>.</param>
    /// <returns>The handle of the related window, or zero if there is none.</returns>
    [LibraryImport("user32.dll")]
    public static partial IntPtr GetWindow(IntPtr window, uint which);

    /// <summary>Gets the thread and process that made a window.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="process">The id of the process.</param>
    /// <returns>The id of the thread, or zero if the window is not found.</returns>
    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(IntPtr window, out uint process);

    /// <summary>Gets where a window is on the screen.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="rect">Where it is.</param>
    /// <returns>True if it was found; otherwise, false.</returns>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(IntPtr window, out Rect rect);

    /// <summary>Moves a window, or changes its size or place in the order of windows.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="after">The window to go behind, or zero.</param>
    /// <param name="x">The new left edge.</param>
    /// <param name="y">The new top edge.</param>
    /// <param name="width">The new width.</param>
    /// <param name="height">The new height.</param>
    /// <param name="flags">What is to be left as it is, such as <see cref="KeepSize"/>.</param>
    /// <returns>True if it worked; otherwise, false.</returns>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    /// <summary>Gets the monitor a window is on.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="otherwise">What to do if it is on none, such as <see cref="NearestMonitor"/>.</param>
    /// <returns>The handle of the monitor.</returns>
    [LibraryImport("user32.dll")]
    public static partial IntPtr MonitorFromWindow(IntPtr window, uint otherwise);

    /// <summary>Gets what is known of a monitor.</summary>
    /// <param name="monitor">The handle of the monitor.</param>
    /// <param name="info">What is known of it; its size must be set first.</param>
    /// <returns>True if it worked; otherwise, false.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    /// <summary>Gets what is known of a process.</summary>
    /// <param name="process">The handle of the process.</param>
    /// <param name="what">The kind of information; zero for the basic kind.</param>
    /// <param name="info">What is known of it.</param>
    /// <param name="size">The size of the structure.</param>
    /// <param name="written">How much was written.</param>
    /// <returns>Zero if it worked; otherwise, an error status.</returns>
    [LibraryImport("ntdll.dll")]
    public static partial int NtQueryInformationProcess(
        IntPtr process, int what, ref ProcessInformation info, int size, out int written);
}
