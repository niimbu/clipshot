using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ClipShot.Services;

/// <summary>
/// Scrolls the page under a selected region and stitches one tall image of that width.
/// </summary>
internal static class FullPageCapture
{
    /// <summary>Hard stop so a stitch cannot become an unbounded page.</summary>
    internal const int MaxHeight = 12000;
    internal const int MaxFrames = 40;
    internal const int MaxPixels = 20_000_000;
    internal const int MaxScrollToEdge = 80;
    private const int WheelNotch = 120;
    private const int SettleMs = 140;
    private const double SameFrameThreshold = 8;
    private const double MatchThreshold = 22;

    internal static async Task<BitmapSource?> CaptureAsync(
        CaptureService captureService,
        IntPtr hwnd,
        DrawingRectangle region,
        DrawingRectangle monitorBounds,
        Func<bool> cancelled,
        Action hideChrome,
        Action showChrome,
        Action<string> setStatus)
    {
        if (hwnd == IntPtr.Zero || region.Width < 3 || region.Height < 3)
            return null;

        NativeMethods.GetCursorPos(out var originalCursor);
        var target = new NativeMethods.NativePoint
        {
            X = region.Left + region.Width / 2,
            Y = region.Top + region.Height / 2
        };

        try
        {
            FocusTarget(hwnd, target);
            setStatus("Scrolling to the top of the page");
            await ScrollToEdgeAsync(captureService, hwnd, region, target, scrollUp: true, cancelled, hideChrome, showChrome)
                .ConfigureAwait(true);
            if (cancelled())
                return null;

            hideChrome();
            await Task.Delay(16).ConfigureAwait(true);
            var first = CropRegion(captureService.CaptureDesktop(), region);
            showChrome();
            if (cancelled())
                return null;

            var stitch = new Stitch(first);
            var previous = first;
            var firstHeight = first.Height;
            var notches = Math.Clamp(region.Height / 90, 3, 8);
            var stagnant = 0;
            var matchMisses = 0;
            var attempts = 0;
            var sawMotion = false;
            var hitLimit = stitch.AtLimit;

            for (var frameIndex = 1; !hitLimit && frameIndex < MaxFrames && attempts < MaxFrames * 2; frameIndex++)
            {
                attempts++;
                if (cancelled())
                    return null;
                if (stitch.AtLimit)
                {
                    hitLimit = true;
                    break;
                }

                setStatus($"Capturing full page  ·  {stitch.Height} px");
                await ScrollAsync(hwnd, target, -WheelNotch * notches, cancelled).ConfigureAwait(true);
                if (cancelled())
                    return null;

                hideChrome();
                await Task.Delay(16).ConfigureAwait(true);
                var next = CropRegion(captureService.CaptureDesktop(), region);
                showChrome();

                if (cancelled())
                    return null;

                if (MeanAbsDiff(previous, next) <= SameFrameThreshold)
                {
                    var stillFirstFrame = stitch.Height <= firstHeight;
                    if (stagnant == 0)
                    {
                        await ScrollWithKeyAsync(hwnd, target, NativeMethods.VkNext, cancelled).ConfigureAwait(true);
                        stagnant++;
                        frameIndex--;
                        continue;
                    }

                    if (stagnant == 1 && notches < 10)
                    {
                        notches = Math.Min(10, notches + 3);
                        stagnant++;
                        frameIndex--;
                        continue;
                    }

                    // A long page that did not move on the first wheel still needs
                    // another focused Page Down / wheel before we treat this as the end.
                    if (stillFirstFrame && stagnant < 4)
                    {
                        FocusTarget(hwnd, target);
                        if (stagnant == 2)
                            await ScrollWithKeyAsync(hwnd, target, NativeMethods.VkNext, cancelled).ConfigureAwait(true);
                        else
                            await ScrollAsync(hwnd, target, -WheelNotch * Math.Max(notches, 6), cancelled).ConfigureAwait(true);
                        stagnant++;
                        frameIndex--;
                        continue;
                    }

                    break;
                }

                sawMotion = true;
                stagnant = 0;
                if (!TryAppend(stitch, previous, next, out var shift, out var matchError))
                {
                    matchMisses++;
                    if (notches > 2)
                    {
                        notches = Math.Max(2, notches / 2);
                        await ScrollAsync(hwnd, target, WheelNotch * Math.Max(1, notches), cancelled).ConfigureAwait(true);
                        frameIndex--;
                        continue;
                    }

                    // Do not finish a full-page capture on a failed first append.
                    if (stitch.Height <= firstHeight && matchMisses < 6)
                    {
                        FocusTarget(hwnd, target);
                        await ScrollWithKeyAsync(hwnd, target, NativeMethods.VkNext, cancelled).ConfigureAwait(true);
                        notches = Math.Clamp(region.Height / 90, 3, 8);
                        frameIndex--;
                        continue;
                    }

                    break;
                }

                matchMisses = 0;
                if (stitch.AtLimit)
                {
                    hitLimit = true;
                    break;
                }

                if (shift > region.Height * 0.72 && notches > 2)
                    notches--;
                else if (shift < region.Height * 0.18 && matchError < MatchThreshold && notches < 10)
                    notches++;

                previous = next;
            }

            if (cancelled())
                return null;

            if (sawMotion && stitch.Height <= firstHeight)
                throw new InvalidOperationException("The page moved, but VelvetShot could not stitch it.");

            if (hitLimit || stitch.AtLimit)
                setStatus($"Stopped at length limit  ·  {stitch.Height} px");

            return RegionCaptureSession.WithMonitorDpi(stitch.ToBitmap(), monitorBounds);
        }
        finally
        {
            NativeMethods.ReleaseFullPageInjectedKeys();
            NativeMethods.SetCursorPos(originalCursor.X, originalCursor.Y);
        }
    }

    private static async Task ScrollToEdgeAsync(
        CaptureService captureService,
        IntPtr hwnd,
        DrawingRectangle region,
        NativeMethods.NativePoint target,
        bool scrollUp,
        Func<bool> cancelled,
        Action hideChrome,
        Action showChrome)
    {
        hideChrome();
        await Task.Delay(16).ConfigureAwait(true);
        var previous = CropRegion(captureService.CaptureDesktop(), region);
        showChrome();

        var delta = (scrollUp ? WheelNotch : -WheelNotch) * 8;
        var retriedFocus = false;
        for (var i = 0; i < MaxScrollToEdge; i++)
        {
            if (cancelled())
                return;

            await ScrollAsync(hwnd, target, delta, cancelled).ConfigureAwait(true);
            hideChrome();
            await Task.Delay(16).ConfigureAwait(true);
            var next = CropRegion(captureService.CaptureDesktop(), region);
            showChrome();
            if (MeanAbsDiff(previous, next) <= SameFrameThreshold)
            {
                if (!retriedFocus)
                {
                    retriedFocus = true;
                    FocusTarget(hwnd, target);
                    await ScrollAsync(hwnd, target, delta, cancelled).ConfigureAwait(true);
                    await ScrollWithKeyAsync(hwnd, target, NativeMethods.VkHome, cancelled, control: true)
                        .ConfigureAwait(true);
                    hideChrome();
                    await Task.Delay(16).ConfigureAwait(true);
                    next = CropRegion(captureService.CaptureDesktop(), region);
                    showChrome();
                    if (MeanAbsDiff(previous, next) <= SameFrameThreshold)
                        return;
                }
                else
                {
                    return;
                }
            }

            previous = next;
        }
    }

    private static async Task ScrollAsync(
        IntPtr hwnd,
        NativeMethods.NativePoint target,
        int delta,
        Func<bool> cancelled)
    {
        if (cancelled() || delta == 0)
            return;

        FocusTarget(hwnd, target);
        NativeMethods.SendMouseWheel(delta, horizontal: false);
        NativeMethods.PostMouseWheel(hwnd, delta, target.X, target.Y);
        await Task.Delay(SettleMs).ConfigureAwait(true);
    }

    private static async Task ScrollWithKeyAsync(
        IntPtr hwnd,
        NativeMethods.NativePoint target,
        int virtualKey,
        Func<bool> cancelled,
        bool control = false)
    {
        if (cancelled())
            return;

        FocusTarget(hwnd, target);
        NativeMethods.SendVirtualKey(virtualKey, control);
        await Task.Delay(SettleMs).ConfigureAwait(true);
    }

    private static void FocusTarget(IntPtr hwnd, NativeMethods.NativePoint target)
    {
        NativeMethods.SetCursorPos(target.X, target.Y);
        if (hwnd != IntPtr.Zero)
            NativeMethods.ForceForegroundWindow(hwnd);

        NativeMethods.SetCursorPos(target.X, target.Y);
    }

    private static Frame CropRegion(DesktopCapture desktop, DrawingRectangle region)
    {
        var crop = RegionCaptureSession.Crop(desktop.Image, desktop.Bounds, region);
        return Frame.FromBitmap(crop);
    }

    private static bool TryAppend(Stitch stitch, Frame previous, Frame next, out int shift, out double matchError)
    {
        if (!TryFindShift(previous, next, out shift, out matchError, out var footer))
            return false;

        stitch.Append(next, shift, footer);
        return true;
    }

    private static bool TryFindShift(
        Frame previous,
        Frame next,
        out int shift,
        out double error,
        out int footer)
    {
        shift = 0;
        error = double.MaxValue;
        footer = 0;
        if (previous.Width != next.Width || previous.Height != next.Height)
            return false;

        FindStaticBands(previous, next, out var header, out footer);
        var usable = previous.Height - header - footer;
        if (usable < 48)
        {
            header = 0;
            footer = 0;
            usable = previous.Height;
        }

        var minOverlap = Math.Clamp(usable / 8, 12, 32);
        var maxShift = usable - minOverlap;
        if (maxShift < 1)
            return false;

        var columns = SampleColumns(previous.Width);
        for (var candidate = 1; candidate <= maxShift; candidate++)
        {
            var rows = usable - candidate;
            double sum = 0;
            var count = 0;
            for (var row = 0; row < rows; row += 2)
            {
                var prevY = header + candidate + row;
                var nextY = header + row;
                foreach (var x in columns)
                {
                    sum += PixelDiff(previous, next, x, prevY, nextY);
                    count++;
                }
            }

            if (count == 0)
                continue;

            var avg = sum / count;
            if (avg < error)
            {
                error = avg;
                shift = candidate;
            }
        }

        return shift > 0 && error <= MatchThreshold;
    }

    /// <summary>
    /// Browser tabs and toolbars sit in the client crop and do not scroll with
    /// the document. Those rows stay nearly identical between frames.
    /// </summary>
    private static void FindStaticBands(Frame previous, Frame next, out int header, out int footer)
    {
        header = 0;
        footer = 0;
        var maxBand = Math.Max(0, previous.Height / 3);
        var columns = SampleColumns(previous.Width);
        while (header < maxBand && RowMeanDiff(previous, next, header, columns) <= SameFrameThreshold)
            header++;
        while (footer < maxBand &&
               RowMeanDiff(previous, next, previous.Height - 1 - footer, columns) <= SameFrameThreshold)
            footer++;
    }

    private static double RowMeanDiff(Frame left, Frame right, int y, int[] columns)
    {
        if (y < 0 || y >= left.Height || columns.Length == 0)
            return double.MaxValue;

        double sum = 0;
        foreach (var x in columns)
            sum += PixelDiff(left, right, x, y, y);
        return sum / columns.Length;
    }

    private static double MeanAbsDiff(Frame left, Frame right)
    {
        if (left.Width != right.Width || left.Height != right.Height)
            return double.MaxValue;

        var columns = SampleColumns(left.Width);
        double sum = 0;
        var count = 0;
        for (var y = 0; y < left.Height; y += 3)
        {
            foreach (var x in columns)
            {
                sum += PixelDiff(left, right, x, y, y);
                count++;
            }
        }

        return count == 0 ? double.MaxValue : sum / count;
    }

    private static int[] SampleColumns(int width)
    {
        var count = Math.Clamp(width / 24, 6, 18);
        var columns = new int[count];
        for (var i = 0; i < count; i++)
            columns[i] = Math.Clamp((i + 1) * width / (count + 1), 0, width - 1);
        return columns;
    }

    private static int PixelDiff(Frame left, Frame right, int x, int leftY, int rightY)
    {
        var li = (leftY * left.Width + x) * 4;
        var ri = (rightY * right.Width + x) * 4;
        return Math.Abs(left.Pixels[li] - right.Pixels[ri]) +
               Math.Abs(left.Pixels[li + 1] - right.Pixels[ri + 1]) +
               Math.Abs(left.Pixels[li + 2] - right.Pixels[ri + 2]);
    }

    private sealed class Frame
    {
        public required int Width { get; init; }
        public required int Height { get; init; }
        public required byte[] Pixels { get; init; }

        public static Frame FromBitmap(BitmapSource source)
        {
            BitmapSource bgra = source.Format == PixelFormats.Bgra32
                ? source
                : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var stride = bgra.PixelWidth * 4;
            var pixels = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(pixels, stride, 0);
            return new Frame { Width = bgra.PixelWidth, Height = bgra.PixelHeight, Pixels = pixels };
        }
    }

    private sealed class Stitch
    {
        private readonly int _width;
        private readonly List<byte[]> _rows = new();

        public Stitch(Frame first)
        {
            _width = first.Width;
            var limit = RowLimit(_width);
            for (var y = 0; y < first.Height && _rows.Count < limit; y++)
                _rows.Add(CopyRow(first, y));
        }

        public int Width => _width;
        public int Height => _rows.Count;
        public bool AtLimit => _rows.Count >= RowLimit(_width);

        public void Append(Frame next, int shift, int footer = 0)
        {
            footer = Math.Clamp(footer, 0, next.Height);
            if (footer > 0 && _rows.Count > footer)
                _rows.RemoveRange(_rows.Count - footer, footer);

            var end = next.Height - footer;
            var start = Math.Clamp(end - shift, 0, end);
            var limit = RowLimit(_width);
            for (var y = start; y < end && _rows.Count < limit; y++)
                _rows.Add(CopyRow(next, y));
            for (var y = end; y < next.Height && _rows.Count < limit; y++)
                _rows.Add(CopyRow(next, y));
        }

        private static int RowLimit(int width)
        {
            var byPixels = width > 0 ? Math.Max(1, MaxPixels / width) : MaxHeight;
            return Math.Min(MaxHeight, byPixels);
        }

        public BitmapSource ToBitmap()
        {
            var height = Math.Max(1, _rows.Count);
            var stride = _width * 4;
            var pixels = new byte[stride * height];
            for (var y = 0; y < height; y++)
                Buffer.BlockCopy(_rows[y], 0, pixels, y * stride, stride);

            var bitmap = BitmapSource.Create(
                _width,
                height,
                96,
                96,
                PixelFormats.Bgra32,
                null,
                pixels,
                stride);
            bitmap.Freeze();
            return bitmap;
        }

        private byte[] CopyRow(Frame frame, int y)
        {
            var stride = _width * 4;
            var row = new byte[stride];
            Buffer.BlockCopy(frame.Pixels, y * frame.Width * 4, row, 0, stride);
            return row;
        }
    }
}

internal sealed class FullPageProgressWindow : Window
{
    private readonly TextBlock _label;

    public FullPageProgressWindow(string cancelHint)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        Focusable = false;
        Width = 420;
        Height = 48;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = System.Windows.Media.Brushes.Transparent;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        var border = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xE8, 0x21, 0x0E, 0x33)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x66, 0xC4, 0x24, 0xF9)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(16, 8, 16, 8)
        };
        _label = new TextBlock
        {
            Text = $"Capturing full page  ·  {cancelHint} cancels",
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF4, 0xEE, 0xFF)),
            FontSize = 12.5,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        };
        border.Child = _label;
        Content = border;
    }

    public void SetStatus(string text) => _label.Text = text;

    public void PlaceOn(DrawingRectangle monitorBounds)
    {
        DisplayLayout.GetMonitorDpi(monitorBounds, out var dpiX, out var dpiY);
        Left = DisplayLayout.ToDip(monitorBounds.Left, dpiX) +
               (DisplayLayout.ToDip(monitorBounds.Width, dpiX) - Width) / 2;
        Top = DisplayLayout.ToDip(monitorBounds.Top, dpiY) + 24;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            NativeMethods.SetWindowDisplayAffinity(hwnd, NativeMethods.WdaExcludeFromCapture);
    }
}
