using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace ClipShot.Services;

internal sealed class GlobalHotkeyManager : IDisposable
{
    public const int RegionHotkeyId = 1;
    public const int FullScreenHotkeyId = 2;
    public const int RecordHotkeyId = 3;
    public const int FullPageHotkeyId = 4;
    private const uint ModNoRepeat = 0x4000;
    private readonly IntPtr _windowHandle;

    public GlobalHotkeyManager(IntPtr windowHandle) => _windowHandle = windowHandle;

    public bool TryRegister(HotkeySettings settings, out string? error)
    {
        UnregisterAll();

        if (SameCombo(settings.RegionKey, settings.RegionModifiers, settings.FullScreenKey, settings.FullScreenModifiers) ||
            SameCombo(settings.RegionKey, settings.RegionModifiers, settings.RecordKey, settings.RecordModifiers) ||
            SameCombo(settings.FullScreenKey, settings.FullScreenModifiers, settings.RecordKey, settings.RecordModifiers) ||
            SameCombo(settings.FullPageKey, settings.FullPageModifiers, settings.RegionKey, settings.RegionModifiers) ||
            SameCombo(settings.FullPageKey, settings.FullPageModifiers, settings.FullScreenKey, settings.FullScreenModifiers) ||
            SameCombo(settings.FullPageKey, settings.FullPageModifiers, settings.RecordKey, settings.RecordModifiers))
        {
            error = "Region, full screen, recording, and full page must use different shortcuts.";
            return false;
        }

        var regionRegistered = TryRegisterOne(RegionHotkeyId, settings.RegionKey, settings.RegionModifiers, out var regionError);
        var fullScreenRegistered = TryRegisterOne(FullScreenHotkeyId, settings.FullScreenKey, settings.FullScreenModifiers, out var fullScreenError);
        var recordRegistered = TryRegisterOne(RecordHotkeyId, settings.RecordKey, settings.RecordModifiers, out var recordError);
        var fullPageRegistered = TryRegisterOne(FullPageHotkeyId, settings.FullPageKey, settings.FullPageModifiers, out var fullPageError);

        if (!regionRegistered && !fullScreenRegistered && !recordRegistered && !fullPageRegistered)
        {
            error = $"Region: {regionError} Full screen: {fullScreenError} Recording: {recordError} Full page: {fullPageError}";
            return false;
        }

        if (regionRegistered && fullScreenRegistered && recordRegistered && fullPageRegistered)
        {
            error = null;
            return true;
        }

        error =
            $"One shortcut could not be registered. Region: {regionError ?? "active"} Full screen: {fullScreenError ?? "active"} Recording: {recordError ?? "active"} Full page: {fullPageError ?? "active"}";
        return true;
    }

    private bool TryRegisterOne(int id, string keyName, int modifiers, out string? error)
    {
        if (!Enum.TryParse<Key>(keyName, out var key) || key == Key.None ||
            key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
                Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            error = $"“{keyName}” is not a supported shortcut key.";
            return false;
        }

        var virtualKey = KeyInterop.VirtualKeyFromKey(key);
        var nativeModifiers = (uint)modifiers | ModNoRepeat;
        if (!NativeMethods.RegisterHotKey(_windowHandle, id, nativeModifiers, (uint)virtualKey))
        {
            error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
            return false;
        }

        error = null;
        return true;
    }

    public void UnregisterAll()
    {
        NativeMethods.UnregisterHotKey(_windowHandle, RegionHotkeyId);
        NativeMethods.UnregisterHotKey(_windowHandle, FullScreenHotkeyId);
        NativeMethods.UnregisterHotKey(_windowHandle, RecordHotkeyId);
        NativeMethods.UnregisterHotKey(_windowHandle, FullPageHotkeyId);
    }

    public void Dispose() => UnregisterAll();

    private static bool SameCombo(string leftKey, int leftModifiers, string rightKey, int rightModifiers) =>
        string.Equals(leftKey, rightKey, StringComparison.OrdinalIgnoreCase) &&
        leftModifiers == rightModifiers;
}
