using System.Windows.Input;
using System.Windows.Media.Imaging;
using ClipShot.Services;
using DrawingRectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace ClipShot;

/// <summary>
/// Captures the full scrollable page of a chosen window or browser.
/// </summary>
internal static class FullPageWindowCapture
{
    public static async Task<BitmapSource?> CaptureAsync(CaptureService captureService, IntPtr hwnd)
    {
        if (!WindowCatalog.TryGetCaptureBounds(hwnd, out var region))
            return null;

        NativeMethods.ForceForegroundWindow(hwnd);
        await Task.Delay(80).ConfigureAwait(true);

        var host = Screen.FromHandle(hwnd);
        var monitorBounds = host.Bounds;
        region = DrawingRectangle.Intersect(region, monitorBounds);
        if (region.Width < 3 || region.Height < 3)
            region = DrawingRectangle.Intersect(region, System.Windows.Forms.SystemInformation.VirtualScreen);
        if (region.Width < 3 || region.Height < 3)
            return null;

        var cancelChord = AppShortcuts.Get(AppSettings.Load(), ShortcutId.OverlayCancel);
        var cancelled = false;
        NativeMethods.WasVirtualKeyPressed(NativeMethods.VkRButton);
        NativeMethods.WasVirtualKeyPressed(KeyInterop.VirtualKeyFromKey(cancelChord.Key));

        FullPageProgressWindow? progress = null;
        try
        {
            progress = new FullPageProgressWindow(AppShortcuts.Format(cancelChord));
            progress.PlaceOn(monitorBounds);
            progress.MouseRightButtonDown += (_, _) => cancelled = true;
            progress.KeyDown += (_, e) =>
            {
                if (AppShortcuts.Matches(e, cancelChord))
                    cancelled = true;
            };
            progress.Show();
            NativeMethods.ForceForegroundWindow(hwnd);

            return await FullPageCapture.CaptureAsync(
                captureService,
                hwnd,
                region,
                monitorBounds,
                () => cancelled || CancelRequested(cancelChord, ref cancelled),
                hideChrome: () =>
                {
                    // Windows 10 before 2004 cannot exclude the pill from the
                    // screenshot, so hide it only for the pixel capture.
                    if (progress is { IsVisible: true, ExcludedFromCapture: false })
                        progress.Hide();
                },
                showChrome: () =>
                {
                    if (cancelled || progress is null)
                        return;
                    if (!progress.IsVisible)
                        progress.Show();
                    NativeMethods.ForceForegroundWindow(hwnd);
                },
                setStatus: text => progress?.SetStatus($"{text}  ·  {AppShortcuts.Format(cancelChord)} cancels"));
        }
        finally
        {
            try { progress?.Close(); }
            catch (Exception) { /* capture is finishing anyway */ }
        }
    }

    private static bool CancelRequested(ShortcutChord cancelChord, ref bool cancelled)
    {
        if (cancelled)
            return true;

        if (NativeMethods.IsVirtualKeyDown(NativeMethods.VkRButton) ||
            NativeMethods.WasVirtualKeyPressed(NativeMethods.VkRButton))
        {
            cancelled = true;
            return true;
        }

        if (!ChordHeld(cancelChord) && !ChordPressed(cancelChord))
            return false;

        cancelled = true;
        return true;
    }

    private static bool ChordHeld(ShortcutChord chord)
    {
        if (chord.IsEmpty)
            return false;

        var vk = KeyInterop.VirtualKeyFromKey(chord.Key);
        if (vk == 0 || !NativeMethods.IsVirtualKeyDown(vk))
            return false;

        return ModifiersMatch(chord);
    }

    private static bool ChordPressed(ShortcutChord chord)
    {
        if (chord.IsEmpty)
            return false;

        var vk = KeyInterop.VirtualKeyFromKey(chord.Key);
        if (vk == 0 || !NativeMethods.WasVirtualKeyPressed(vk))
            return false;

        return ModifiersMatch(chord);
    }

    private static bool ModifiersMatch(ShortcutChord chord)
    {
        if (chord.Modifiers.HasFlag(ModifierKeys.Control) && !NativeMethods.IsVirtualKeyDown(NativeMethods.VkControl))
            return false;
        if (chord.Modifiers.HasFlag(ModifierKeys.Shift) && !NativeMethods.IsVirtualKeyDown(NativeMethods.VkShift))
            return false;
        if (chord.Modifiers.HasFlag(ModifierKeys.Alt) && !NativeMethods.IsVirtualKeyDown(NativeMethods.VkMenu))
            return false;
        if (chord.Modifiers.HasFlag(ModifierKeys.Windows) &&
            !NativeMethods.IsVirtualKeyDown(NativeMethods.VkLWin) &&
            !NativeMethods.IsVirtualKeyDown(NativeMethods.VkRWin))
            return false;
        return true;
    }
}
