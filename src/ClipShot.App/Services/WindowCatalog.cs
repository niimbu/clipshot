using System.Diagnostics;
using System.Text;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ClipShot.Services;

public sealed class CapturableWindow
{
    public required IntPtr Handle { get; init; }
    public required string Title { get; init; }
    public required string ProcessName { get; init; }
    public bool IsBrowser { get; init; }

    public string DisplayName =>
        string.IsNullOrWhiteSpace(ProcessName) ? Title : $"{Title}  ·  {ProcessName}";
}

/// <summary>
/// Lists top-level windows a full-page capture can target.
/// </summary>
internal static class WindowCatalog
{
    private static readonly HashSet<string> BrowserProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "iexplore",
        "waterfox", "librewolf", "chromium", "msedgewebview2"
    };

    public static IReadOnlyList<CapturableWindow> ListCapturableWindows()
    {
        var currentPid = (uint)Environment.ProcessId;
        var windows = new List<CapturableWindow>();
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (TryDescribe(hwnd, currentPid, out var window) && window is not null)
                windows.Add(window);
            return true;
        }, IntPtr.Zero);

        return windows
            .OrderByDescending(window => window.IsBrowser)
            .ThenBy(window => window.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public static bool TryGetCaptureBounds(IntPtr hwnd, out DrawingRectangle bounds)
    {
        bounds = default;
        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
            return false;

        if (NativeMethods.IsIconic(hwnd))
            NativeMethods.ShowWindow(hwnd, NativeMethods.SwRestore);

        NativeMethods.SetForegroundWindow(hwnd);

        if (TryGetClientBounds(hwnd, out bounds) && bounds.Width >= 3 && bounds.Height >= 3)
            return true;

        if (NativeMethods.DwmGetWindowAttribute(
                hwnd,
                NativeMethods.DwmwaExtendedFrameBounds,
                out NativeMethods.NativeRect frame,
                MarshalSize<NativeMethods.NativeRect>()) == 0 &&
            frame.Width >= 3 && frame.Height >= 3)
        {
            bounds = DrawingRectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);
            return true;
        }

        if (!NativeMethods.GetWindowRect(hwnd, out var rect) || rect.Width < 3 || rect.Height < 3)
            return false;

        bounds = DrawingRectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return true;
    }

    private static bool TryGetClientBounds(IntPtr hwnd, out DrawingRectangle bounds)
    {
        bounds = default;
        if (!NativeMethods.GetClientRect(hwnd, out var client) || client.Width < 3 || client.Height < 3)
            return false;

        var topLeft = new NativeMethods.NativePoint { X = client.Left, Y = client.Top };
        var bottomRight = new NativeMethods.NativePoint { X = client.Right, Y = client.Bottom };
        if (!NativeMethods.ClientToScreen(hwnd, ref topLeft) ||
            !NativeMethods.ClientToScreen(hwnd, ref bottomRight))
            return false;

        bounds = DrawingRectangle.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
        return bounds.Width >= 3 && bounds.Height >= 3;
    }

    private static bool TryDescribe(IntPtr hwnd, uint currentPid, out CapturableWindow? window)
    {
        window = null;
        if (!NativeMethods.IsWindowVisible(hwnd))
            return false;
        if (NativeMethods.GetWindow(hwnd, NativeMethods.GwOwner) != IntPtr.Zero)
            return false;

        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle).ToInt64();
        var toolWindow = (exStyle & NativeMethods.WsExToolWindow) != 0;
        var appWindow = (exStyle & NativeMethods.WsExAppWindow) != 0;
        if (toolWindow && !appWindow)
            return false;

        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DwmwaCloaked, out int cloaked, sizeof(int)) == 0 &&
            cloaked != 0)
            return false;

        var length = NativeMethods.GetWindowTextLength(hwnd);
        if (length <= 0)
            return false;

        var title = new StringBuilder(length + 1);
        if (NativeMethods.GetWindowText(hwnd, title, title.Capacity) <= 0)
            return false;

        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == currentPid)
            return false;

        var processName = ReadProcessName(pid);
        if (string.Equals(title.ToString(), "VelvetShot", StringComparison.OrdinalIgnoreCase))
            return false;

        window = new CapturableWindow
        {
            Handle = hwnd,
            Title = title.ToString(),
            ProcessName = processName,
            IsBrowser = BrowserProcesses.Contains(processName)
        };
        return true;
    }

    private static string ReadProcessName(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static int MarshalSize<T>() => System.Runtime.InteropServices.Marshal.SizeOf<T>();
}
