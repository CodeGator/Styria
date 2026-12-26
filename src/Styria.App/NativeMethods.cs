using System.Runtime.InteropServices;

namespace Styria.App;

/// <summary>This class holds the Windows functions the designer calls.</summary>
/// <remarks>They are kept apart from the code that uses them, and must only be called on Windows.</remarks>
internal static partial class NativeMethods
{
    /// <summary>This constant asks for the owner of a window.</summary>
    public const uint OwnerOfWindow = 4;

    /// <summary>This constant picks the monitor nearest a window, when it is on none.</summary>
    public const uint NearestMonitor = 2;

    /// <summary>This constant leaves a window the size it is.</summary>
    public const uint KeepSize = 0x0001;

    /// <summary>This constant leaves a window where it is in the order of windows.</summary>
    public const uint KeepOrder = 0x0004;

    /// <summary>This constant leaves a window as active or inactive as it is.</summary>
    public const uint KeepActive = 0x0010;

    /// <summary>This method calls a function for each top-level window.</summary>
    /// <param name="each">The function to call.</param>
    /// <param name="state">A value to give it.</param>
    /// <returns>True if all the windows were visited; otherwise, false.</returns>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumWindows(Each each, IntPtr state);

    /// <summary>This method tells whether a window is visible.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <returns>True if it is visible; otherwise, false.</returns>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(IntPtr window);

    /// <summary>This method tells whether a window is maximized.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <returns>True if it is maximized; otherwise, false.</returns>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsZoomed(IntPtr window);

    /// <summary>This method gets a window related to another, such as its owner.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="which">How it is related, such as <see cref="OwnerOfWindow"/>.</param>
    /// <returns>The handle of the related window, or zero if there is none.</returns>
    [LibraryImport("user32.dll")]
    public static partial IntPtr GetWindow(IntPtr window, uint which);

    /// <summary>This method gets the thread and process that made a window.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="process">The id of the process.</param>
    /// <returns>The id of the thread, or zero if the window is not found.</returns>
    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(IntPtr window, out uint process);

    /// <summary>This method gets where a window is on the screen.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="rect">Where it is.</param>
    /// <returns>True if it was found; otherwise, false.</returns>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(IntPtr window, out Rect rect);

    /// <summary>This method moves a window, or changes its size or order.</summary>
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

    /// <summary>This method gets the monitor a window is on.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="otherwise">What to do if it is on none, such as <see cref="NearestMonitor"/>.</param>
    /// <returns>The handle of the monitor.</returns>
    [LibraryImport("user32.dll")]
    public static partial IntPtr MonitorFromWindow(IntPtr window, uint otherwise);

    /// <summary>This method gets what is known of a monitor.</summary>
    /// <param name="monitor">The handle of the monitor.</param>
    /// <param name="info">What is known of it; its size must be set first.</param>
    /// <returns>True if it worked; otherwise, false.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    /// <summary>This method gets what is known of a process.</summary>
    /// <param name="process">The handle of the process.</param>
    /// <param name="what">The kind of information; zero for the basic kind.</param>
    /// <param name="info">What is known of it.</param>
    /// <param name="size">The size of the structure.</param>
    /// <param name="written">How much was written.</param>
    /// <returns>Zero if it worked; otherwise, an error status.</returns>
    [LibraryImport("ntdll.dll")]
    public static partial int NtQueryInformationProcess(
        IntPtr process, int what, ref ProcessInformation info, int size, out int written);

    /// <summary>This delegate is called for each window that <see cref="EnumWindows"/> finds.</summary>
    /// <param name="window">The handle of the window.</param>
    /// <param name="state">The value that was given to <see cref="EnumWindows"/>.</param>
    /// <returns>True to go on to the next window; false to stop.</returns>
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public delegate bool Each(IntPtr window, IntPtr state);

    /// <summary>This struct is a rectangle, in screen coordinates.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        /// <summary>This field is the left edge.</summary>
        public int Left;

        /// <summary>This field is the top edge.</summary>
        public int Top;

        /// <summary>This field is the right edge.</summary>
        public int Right;

        /// <summary>This field is the bottom edge.</summary>
        public int Bottom;
    }

    /// <summary>This struct holds what is known of a monitor.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        /// <summary>This field is the size of this structure.</summary>
        /// <remarks>It must be set before the structure is used.</remarks>
        public int Size;

        /// <summary>This field is the whole of the monitor.</summary>
        public Rect Monitor;

        /// <summary>This field is the part of the monitor that the task bar does not take.</summary>
        public Rect Work;

        /// <summary>This field holds the monitor's flags.</summary>
        public uint Flags;
    }

    /// <summary>This struct holds what is known of a process.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessInformation
    {
        /// <summary>This field is the exit status.</summary>
        public IntPtr ExitStatus;

        /// <summary>This field is where the process environment block is.</summary>
        public IntPtr PebAddress;

        /// <summary>This field is the set of processors the process may run on.</summary>
        public IntPtr Affinity;

        /// <summary>This field is the process's priority.</summary>
        public IntPtr Priority;

        /// <summary>This field is the process's id.</summary>
        public IntPtr Id;

        /// <summary>This field is the id of the process that started it.</summary>
        public IntPtr ParentId;
    }
}
