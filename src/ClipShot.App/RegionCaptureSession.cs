using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClipShot.Services;
using DrawingPoint = System.Drawing.Point;
using DrawingRectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace ClipShot;

internal readonly record struct NormalizedRect(double Left, double Top, double Width, double Height);

internal sealed class RegionPick
{
    public required BitmapSource Image { get; init; }
    public BitmapSource? Background { get; init; }
    public NormalizedRect Fractions { get; init; }
    public required DrawingRectangle Cover { get; init; }
    public bool InPlace { get; init; }
    public bool CopyImmediately { get; init; }
}

/// <summary>
/// One overlay per display. The drag is stored in virtual-screen pixels so it can
/// cross monitors, then cropped from the stitched desktop capture.
/// </summary>
internal sealed class RegionCaptureSession
{
    private readonly CaptureService _captureService;
    private DesktopCapture _desktop;
    private readonly double _dimOpacity;
    private readonly string _hint;
    private readonly List<RegionSelectionWindow> _windows = new();
    private DispatcherFrame? _frame;
    private DrawingPoint _anchor;
    private DrawingPoint _lastDragPixel;
    private bool _dragging;
    private bool _done;
    private bool _boundsOnly;
    private bool _scrollInFlight;
    private bool _selectionLocked;
    private bool _fullPageInFlight;
    private bool _fullPageCancel;
    private int _pendingWheel;
    private bool _pendingHorizontal;
    private RegionPick? _pick;
    private bool _copyImmediately;
    private DrawingRectangle? _bounds;
    private DrawingRectangle? _lastSelection;
    private FullPageProgressWindow? _progress;

    public RegionCaptureSession(CaptureService captureService, DesktopCapture desktop, double dimOpacity, string? hint = null)
    {
        _captureService = captureService;
        _desktop = desktop;
        _dimOpacity = dimOpacity;
        _hint = hint ?? "Drag to select  ·  Shift for square  ·  Esc cancels";
    }

    internal bool BoundsOnly => _boundsOnly;
    internal bool SelectionLocked => _selectionLocked && !_dragging;
    internal bool FullPageInFlight => _fullPageInFlight;

    /// <summary>
    /// Same overlay as region capture, but returns the selected virtual-screen
    /// rectangle so recording can grab live frames instead of a still.
    /// </summary>
    public bool TrySelectBounds(out DrawingRectangle bounds)
    {
        bounds = default;
        _boundsOnly = true;
        if (!RunOverlay())
            return false;
        if (_bounds is not { Width: >= 2, Height: >= 2 } selected)
            return false;
        bounds = selected;
        return true;
    }

    public bool TrySelect(out RegionPick? pick)
    {
        pick = null;
        _boundsOnly = false;
        if (!RunOverlay())
            return false;
        pick = _pick;
        return _pick is not null;
    }

    private bool RunOverlay()
    {
        var screens = Screen.AllScreens;
        if (screens.Length == 0)
            return false;

        foreach (var screen in screens.OrderBy(screen => screen.Primary ? 0 : 1))
        {
            var image = WithMonitorDpi(Crop(_desktop.Image, _desktop.Bounds, screen.Bounds), screen.Bounds);
            var window = new RegionSelectionWindow(this, screen, image, _dimOpacity, _hint);
            _windows.Add(window);
        }

        try
        {
            // Do not use ShowDialog on the primary only — that leaves the other
            // displays unable to take a proper drag on mixed multi-monitor setups.
            _frame = new DispatcherFrame();
            foreach (var window in _windows)
            {
                window.Show();
                window.ApplyDimStyle();
                window.ExcludeFromCapture();
            }

            var active = Screen.FromPoint(System.Windows.Forms.Cursor.Position);
            var focus = _windows.FirstOrDefault(window => window.TargetScreen.DeviceName == active.DeviceName)
                        ?? _windows.FirstOrDefault(window => window.TargetScreen.Primary)
                        ?? _windows[0];
            focus.Activate();
            focus.Focus();

            Dispatcher.PushFrame(_frame);
            return _boundsOnly ? _bounds is not null : _pick is not null;
        }
        finally
        {
            CloseProgress();
            foreach (var window in _windows)
            {
                if (window.IsLoaded)
                    window.Close();
            }

            _frame = null;
        }
    }

    public void BeginDrag(DrawingPoint pixel)
    {
        if (_done || _fullPageInFlight)
            return;
        _selectionLocked = false;
        _anchor = pixel;
        _lastDragPixel = pixel;
        _dragging = true;
        Publish(null);
    }

    public void DragMove(DrawingPoint pixel, bool square)
    {
        if (!_dragging || _done || _fullPageInFlight)
            return;
        _lastDragPixel = pixel;
        Publish(MakeRect(Constrain(pixel, square)));
    }

    public void DragEnd(DrawingPoint pixel, bool square)
    {
        if (!_dragging || _done || _fullPageInFlight)
            return;
        _dragging = false;
        _lastDragPixel = pixel;
        var rect = MakeRect(Constrain(pixel, square));
        if (rect.Width < 3 || rect.Height < 3)
        {
            _selectionLocked = false;
            Publish(null);
            return;
        }

        if (_boundsOnly)
        {
            Finish(rect);
            return;
        }

        _selectionLocked = true;
        Publish(rect);
    }

    public void ConfirmSelection()
    {
        if (_done || _boundsOnly || _fullPageInFlight || !_selectionLocked)
            return;
        if (_lastSelection is not { Width: >= 3, Height: >= 3 } rect)
            return;
        _copyImmediately = false;
        Finish(rect);
    }

    public void CopySelection()
    {
        if (_done || _boundsOnly || _fullPageInFlight || !_selectionLocked)
            return;
        if (_lastSelection is not { Width: >= 3, Height: >= 3 } rect)
            return;
        _copyImmediately = true;
        Finish(rect);
    }

    public void StartFullPage()
    {
        if (_done || _boundsOnly || _fullPageInFlight || !_selectionLocked)
            return;
        if (_lastSelection is not { Width: >= 3, Height: >= 3 } rect)
            return;

        _ = CaptureFullPageAsync(rect);
    }

    public void Cancel()
    {
        if (_fullPageInFlight)
        {
            _fullPageCancel = true;
            return;
        }

        if (_done)
            return;
        _done = true;
        _dragging = false;
        _selectionLocked = false;
        _copyImmediately = false;
        _pick = null;
        _bounds = null;
        StopFrame();
    }

    /// <summary>
    /// Forward the wheel to the window under the pointer, then recapture so the
    /// overlay and the finished crop match the scrolled content.
    /// </summary>
    public void ScrollUnderlying(int delta, bool horizontal)
    {
        if (_done || _fullPageInFlight || delta == 0)
            return;

        if (_pendingHorizontal != horizontal)
            _pendingWheel = 0;
        _pendingHorizontal = horizontal;
        _pendingWheel += delta;
        if (_scrollInFlight)
            return;

        _ = ScrollAndRefreshAsync();
    }

    private async Task CaptureFullPageAsync(DrawingRectangle rect)
    {
        _fullPageInFlight = true;
        _fullPageCancel = false;
        var cancelChord = AppShortcuts.Get(AppSettings.Load(), ShortcutId.OverlayCancel);
        NativeMethods.WasVirtualKeyPressed(NativeMethods.VkRButton);
        NativeMethods.WasVirtualKeyPressed(KeyInterop.VirtualKeyFromKey(cancelChord.Key));
        var host = HostScreen(rect);

        try
        {
            while (_scrollInFlight && !_fullPageCancel)
                await Task.Delay(20);

            if (_fullPageCancel)
            {
                AbortFullPage();
                return;
            }

            SetOverlaysInteractive(false, hide: true);
            ShowProgress(host.Bounds, cancelChord);
            var image = await FullPageCapture.CaptureAsync(
                _captureService,
                rect,
                host.Bounds,
                () => _fullPageCancel || CancelRequested(cancelChord),
                hideChrome: HideCaptureChrome,
                showChrome: ShowCaptureChrome,
                setStatus: text => _progress?.SetStatus($"{text}  ·  {AppShortcuts.Format(cancelChord)} cancels"));

            CloseProgress();
            if (_fullPageCancel || image is null)
            {
                AbortFullPage();
                return;
            }

            _done = true;
            _selectionLocked = false;
            _pick = new RegionPick
            {
                Image = image,
                Cover = host.Bounds,
                InPlace = false,
                CopyImmediately = false
            };
            StopFrame();
        }
        catch (Exception)
        {
            AbortFullPage();
        }
        finally
        {
            CloseProgress();
            _fullPageInFlight = false;
            if (!_done)
            {
                SetOverlaysInteractive(true, hide: false);
                RestoreOverlayInput();
                if (_lastSelection is { } selection)
                    Publish(selection);
            }
        }
    }

    private void AbortFullPage()
    {
        _done = true;
        _dragging = false;
        _selectionLocked = false;
        _copyImmediately = false;
        _pick = null;
        _bounds = null;
        StopFrame();
    }

    private bool CancelRequested(ShortcutChord cancelChord)
    {
        if (_fullPageCancel)
            return true;

        if (NativeMethods.IsVirtualKeyDown(NativeMethods.VkRButton) ||
            NativeMethods.WasVirtualKeyPressed(NativeMethods.VkRButton))
        {
            _fullPageCancel = true;
            return true;
        }

        if (!ChordHeld(cancelChord) && !ChordPressed(cancelChord))
            return false;

        _fullPageCancel = true;
        return true;
    }

    private static bool ChordHeld(ShortcutChord chord)
    {
        if (chord.IsEmpty)
            return false;

        var vk = KeyInterop.VirtualKeyFromKey(chord.Key);
        if (vk == 0 || !NativeMethods.IsVirtualKeyDown(vk))
            return false;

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

    private static bool ChordPressed(ShortcutChord chord)
    {
        if (chord.IsEmpty)
            return false;

        var vk = KeyInterop.VirtualKeyFromKey(chord.Key);
        if (vk == 0 || !NativeMethods.WasVirtualKeyPressed(vk))
            return false;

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

    private void ShowProgress(DrawingRectangle monitorBounds, ShortcutChord cancelChord)
    {
        CloseProgress();
        _progress = new FullPageProgressWindow(AppShortcuts.Format(cancelChord));
        _progress.PlaceOn(monitorBounds);
        _progress.MouseRightButtonDown += (_, _) => _fullPageCancel = true;
        _progress.KeyDown += (_, e) =>
        {
            if (AppShortcuts.Matches(e, cancelChord))
                _fullPageCancel = true;
        };
        _progress.Show();
        _progress.Activate();
        _progress.Focus();
    }

    private void HideCaptureChrome()
    {
        if (_progress is { IsVisible: true })
            _progress.Hide();
    }

    private void ShowCaptureChrome()
    {
        if (_fullPageCancel || _progress is null)
            return;
        if (!_progress.IsVisible)
            _progress.Show();
        _progress.Activate();
    }

    private void CloseProgress()
    {
        if (_progress is null)
            return;
        try
        {
            _progress.Close();
        }
        catch (Exception)
        {
            // The overlay is closing anyway.
        }

        _progress = null;
    }

    private async Task ScrollAndRefreshAsync()
    {
        _scrollInFlight = true;
        try
        {
            while (!_done && !_fullPageInFlight && _pendingWheel != 0)
            {
                var delta = _pendingWheel;
                var horizontal = _pendingHorizontal;
                _pendingWheel = 0;

                // Hide every overlay so the wheel and the recapture hit the live
                // desktop. Click-through alone can still leave dimmed overlay pixels
                // in CopyFromScreen on some Windows builds.
                SetOverlaysInteractive(false, hide: true);
                try
                {
                    await Task.Delay(16);
                    NativeMethods.SendMouseWheel(delta, horizontal);
                    await Task.Delay(80);
                    if (_done || _fullPageInFlight)
                        break;
                    RecaptureDesktop();
                }
                finally
                {
                    if (!_done && !_fullPageInFlight)
                    {
                        SetOverlaysInteractive(true, hide: true);
                        RestoreOverlayInput();
                    }
                }
            }
        }
        catch (Exception)
        {
            // Keep the selection session alive if a wheel refresh fails.
        }
        finally
        {
            if (!_done && !_fullPageInFlight)
            {
                SetOverlaysInteractive(true, hide: false);
                RestoreOverlayInput();
            }

            _scrollInFlight = false;
        }
    }

    private void RecaptureDesktop()
    {
        try
        {
            _desktop = _captureService.CaptureDesktop();
        }
        catch (Exception)
        {
            return;
        }

        foreach (var window in _windows)
        {
            var image = WithMonitorDpi(Crop(_desktop.Image, _desktop.Bounds, window.TargetScreen.Bounds), window.TargetScreen.Bounds);
            window.SetScreenshot(image);
        }

        if (_dragging)
            Publish(MakeRect(Constrain(_lastDragPixel, SquareHeld())));
        else
            Publish(_lastSelection);
    }

    private bool SquareHeld() =>
        _windows.Count > 0 && _windows[0].IsSquareModifierHeld();

    private void SetOverlaysInteractive(bool interactive, bool hide)
    {
        foreach (var window in _windows)
            window.SetScrollPassthrough(!interactive, hide);
    }

    private void RestoreOverlayInput()
    {
        var active = Screen.FromPoint(System.Windows.Forms.Cursor.Position);
        var focus = _windows.FirstOrDefault(window => window.TargetScreen.DeviceName == active.DeviceName)
                    ?? _windows.FirstOrDefault(window => window.TargetScreen.Primary)
                    ?? _windows.FirstOrDefault();
        focus?.Activate();
        focus?.Focus();
        foreach (var window in _windows)
            window.RestoreSelectionCapture();
    }

    private void Finish(DrawingRectangle rect)
    {
        if (_scrollInFlight)
        {
            // Overlays may still be visible if a wheel refresh is between steps.
            // Hide them so the crop cannot include dimmed overlay pixels.
            SetOverlaysInteractive(false, hide: true);
            try { RecaptureDesktop(); }
            catch (Exception) { /* keep the last good capture */ }
        }

        if (_boundsOnly)
        {
            _done = true;
            _bounds = rect;
            StopFrame();
            return;
        }

        _done = true;
        _selectionLocked = false;
        var hits = Screen.AllScreens
            .Select(screen => (Screen: screen, Area: DrawingRectangle.Intersect(screen.Bounds, rect)))
            .Where(hit => hit.Area.Width > 0 && hit.Area.Height > 0)
            .OrderByDescending(hit => hit.Area.Width * (long)hit.Area.Height)
            .ToArray();
        if (hits.Length == 0)
        {
            _done = false;
            Cancel();
            return;
        }

        var host = hits[0].Screen;
        var crop = WithMonitorDpi(Crop(_desktop.Image, _desktop.Bounds, rect), host.Bounds);
        var contained = hits.Length == 1 && host.Bounds.Contains(rect);
        if (contained && host.Bounds.Width > 0 && host.Bounds.Height > 0)
        {
            _pick = new RegionPick
            {
                Image = crop,
                Background = WithMonitorDpi(Crop(_desktop.Image, _desktop.Bounds, host.Bounds), host.Bounds),
                Fractions = new NormalizedRect(
                    (rect.Left - host.Bounds.Left) / (double)host.Bounds.Width,
                    (rect.Top - host.Bounds.Top) / (double)host.Bounds.Height,
                    rect.Width / (double)host.Bounds.Width,
                    rect.Height / (double)host.Bounds.Height),
                Cover = host.Bounds,
                InPlace = true,
                CopyImmediately = _copyImmediately
            };
        }
        else
        {
            _pick = new RegionPick
            {
                Image = crop,
                Cover = host.Bounds,
                InPlace = false,
                CopyImmediately = _copyImmediately
            };
        }

        StopFrame();
    }

    private static Screen HostScreen(DrawingRectangle rect)
    {
        var hits = Screen.AllScreens
            .Select(screen => (Screen: screen, Area: DrawingRectangle.Intersect(screen.Bounds, rect)))
            .Where(hit => hit.Area.Width > 0 && hit.Area.Height > 0)
            .OrderByDescending(hit => hit.Area.Width * (long)hit.Area.Height)
            .ToArray();
        return hits.Length > 0 ? hits[0].Screen : Screen.PrimaryScreen ?? Screen.AllScreens[0];
    }

    private void StopFrame()
    {
        if (_frame is { } frame)
            frame.Continue = false;
    }

    private void Publish(DrawingRectangle? selection)
    {
        _lastSelection = selection;
        foreach (var window in _windows)
            window.ShowSelection(selection);
    }

    private DrawingPoint Constrain(DrawingPoint pixel, bool square)
    {
        if (!square)
            return pixel;

        var dx = pixel.X - _anchor.X;
        var dy = pixel.Y - _anchor.Y;
        var side = Math.Max(Math.Abs(dx), Math.Abs(dy));
        return new DrawingPoint(
            _anchor.X + Math.Sign(dx == 0 ? 1 : dx) * side,
            _anchor.Y + Math.Sign(dy == 0 ? 1 : dy) * side);
    }

    private DrawingRectangle MakeRect(DrawingPoint pixel)
    {
        var left = Math.Min(_anchor.X, pixel.X);
        var top = Math.Min(_anchor.Y, pixel.Y);
        var right = Math.Max(_anchor.X, pixel.X);
        var bottom = Math.Max(_anchor.Y, pixel.Y);
        left = Math.Clamp(left, _desktop.Bounds.Left, Math.Max(_desktop.Bounds.Left, _desktop.Bounds.Right - 1));
        top = Math.Clamp(top, _desktop.Bounds.Top, Math.Max(_desktop.Bounds.Top, _desktop.Bounds.Bottom - 1));
        right = Math.Clamp(right, left + 1, _desktop.Bounds.Right);
        bottom = Math.Clamp(bottom, top + 1, _desktop.Bounds.Bottom);
        return DrawingRectangle.FromLTRB(left, top, right, bottom);
    }

    internal static BitmapSource Crop(BitmapSource image, DrawingRectangle imageBounds, DrawingRectangle virtualRect)
    {
        var x = virtualRect.Left - imageBounds.Left;
        var y = virtualRect.Top - imageBounds.Top;
        var left = Math.Clamp(x, 0, Math.Max(0, image.PixelWidth - 1));
        var top = Math.Clamp(y, 0, Math.Max(0, image.PixelHeight - 1));
        var width = Math.Clamp(virtualRect.Width - Math.Max(0, left - x), 1, image.PixelWidth - left);
        var height = Math.Clamp(virtualRect.Height - Math.Max(0, top - y), 1, image.PixelHeight - top);
        var cropped = new CroppedBitmap(image, new Int32Rect(left, top, width, height));
        cropped.Freeze();
        return cropped;
    }

    /// <summary>
    /// Screen captures are physical pixels. Stamp the monitor DPI so WPF sizes the
    /// image in DIPs for that display instead of treating every pixel as 96 DPI.
    /// </summary>
    internal static BitmapSource WithMonitorDpi(BitmapSource source, DrawingRectangle monitorPixels)
    {
        DisplayLayout.GetMonitorDpi(monitorPixels, out var dpiX, out var dpiY);
        if (Math.Abs(source.DpiX - dpiX) < 0.5 && Math.Abs(source.DpiY - dpiY) < 0.5)
            return source;

        BitmapSource bgra = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var stride = bgra.PixelWidth * 4;
        var pixels = new byte[stride * bgra.PixelHeight];
        bgra.CopyPixels(pixels, stride, 0);
        var stamped = BitmapSource.Create(
            bgra.PixelWidth,
            bgra.PixelHeight,
            dpiX,
            dpiY,
            PixelFormats.Bgra32,
            null,
            pixels,
            stride);
        stamped.Freeze();
        return stamped;
    }
}
