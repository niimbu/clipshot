using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ClipShot.Services;
using Brushes = System.Windows.Media.Brushes;
using DrawingPoint = System.Drawing.Point;
using DrawingRectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace ClipShot;

/// <summary>
/// Click-through dim that stays up while a region recording runs. The hole matches
/// the screenshot Region dim so the recorded area stays clear and usable.
/// </summary>
public partial class RecordingRegionDimWindow : Window
{
    private readonly Screen _screen;
    private readonly DrawingRectangle _selection;
    private readonly double _dimOpacity;

    internal RecordingRegionDimWindow(Screen screen, DrawingRectangle selection, double dimOpacity)
    {
        InitializeComponent();
        _screen = screen;
        _selection = selection;
        _dimOpacity = Math.Clamp(dimOpacity, 0, 0.9);
        ApplyDimStyle();
        DisplayLayout.Attach(this, screen.Bounds);
    }

    internal void ExcludeFromCapture()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        NativeMethods.SetWindowDisplayAffinity(hwnd, NativeMethods.WdaExcludeFromCapture);
        NativeMethods.SetClickThrough(hwnd, true);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e) => RefreshDim();

    private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e) => RefreshDim();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ExcludeFromCapture();
    }

    private void ApplyDimStyle()
    {
        DimOverlay.Fill = Brushes.Black;
        DimOverlay.Opacity = _dimOpacity;
        DimOverlay.Visibility = Visibility.Visible;
    }

    private void RefreshDim()
    {
        var width = Math.Max(RootGrid.ActualWidth, ActualWidth);
        var height = Math.Max(RootGrid.ActualHeight, ActualHeight);
        if (width < 1 || height < 1)
        {
            DisplayLayout.GetMonitorDpi(_screen.Bounds, out var dpiX, out var dpiY);
            width = Math.Max(width, DisplayLayout.ToDip(_screen.Bounds.Width, dpiX));
            height = Math.Max(height, DisplayLayout.ToDip(_screen.Bounds.Height, dpiY));
        }

        var hole = HoleOnThisScreen();
        var geometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
        geometry.Children.Add(new RectangleGeometry(new Rect(0, 0, width, height)));
        if (hole is { Width: > 0, Height: > 0 } selection)
        {
            geometry.Children.Add(new RectangleGeometry(selection));
            SelectionRect.Visibility = Visibility.Visible;
            SelectionRect.Margin = new Thickness(selection.Left, selection.Top, 0, 0);
            SelectionRect.Width = selection.Width;
            SelectionRect.Height = selection.Height;
        }
        else
        {
            SelectionRect.Visibility = Visibility.Collapsed;
        }

        geometry.Freeze();
        DimOverlay.Data = geometry;
        ApplyDimStyle();
    }

    private Rect? HoleOnThisScreen()
    {
        var intersection = DrawingRectangle.Intersect(_selection, _screen.Bounds);
        if (intersection.Width < 1 || intersection.Height < 1)
            return null;

        if (TryToLocal(new DrawingPoint(intersection.Left, intersection.Top), out var topLeft) &&
            TryToLocal(new DrawingPoint(intersection.Right, intersection.Bottom), out var bottomRight))
        {
            return new Rect(topLeft, bottomRight);
        }

        var width = Math.Max(1, ActualWidth);
        var height = Math.Max(1, ActualHeight);
        return new Rect(
            (intersection.Left - _screen.Bounds.Left) / (double)_screen.Bounds.Width * width,
            (intersection.Top - _screen.Bounds.Top) / (double)_screen.Bounds.Height * height,
            intersection.Width / (double)_screen.Bounds.Width * width,
            intersection.Height / (double)_screen.Bounds.Height * height);
    }

    private bool TryToLocal(DrawingPoint pixel, out System.Windows.Point local)
    {
        local = default;
        if (PresentationSource.FromVisual(this) is null)
            return false;

        local = PointFromScreen(new System.Windows.Point(pixel.X, pixel.Y));
        return true;
    }
}
