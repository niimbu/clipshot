using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ClipShot.Services;

public sealed class CapturableWindow
{
    public required IntPtr Handle { get; init; }
    public required string Title { get; init; }
    public required string AppName { get; init; }
    public required string ProcessName { get; init; }
    public bool IsBrowser { get; init; }
    public DrawingRectangle Bounds { get; init; }
    public uint ProcessId { get; init; }

    public string DisplayName =>
        string.IsNullOrWhiteSpace(Title) ||
        string.Equals(Title, AppName, StringComparison.CurrentCultureIgnoreCase)
            ? AppName
            : $"{AppName}  ·  {Title}";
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

    private static readonly Dictionary<string, string> FriendlyAppNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Google Chrome",
        ["msedge"] = "Microsoft Edge",
        ["firefox"] = "Firefox",
        ["brave"] = "Brave",
        ["opera"] = "Opera",
        ["vivaldi"] = "Vivaldi",
        ["iexplore"] = "Internet Explorer",
        ["waterfox"] = "Waterfox",
        ["librewolf"] = "LibreWolf",
        ["chromium"] = "Chromium",
        ["msedgewebview2"] = "Microsoft Edge",
        ["explorer"] = "File Explorer",
        ["notepad"] = "Notepad",
        ["wordpad"] = "WordPad",
        ["winword"] = "Word",
        ["excel"] = "Excel",
        ["powerpnt"] = "PowerPoint",
        ["outlook"] = "Outlook",
        ["onenote"] = "OneNote",
        ["code"] = "Visual Studio Code",
        ["devenv"] = "Visual Studio",
        ["slack"] = "Slack",
        ["discord"] = "Discord",
        ["teams"] = "Microsoft Teams",
        ["ms-teams"] = "Microsoft Teams",
        ["spotify"] = "Spotify",
        ["vlc"] = "VLC",
        ["photoshop"] = "Photoshop",
        ["acrobat"] = "Adobe Acrobat",
        ["acrord32"] = "Adobe Acrobat",
        ["calculatorapp"] = "Calculator",
        ["calc"] = "Calculator",
        ["mspaint"] = "Paint",
        ["photos"] = "Photos",
        ["applicationframehost"] = "Windows app"
    };

    private static readonly HashSet<string> SkippedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow",
        "ForegroundStaging",
        "DummyDWMListenerWindow",
        "EdgeUiInputTopWndClass",
        "NotifyIconOverflowWindow",
        "Windows.Internal.Shell.TabProxyWindow"
    };

    private static readonly HashSet<string> SkippedTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Program Manager",
        "Microsoft Text Input Application",
        "Windows Input Experience",
        "NVIDIA GeForce Overlay",
        "VelvetShot"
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

        return Deduplicate(windows)
            .OrderByDescending(window => window.IsBrowser)
            .ThenBy(window => window.AppName, StringComparer.CurrentCultureIgnoreCase)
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

        NativeMethods.ForceForegroundWindow(hwnd);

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

        var className = ReadClassName(hwnd);
        if (SkippedClasses.Contains(className))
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

        var titleBuffer = new StringBuilder(length + 1);
        if (NativeMethods.GetWindowText(hwnd, titleBuffer, titleBuffer.Capacity) <= 0)
            return false;

        var title = titleBuffer.ToString().Trim();
        if (title.Length == 0 || SkippedTitles.Contains(title))
            return false;

        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == currentPid)
            return false;

        var iconic = NativeMethods.IsIconic(hwnd);
        if (!TryReadBounds(hwnd, out var bounds))
            return false;
        if (!iconic && (bounds.Width < 80 || bounds.Height < 40))
            return false;

        var processName = ReadProcessName(pid);
        var appName = ResolveAppName(pid, processName, className);
        if (string.IsNullOrWhiteSpace(appName))
            appName = "App";

        window = new CapturableWindow
        {
            Handle = hwnd,
            Title = title,
            AppName = appName,
            ProcessName = processName,
            IsBrowser = BrowserProcesses.Contains(processName),
            Bounds = bounds,
            ProcessId = pid
        };
        return true;
    }

    private static IEnumerable<CapturableWindow> Deduplicate(List<CapturableWindow> windows)
    {
        var kept = new List<CapturableWindow>();
        foreach (var candidate in windows
                     .OrderByDescending(window => window.Bounds.Width * (long)window.Bounds.Height))
        {
            var duplicate = kept.Any(existing => IsDuplicate(existing, candidate));
            if (!duplicate)
                kept.Add(candidate);
        }

        return kept;
    }

    private static bool IsDuplicate(CapturableWindow left, CapturableWindow right)
    {
        if (left.Handle == right.Handle)
            return true;

        var sameApp = left.ProcessId == right.ProcessId ||
                      string.Equals(left.ProcessName, right.ProcessName, StringComparison.OrdinalIgnoreCase);
        if (!sameApp)
            return false;
        if (!string.Equals(left.Title, right.Title, StringComparison.CurrentCultureIgnoreCase))
            return false;

        return OverlapRatio(left.Bounds, right.Bounds) >= 0.7 ||
               left.Bounds == right.Bounds;
    }

    private static double OverlapRatio(DrawingRectangle left, DrawingRectangle right)
    {
        var overlap = DrawingRectangle.Intersect(left, right);
        if (overlap.Width <= 0 || overlap.Height <= 0)
            return 0;

        var overlapArea = overlap.Width * (double)overlap.Height;
        var smaller = Math.Min(
            left.Width * (double)left.Height,
            right.Width * (double)right.Height);
        return smaller <= 0 ? 0 : overlapArea / smaller;
    }

    private static bool TryReadBounds(IntPtr hwnd, out DrawingRectangle bounds)
    {
        bounds = default;
        if (NativeMethods.DwmGetWindowAttribute(
                hwnd,
                NativeMethods.DwmwaExtendedFrameBounds,
                out NativeMethods.NativeRect frame,
                MarshalSize<NativeMethods.NativeRect>()) == 0 &&
            frame.Width > 0 && frame.Height > 0)
        {
            bounds = DrawingRectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);
            return true;
        }

        if (!NativeMethods.GetWindowRect(hwnd, out var rect) || rect.Width <= 0 || rect.Height <= 0)
            return false;

        bounds = DrawingRectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return true;
    }

    private static string ResolveAppName(uint pid, string processName, string className)
    {
        if (string.Equals(className, "CabinetWClass", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(className, "ExploreWClass", StringComparison.OrdinalIgnoreCase))
            return "File Explorer";

        if (FriendlyAppNames.TryGetValue(processName, out var mapped))
            return mapped;

        var description = ReadFileDescription(pid);
        if (!string.IsNullOrWhiteSpace(description) &&
            !LooksLikeProcessName(description, processName))
            return description.Trim();

        if (!string.IsNullOrWhiteSpace(processName) &&
            FriendlyAppNames.TryGetValue(processName, out mapped))
            return mapped;

        return HumanizeProcessName(processName);
    }

    private static bool LooksLikeProcessName(string description, string processName) =>
        string.Equals(description.Replace(" ", string.Empty), processName, StringComparison.OrdinalIgnoreCase);

    private static string HumanizeProcessName(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return "App";

        var trimmed = processName.Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^4];
        if (trimmed.Length == 0)
            return "App";

        return char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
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

    private static string ReadFileDescription(uint pid)
    {
        try
        {
            var path = ReadProcessPath(pid);
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return string.Empty;

            var info = FileVersionInfo.GetVersionInfo(path);
            return info.FileDescription?.Trim() ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static string ReadProcessPath(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            var modulePath = process.MainModule?.FileName;
            if (!string.IsNullOrWhiteSpace(modulePath))
                return modulePath;
        }
        catch (Exception)
        {
            // Elevated or protected processes often refuse MainModule.
        }

        var handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero)
            return string.Empty;

        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : string.Empty;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static string ReadClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        return NativeMethods.GetClassName(hwnd, buffer, buffer.Capacity) > 0
            ? buffer.ToString()
            : string.Empty;
    }

    private static int MarshalSize<T>() => Marshal.SizeOf<T>();

    private const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint processAccess, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(
        IntPtr hProcess,
        int dwFlags,
        StringBuilder lpExeName,
        ref int lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);
}
