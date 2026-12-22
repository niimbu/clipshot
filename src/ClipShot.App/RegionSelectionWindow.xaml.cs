using Cursors = System.Windows.Input.Cursors;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClipShot.Services;
using Point = System.Windows.Point;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Brushes = System.Windows.Media.Brushes;
using DrawingPoint = System.Drawing.Point;
using DrawingRectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace ClipShot;

public partial class RegionSelectionWindow : Window
{
    private readonly RegionCaptureSession _session;
    private readonly Screen _screen;
    private readonly double _dimOpacity;
    private readonly string? _hint;
    private readonly ShortcutChord _cancelChord;
    private readonly ShortcutChord _squareChord;
    private readonly ShortcutChord _fullPageChord;
    private bool _isSelecting;
    private Rect? _hole;
    private DrawingRectangle? _selection;

    internal Screen TargetScreen => _screen;

    internal RegionSelectionWindow(
        RegionCaptureSession session,
        Screen screen,
        BitmapSource screenshot,
        double dimOpacity = 0.45,
        string? hint = null)
    {
        InitializeComponent();
        _session = session;
        _screen = screen;
        ScreenshotImage.Source = screenshot;
        _dimOpacity = Math.Clamp(dimOpacity, 0, 0.9);
        _hint = hint;
        var settings = AppSettings.Load();
        _cancelChord = AppShortcuts.Get(settings, ShortcutId.OverlayCancel);
        _squareChord = AppShortcuts.Get(settings, ShortcutId.OverlayConstrain);
        _fullPageChord = AppShortcuts.Get(settings, ShortcutId.OverlayFullPage);
        ApplyDimStyle();
        DisplayLayout.Attach(this, screen.Bounds);
        var recording = IsRecordingHint();
        var action = recording ? "Drag to record" : "Drag to select";
        HintText.Text = recording
            ? $"{action}  ·  Wheel to scroll  ·  {AppShortcuts.Format(_squareChord, hold: true)} for square  ·  {AppShortcuts.Format(_cancelChord)} cancels"
            : $"{action}  ·  Wheel to scroll  ·  {AppShortcuts.Format(_squareChord, hold: true)} for square  ·  Space copies  ·  Full page after select  ·  {AppShortcuts.Format(_cancelChord)} cancels";
        FullPageButton.Content = "Full page";
        FullPageButton.ToolTip = $"Capture the whole scrollable page ({AppShortcuts.Format(_fullPageChord)})";
        CaptureButton.ToolTip = "Open the visible selection in the editor (Enter)";
    }

    private bool IsRecordingHint() =>
        _session.BoundsOnly ||
        (!string.IsNullOrWhiteSpace(_hint) && _hint.Contains("record", StringComparison.OrdinalIgnoreCase));

    internal void ExcludeFromCapture()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            NativeMethods.SetWindowDisplayAffinity(hwnd, NativeMethods.WdaExcludeFromCapture);
    }

    internal void SetScreenshot(BitmapSource screenshot) => ScreenshotImage.Source = screenshot;

    internal bool IsSquareModifierHeld() => IsSquareModifier();

    internal void SetScrollPassthrough(bool passthrough, bool hide)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetClickThrough(hwnd, passthrough);
        if (hide)
            Visibility = passthrough ? Visibility.Hidden : Visibility.Visible;
        else if (Visibility != Visibility.Visible)
            Visibility = Visibility.Visible;
    }

    internal void RestoreSelectionCapture()
    {
        if (!_isSelecting)
            return;

        SelectionCanvas.CaptureMouse();
        Cursor = Cursors.Cross;
    }

    internal void ApplyDimStyle()
    {
        DimOverlay.Fill = Brushes.Black;
        DimOverlay.Opacity = _dimOpacity;
        DimOverlay.Visibility = Visibility.Visible;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        RefreshDimOverlay(null);
        Activate();
        Focus();
    }

    private void Window_ContentRendered(object? sender, EventArgs e) => RefreshDimOverlay(_hole);

    private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e) =>
        ShowSelection(_selection);

    internal void ShowSelection(DrawingRectangle? virtualPixels)
    {
        _selection = virtualPixels;
        if (virtualPixels is not { } pixels)
        {
            SelectionShade.Visibility = Visibility.Collapsed;
            SelectionRect.Visibility = Visibility.Collapsed;
            SizeBadge.Visibility = Visibility.Collapsed;
            ActionBar.Visibility = Visibility.Collapsed;
            HintBorder.Visibility = Visibility.Visible;
            RefreshDimOverlay(null);
            return;
        }

        HintBorder.Visibility = Visibility.Collapsed;
        var intersection = DrawingRectangle.Intersect(pixels, _screen.Bounds);
        if (intersection.Width < 1 || intersection.Height < 1)
        {
            SelectionShade.Visibility = Visibility.Collapsed;
            SelectionRect.Visibility = Visibility.Collapsed;
            SizeBadge.Visibility = Visibility.Collapsed;
            ActionBar.Visibility = Visibility.Collapsed;
            RefreshDimOverlay(null);
            return;
        }

        Rect bounds;
        if (TryToLocal(new DrawingPoint(intersection.Left, intersection.Top), out var topLeft) &&
            TryToLocal(new DrawingPoint(intersection.Right, intersection.Bottom), out var bottomRight))
        {
            bounds = new Rect(topLeft, bottomRight);
        }
        else
        {
            var width = Math.Max(1, ActualWidth);
            var height = Math.Max(1, ActualHeight);
            bounds = new Rect(
                (intersection.Left - _screen.Bounds.Left) / (double)_screen.Bounds.Width * width,
                (intersection.Top - _screen.Bounds.Top) / (double)_screen.Bounds.Height * height,
                intersection.Width / (double)_screen.Bounds.Width * width,
                intersection.Height / (double)_screen.Bounds.Height * height);
        }

        UpdateChrome(bounds, pixels.Width, pixels.Height);
    }

    private void RefreshDimOverlay(Rect? hole)
    {
        var width = Math.Max(RootGrid.ActualWidth, SelectionCanvas.ActualWidth);
        var height = Math.Max(RootGrid.ActualHeight, SelectionCanvas.ActualHeight);
        if (width < 1 || height < 1)
        {
            DisplayLayout.GetMonitorDpi(_screen.Bounds, out var dpiX, out var dpiY);
            width = Math.Max(width, Width > 1 ? Width : DisplayLayout.ToDip(_screen.Bounds.Width, dpiX));
            height = Math.Max(height, Height > 1 ? Height : DisplayLayout.ToDip(_screen.Bounds.Height, dpiY));
        }

        _hole = hole;
        var geometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
        geometry.Children.Add(new RectangleGeometry(new Rect(0, 0, width, height)));
        if (hole is { Width: > 0, Height: > 0 } selection)
            geometry.Children.Add(new RectangleGeometry(selection));

        geometry.Freeze();
        DimOverlay.Data = geometry;
        ApplyDimStyle();
    }

    private void CaptureButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _session.ConfirmSelection();
    }

    private void FullPageButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _session.StartFullPage();
    }

    private void SelectionCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_session.FullPageInFlight)
            return;

        _isSelecting = true;
        HintBorder.Visibility = Visibility.Collapsed;
        _session.BeginDrag(ToVirtualPixel(e.GetPosition(SelectionCanvas)));
        SelectionCanvas.CaptureMouse();
        Cursor = Cursors.Cross;
    }

    private void SelectionCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isSelecting)
            return;

        _session.DragMove(ToVirtualPixel(e.GetPosition(SelectionCanvas)), IsSquareModifier());
    }

    private void SelectionCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSelecting)
            return;

        _isSelecting = false;
        SelectionCanvas.ReleaseMouseCapture();
        _session.DragEnd(ToVirtualPixel(e.GetPosition(SelectionCanvas)), IsSquareModifier());
    }

    private void UpdateChrome(Rect bounds, int pixelWidth, int pixelHeight)
    {
        RefreshDimOverlay(bounds);

        SelectionShade.Visibility = Visibility.Visible;
        Canvas.SetLeft(SelectionShade, bounds.Left - 1);
        Canvas.SetTop(SelectionShade, bounds.Top - 1);
        SelectionShade.Width = bounds.Width + 2;
        SelectionShade.Height = bounds.Height + 2;

        SelectionRect.Visibility = Visibility.Visible;
        Canvas.SetLeft(SelectionRect, bounds.Left);
        Canvas.SetTop(SelectionRect, bounds.Top);
        SelectionRect.Width = bounds.Width;
        SelectionRect.Height = bounds.Height;

        SizeText.Text = $"{pixelWidth} × {pixelHeight}";
        SizeBadge.Visibility = Visibility.Visible;
        HintBorder.Visibility = Visibility.Collapsed;
        PositionSizeBadge(bounds);
        UpdateActionBar(bounds);
    }

    private void UpdateActionBar(Rect bounds)
    {
        if (!_session.SelectionLocked || _session.BoundsOnly || _session.FullPageInFlight)
        {
            ActionBar.Visibility = Visibility.Collapsed;
            return;
        }

        ActionBar.Visibility = Visibility.Visible;
        ActionBar.UpdateLayout();
        var canvasWidth = Math.Max(RootGrid.ActualWidth, ActualWidth);
        var canvasHeight = Math.Max(RootGrid.ActualHeight, ActualHeight);
        var barWidth = Math.Max(ActionBar.ActualWidth, 190);
        var barHeight = Math.Max(ActionBar.ActualHeight, 40);
        var left = Clamp(bounds.Left + (bounds.Width - barWidth) / 2, 10, canvasWidth - barWidth - 10);
        var top = bounds.Bottom + 10;
        if (top + barHeight > canvasHeight - 10)
            top = bounds.Top - barHeight - 10;
        if (top < 10)
            top = Clamp(bounds.Bottom - barHeight - 10, 10, Math.Max(10, canvasHeight - barHeight - 10));

        ActionBar.Margin = new Thickness(left, top, 0, 0);
    }

    private void PositionSizeBadge(Rect bounds)
    {
        SizeBadge.UpdateLayout();
        var canvasWidth = Math.Max(SelectionCanvas.ActualWidth, RootGrid.ActualWidth);
        var canvasHeight = Math.Max(SelectionCanvas.ActualHeight, RootGrid.ActualHeight);
        var badgeWidth = SizeBadge.ActualWidth;
        var badgeHeight = SizeBadge.ActualHeight;
        var badgeLeft = Clamp(bounds.Left + (bounds.Width - badgeWidth) / 2, 10, canvasWidth - badgeWidth - 10);
        var badgeTop = bounds.Top - badgeHeight - 10;
        if (badgeTop < 10)
            badgeTop = Clamp(bounds.Top + 10, 10, Math.Max(10, canvasHeight - badgeHeight - 10));

        Canvas.SetLeft(SizeBadge, badgeLeft);
        Canvas.SetTop(SizeBadge, badgeTop);
    }

    private DrawingPoint ToVirtualPixel(Point local)
    {
        if (PresentationSource.FromVisual(SelectionCanvas) is not null)
        {
            var screen = SelectionCanvas.PointToScreen(local);
            return new DrawingPoint((int)Math.Round(screen.X), (int)Math.Round(screen.Y));
        }

        var width = Math.Max(1, SelectionCanvas.ActualWidth);
        var height = Math.Max(1, SelectionCanvas.ActualHeight);
        var x = _screen.Bounds.Left + local.X / width * _screen.Bounds.Width;
        var y = _screen.Bounds.Top + local.Y / height * _screen.Bounds.Height;
        return new DrawingPoint((int)Math.Round(x), (int)Math.Round(y));
    }

    private bool TryToLocal(DrawingPoint pixel, out Point local)
    {
        local = default;
        if (PresentationSource.FromVisual(SelectionCanvas) is null)
            return false;

        local = SelectionCanvas.PointFromScreen(new Point(pixel.X, pixel.Y));
        return true;
    }

    private bool IsSquareModifier() => AppShortcuts.IsHoldDown(_squareChord);

    private static double Clamp(double value, double min, double max)
    {
        if (max < min)
            return min;
        return Math.Clamp(value, min, max);
    }

    private void SelectionCanvas_MouseRightButtonDown(object sender, MouseButtonEventArgs e) =>
        _session.Cancel();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource source)
            source.AddHook(WheelHook);
        ExcludeFromCapture();
    }

    private IntPtr WheelHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg is not (NativeMethods.WmMouseWheel or NativeMethods.WmMouseHWheel))
            return IntPtr.Zero;

        var delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
        _session.ScrollUnderlying(delta, horizontal: msg == NativeMethods.WmMouseHWheel);
        handled = true;
        return IntPtr.Zero;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (AppShortcuts.Matches(e, _cancelChord))
        {
            _session.Cancel();
            e.Handled = true;
            return;
        }

        if (_session.BoundsOnly || !_session.SelectionLocked || _session.FullPageInFlight)
            return;

        if (AppShortcuts.Matches(e, _fullPageChord))
        {
            _session.StartFullPage();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Return && Keyboard.Modifiers == ModifierKeys.None)
        {
            _session.ConfirmSelection();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None)
        {
            _session.CopySelection();
            e.Handled = true;
        }
    }
}
