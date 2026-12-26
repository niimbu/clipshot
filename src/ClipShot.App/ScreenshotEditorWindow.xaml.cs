using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Threading;
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Brushes = System.Windows.Media.Brushes;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Size = System.Windows.Size;
using Rectangle = System.Windows.Shapes.Rectangle;
using Path = System.Windows.Shapes.Path;
using TextBox = System.Windows.Controls.TextBox;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Button = System.Windows.Controls.Button;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using DragDeltaEventArgs = System.Windows.Controls.Primitives.DragDeltaEventArgs;
using ColorConverter = System.Windows.Media.ColorConverter;
using Pen = System.Windows.Media.Pen;
using ClipShot.Services;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ClipShot;

public partial class ScreenshotEditorWindow : Window
{
    private enum EditorTool { Pen, Highlight, Erase, Select, Arrow, Line, Rectangle, AreaHighlight, Ellipse, Text, Number, Sticker, Blur, Pixelate }

    private EditorTool _tool = EditorTool.Pen;
    private Point _start;
    private Shape? _previewShape;
    private AnnotationSnapshot? _beforeAction;
    private readonly Stack<AnnotationSnapshot> _undo = new();
    private readonly Stack<AnnotationSnapshot> _redo = new();
    private int _stepNumber = 1;
    private NumberingStyle _numberingStyle = NumberingStyle.Decimal;
    private bool _numberNestMode;
    private string? _lastPlacedStepLabel;
    private bool _drawing;
    private bool _eraseChanged;
    private Border? _inlineTextHost;
    private TextBox? _inlineTextBox;
    private AnnotationSnapshot? _inlineTextUndo;
    private DrawingRectangle? _coverPixels;
    private NormalizedRect? _pendingRegion;
    private DrawingRectangle? _regionPixels;
    private bool _fittedToHost;
    private UIElement? _selectedElement;
    private Stroke? _selectedStroke;
    private Rectangle? _selectionChrome;
    private bool _selectionMoving;
    private Point _selectionDragStart;
    private double _selectionOriginLeft;
    private double _selectionOriginTop;
    private StylusPointCollection? _selectionStrokeOrigin;
    private Color _annotationColor = Color.FromRgb(0x79, 0x00, 0xDF);
    private double _penThickness = 3;
    private double _highlightThickness = 22;
    private byte _highlightAlpha = 120;
    private byte _areaHighlightAlpha = 120;
    private double _shapeThickness = 3;
    private ArrowStyle _arrowStyle = ArrowStyle.Single;
    private bool _shapeDashed;
    private double _textFontSize = 22;
    private double _numberSize = 34;
    private double _stickerSize = 48;
    private string _activeStickerId = "emoji:👍";
    private int _blurBlockSize = 7;
    private int _pixelateBlockSize = 16;
    private bool _suppressOptionSync;
    private AnnotationSnapshot? _optionEditUndo;
    private bool _optionEditDirty;
    private bool _optionSliderDragging;
    private Rectangle? _pendingEffectPreview;
    private DispatcherTimer? _effectPreviewTimer;
    private bool _inkStraightMode;
    /// <summary>
    /// Ignore Space→copy while Space was already held when the editor opened,
    /// and until the editor has taken keyboard focus. Stops a held/queued Space
    /// from instantly closing the editor without swallowing a fresh Space press.
    /// </summary>
    private bool _suppressSpaceCopy;
    private bool _editorReadyForSpace;
    /// <summary>
    /// Ignore Copy clicks briefly after open so a region-select MouseUp cannot
    /// land on the Copy button when the editor replaces the overlay.
    /// </summary>
    private bool _suppressCopyClick;
    private readonly bool _inPlaceMode;
    private BitmapSource? _fullScreenshot;
    private Rect _regionBounds;
    private double _dimOpacity = 0.45;
    private AppSettings _shortcutSettings = new();
    private readonly Dictionary<string, Ellipse> _resizeHandles = new(StringComparer.Ordinal);
    private bool _selectionResizing;
    private string? _resizeEdge;
    private Rect _resizeOriginBounds;
    private object? _resizeOriginGeometry;
    private const string EffectBlurTag = "Effect:Blur";
    private const string EffectPixelateTag = "Effect:Pixelate";
    private const string AreaHighlightTag = "AreaHighlight";
    private const string AreaHighlightDimTag = "AreaHighlightDim";
    private const double AreaHighlightBorderThickness = 2;
    private Path? _areaHighlightDim;
    private const string ResizeHandleTag = "ResizeHandle";
    private static readonly string[] ResizeEdges = ["NW", "N", "NE", "E", "SE", "S", "SW", "W", "Start", "End"];

    private enum ArrowStyle { Single, Double, Open }

    private sealed class ArrowAnnotation
    {
        public Point Start { get; set; }
        public Point End { get; set; }
        public ArrowStyle Style { get; set; }
    }

    private sealed class AnnotationSnapshot
    {
        public required Stroke[] Strokes { get; init; }
        public required UIElement[] Elements { get; init; }
        public required int StepNumber { get; init; }
        public required byte AreaHighlightAlpha { get; init; }
        public Rect? RegionBounds { get; init; }
    }

    private sealed class StepMarker : FrameworkElement
    {
        private Color _color;

        public StepMarker(string text, Color color)
        {
            Text = text;
            _color = color;
            Width = 34;
            Height = 34;
        }

        public string Text { get; }

        public Color Color
        {
            get => _color;
            set
            {
                if (_color == value)
                    return;
                _color = value;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            var width = !double.IsNaN(Width) && Width > 0 ? Width : 34;
            var height = !double.IsNaN(Height) && Height > 0 ? Height : 34;
            var fill = new SolidColorBrush(Color);
            fill.Freeze();
            var pen = new Pen(Brushes.White, 2);
            pen.Freeze();
            drawingContext.DrawEllipse(fill, pen, new Point(width / 2, height / 2),
                Math.Max(1, width / 2 - 1), Math.Max(1, height / 2 - 1));

            var pixelsPerDip = 1d;
            if (PresentationSource.FromVisual(this) is not null)
                pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            // Longer labels (1.12, 1a, aa) shrink so they still fit in the disc.
            var scale = Text.Length <= 2 ? 0.46 : Text.Length <= 3 ? 0.38 : 0.30;
            var formatted = new FormattedText(
                Text,
                System.Globalization.CultureInfo.CurrentCulture,
                System.Windows.FlowDirection.LeftToRight,
                new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                Math.Max(9, Math.Min(width, height) * scale),
                Brushes.White,
                pixelsPerDip);
            drawingContext.DrawText(formatted, new Point((width - formatted.Width) / 2, (height - formatted.Height) / 2));
        }
    }

    private sealed class EffectAnnotation
    {
        public required string Kind { get; init; } // EffectBlurTag or EffectPixelateTag
        public int BlockSize { get; set; }
    }

    /// <summary>Emoji or tintable icon stamp placed on the capture.</summary>
    private sealed class StickerAnnotation : FrameworkElement
    {
        private Color _color;

        public StickerAnnotation(string stickerId, Color color)
        {
            StickerId = stickerId;
            _color = color;
            Width = 48;
            Height = 48;
        }

        public string StickerId { get; }

        public Color Color
        {
            get => _color;
            set
            {
                if (_color == value)
                    return;
                _color = value;
                InvalidateVisual();
            }
        }

        public bool IsIcon => StickerId.StartsWith("icon:", StringComparison.Ordinal);

        protected override void OnRender(DrawingContext drawingContext)
        {
            var width = !double.IsNaN(Width) && Width > 0 ? Width : 48;
            var height = !double.IsNaN(Height) && Height > 0 ? Height : 48;
            var size = Math.Min(width, height);

            if (StickerId.StartsWith("emoji:", StringComparison.Ordinal))
            {
                var emoji = StickerId["emoji:".Length..];
                var pixelsPerDip = 1d;
                if (PresentationSource.FromVisual(this) is not null)
                    pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

                var formatted = new FormattedText(
                    emoji,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Windows.FlowDirection.LeftToRight,
                    new Typeface(new System.Windows.Media.FontFamily("Segoe UI Emoji"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                    Math.Max(12, size * 0.78),
                    Brushes.Black,
                    pixelsPerDip);
                drawingContext.DrawText(formatted, new Point((width - formatted.Width) / 2, (height - formatted.Height) / 2));
                return;
            }

            if (StickerId.StartsWith("icon:", StringComparison.Ordinal))
            {
                try
                {
                    DrawTintedIcon(drawingContext, StickerId["icon:".Length..], width, height, Color);
                }
                catch
                {
                    // Never throw from OnRender — under non-en cultures a frozen
                    // Geometry.Parse result used to spam dispatcher MessageBoxes.
                }
            }
        }

        private static void DrawTintedIcon(DrawingContext dc, string key, double width, double height, Color color)
        {
            var fill = new SolidColorBrush(color);
            fill.Freeze();
            var outline = new Pen(Brushes.White, Math.Max(1.2, Math.Min(width, height) * 0.06));
            outline.Freeze();
            var cx = width / 2;
            var cy = height / 2;
            var r = Math.Min(width, height) * 0.42;

            // Soft disc behind every icon so it reads on light and dark captures.
            dc.DrawEllipse(fill, outline, new Point(cx, cy), r, r);

            var ink = Brushes.White;
            var scale = Math.Min(width, height) / 20d;
            var matrix = new Matrix(scale, 0, 0, scale, cx - 10 * scale, cy - 10 * scale);
            var geo = CreateIconGeometry(key);
            if (geo is null)
                return;
            // Geometry.Parse / StreamGeometry may be frozen — clone before Transform.
            var drawable = geo.IsFrozen ? geo.Clone() : geo;
            drawable.Transform = new MatrixTransform(matrix);
            var stroke = new Pen(ink, Math.Max(1.5, scale * 1.7))
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            stroke.Freeze();
            // Closed shapes get a fill; open glyphs (check/cross) rely on the stroke.
            var filled = key is "warn" or "star" or "bug" or "pin";
            dc.DrawGeometry(filled ? ink : null, stroke, drawable);
        }

        /// <summary>
        /// Icon glyphs as StreamGeometry with invariant Point coords — never
        /// Geometry.Parse (culture-sensitive under es-ES and similar locales).
        /// </summary>
        private static Geometry? CreateIconGeometry(string key) => key switch
        {
            "check" => BuildStroke(false, new Point(4, 10.5), new Point(8.2, 14.5), new Point(16, 5.5)),
            "cross" => BuildMultiStroke(
                [new Point(5, 5), new Point(15, 15)],
                [new Point(15, 5), new Point(5, 15)]),
            "info" => BuildInfoGlyph(),
            "warn" => BuildStroke(true, new Point(10, 4), new Point(17, 16), new Point(3, 16)),
            "pin" => BuildPinGlyph(),
            "bug" => BuildBugGlyph(),
            "star" => BuildStroke(true,
                new Point(10, 3.5), new Point(11.8, 8.2), new Point(16.8, 8.4), new Point(12.9, 11.4),
                new Point(14.2, 16.2), new Point(10, 13.6), new Point(5.8, 16.2), new Point(7.1, 11.4),
                new Point(3.2, 8.4), new Point(8.2, 8.2)),
            _ => null
        };

        private static Geometry BuildStroke(bool closed, params Point[] points)
        {
            var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(points[0], isFilled: closed, isClosed: closed);
                for (var i = 1; i < points.Length; i++)
                    ctx.LineTo(points[i], isStroked: true, isSmoothJoin: false);
            }

            geometry.Freeze();
            return geometry;
        }

        private static Geometry BuildMultiStroke(params Point[][] strokes)
        {
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                foreach (var stroke in strokes)
                {
                    ctx.BeginFigure(stroke[0], isFilled: false, isClosed: false);
                    for (var i = 1; i < stroke.Length; i++)
                        ctx.LineTo(stroke[i], isStroked: true, isSmoothJoin: false);
                }
            }

            geometry.Freeze();
            return geometry;
        }

        private static Geometry BuildInfoGlyph()
        {
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                // Dot
                ctx.BeginFigure(new Point(10, 4.3), isFilled: true, isClosed: true);
                ctx.ArcTo(new Point(10, 6.7), new Size(1.2, 1.2), 0, false, SweepDirection.Clockwise, true, false);
                ctx.ArcTo(new Point(10, 4.3), new Size(1.2, 1.2), 0, false, SweepDirection.Clockwise, true, false);
                // Stem
                ctx.BeginFigure(new Point(10, 8.5), isFilled: false, isClosed: false);
                ctx.LineTo(new Point(10, 15), isStroked: true, isSmoothJoin: false);
            }

            geometry.Freeze();
            return geometry;
        }

        private static Geometry BuildPinGlyph()
        {
            var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(new Point(10, 3.5), isFilled: true, isClosed: true);
                ctx.BezierTo(new Point(12.8, 3.5), new Point(14.5, 5.6), new Point(14.5, 7.8), true, false);
                ctx.BezierTo(new Point(14.5, 10.4), new Point(10, 15.5), new Point(10, 15.5), true, false);
                ctx.BezierTo(new Point(10, 15.5), new Point(5.5, 10.4), new Point(5.5, 7.8), true, false);
                ctx.BezierTo(new Point(5.5, 5.6), new Point(7.2, 3.5), new Point(10, 3.5), true, false);
            }

            geometry.Freeze();
            return geometry;
        }

        private static Geometry BuildBugGlyph()
        {
            var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(new Point(7, 9), isFilled: true, isClosed: true);
                ctx.ArcTo(new Point(13, 9), new Size(3, 3.5), 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new Point(13, 12), true, false);
                ctx.ArcTo(new Point(7, 12), new Size(3, 3), 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new Point(7, 9), true, false);
            }

            geometry.Freeze();
            return geometry;
        }
    }

    private static readonly (string Id, string Label)[] StickerCatalog =
    [
        ("emoji:👍", "Thumbs up"),
        ("emoji:❌", "Cross mark"),
        ("emoji:⚠️", "Warning"),
        ("emoji:✅", "Check"),
        ("emoji:🔥", "Fire"),
        ("emoji:💡", "Idea"),
        ("emoji:👀", "Eyes"),
        ("emoji:🎉", "Party"),
        ("emoji:❓", "Question"),
        ("emoji:⭐", "Star"),
        ("emoji:❤️", "Heart"),
        ("emoji:🐛", "Bug"),
        ("icon:check", "Check icon"),
        ("icon:cross", "Cross icon"),
        ("icon:info", "Info icon"),
        ("icon:warn", "Warn icon"),
        ("icon:pin", "Pin icon"),
        ("icon:star", "Star icon"),
        ("icon:bug", "Bug icon"),
    ];

    public bool WasCopied { get; private set; }
    public bool WasSaved { get; private set; }

    public ScreenshotEditorWindow(BitmapSource image, DrawingRectangle? coverPixels = null)
    {
        InitializeComponent();
        LoadEditorPreferences();
        Cover(coverPixels);
        ConfigureSurface(image);
        ArmSpaceCopyGate();
        SetAnnotationColor(_annotationColor);
        SetTool(EditorTool.Pen);
    }

    internal ScreenshotEditorWindow(BitmapSource regionImage, BitmapSource fullScreenshot, NormalizedRect regionFractions, double dimOpacity, DrawingRectangle coverPixels)
    {
        _inPlaceMode = true;
        _fullScreenshot = fullScreenshot;
        _pendingRegion = regionFractions;
        _dimOpacity = Math.Clamp(dimOpacity, 0, 0.9);
        InitializeComponent();
        LoadEditorPreferences();
        Cover(coverPixels);
        ConfigureSurface(regionImage);
        EnableInPlaceMode();
        ArmSpaceCopyGate();
        SetAnnotationColor(_annotationColor);
        SetTool(EditorTool.Pen);
    }

    private void LoadEditorPreferences()
    {
        try
        {
            _shortcutSettings = AppSettings.Load();
            _numberingStyle = (NumberingStyle)Math.Clamp(_shortcutSettings.NumberingStyle, 0, 3);
        }
        catch
        {
            _shortcutSettings = new AppSettings();
            _numberingStyle = NumberingStyle.Decimal;
        }

        ApplyShortcutHints();
    }

    private ShortcutChord Shortcut(ShortcutId id) => AppShortcuts.Get(_shortcutSettings, id);

    private bool ConstrainHeld() => AppShortcuts.IsHoldDown(Shortcut(ShortcutId.EditorConstrain));

    private void ApplyShortcutHints()
    {
        var constrain = AppShortcuts.Format(_shortcutSettings, ShortcutId.EditorConstrain);
        PenButton.ToolTip = $"Pen · hold {constrain} for straight";
        HighlightButton.ToolTip = $"Highlight · hold {constrain} for straight";
        ArrowButton.ToolTip = $"Arrow · hold {constrain} for straight angles";
        LineButton.ToolTip = $"Line · hold {constrain} for straight angles";
        RectangleButton.ToolTip = $"Rectangle · {constrain} for square · hover a mark to move or resize";
        AreaHighlightButton.ToolTip = $"Area highlight · keeps the box clear and dims the rest · thin border uses the color swatch · {constrain} for square · hover a mark to move or resize";
        EllipseButton.ToolTip = $"Ellipse · {constrain} for circle · hover a mark to move or resize";
        BlurButton.ToolTip = $"Blur · {constrain} for square · hover a mark to move, resize, or tune strength";
        PixelateButton.ToolTip = $"Pixelate · {constrain} for square · hover a mark to move, resize, or tune block size";
        DeleteButton.ToolTip = $"Delete selected annotation (or the last one) ({AppShortcuts.Format(_shortcutSettings, ShortcutId.EditorDelete)})";
        UndoButton.ToolTip = $"Undo ({AppShortcuts.Format(_shortcutSettings, ShortcutId.EditorUndo)})";
        RedoButton.ToolTip =
            $"Redo ({AppShortcuts.Format(_shortcutSettings, ShortcutId.EditorRedo)} or {AppShortcuts.Format(_shortcutSettings, ShortcutId.EditorRedoAlternate)})";
        CopyButton.ToolTip =
            $"Copy and close ({AppShortcuts.Format(_shortcutSettings, ShortcutId.EditorCopy)} — disabled while typing text)";
        CloseEditorButton.ToolTip = $"Close ({AppShortcuts.Format(_shortcutSettings, ShortcutId.EditorClose)})";
        NumberStyleOutlineDotButton.ToolTip =
            $"Outline: 1, 1.1, 1.2… — {constrain} or Sub nests under the last marker";
        NumberStyleOutlineLetterButton.ToolTip =
            $"Outline: 1, 1a, 1b… — {constrain} or Sub nests under the last marker";
        NumberNestButton.ToolTip =
            $"Nest next marker under the last one (outline styles). Hold {constrain} while clicking the canvas for one nest.";
    }

    private void SaveNumberingPreferences()
    {
        try
        {
            var settings = AppSettings.Load();
            settings.NumberingStyle = (int)_numberingStyle;
            settings.Save();
        }
        catch
        {
            // Preference save is best-effort; placing markers still works.
        }
    }

    private void ArmSpaceCopyGate()
    {
        _suppressCopyClick = true;
        _suppressSpaceCopy = AppShortcuts.IsChordKeyDown(Shortcut(ShortcutId.EditorCopy));
        _editorReadyForSpace = false;
        PreviewKeyUp += ScreenshotEditorWindow_PreviewKeyUp;

        // Keep the Copy-click gate through the first input pass after Loaded so
        // the region MouseUp cannot land on Copy when the editor replaces the overlay.
        Dispatcher.BeginInvoke(() =>
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                _suppressCopyClick = false;
            };
            timer.Start();
        }, DispatcherPriority.Loaded);
    }

    private void ScreenshotEditorWindow_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (AppShortcuts.EventKey(e) == Shortcut(ShortcutId.EditorCopy).Key)
            _suppressSpaceCopy = false;
    }

    private void EnsureEditorKeyboardFocus()
    {
        Activate();
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            NativeMethods.SetForegroundWindow(hwnd);
        Focus();
        if (!IsEditingTextAnnotation())
            AnnotationCanvas.Focus();
    }

    private void Cover(DrawingRectangle? pixels)
    {
        if (pixels is not { Width: > 0, Height: > 0 } bounds)
            return;
        _coverPixels = bounds;
        WindowState = WindowState.Normal;
        DisplayLayout.Attach(this, bounds);
    }

    private void ConfigureSurface(BitmapSource image)
    {
        PreviewImage.Source = image;
        var width = image.PixelWidth * 96d / image.DpiX;
        var height = image.PixelHeight * 96d / image.DpiY;
        AnnotationCanvas.Width = width;
        AnnotationCanvas.Height = height;
        RefreshAreaHighlightDim();
        PreviewImage.Width = width;
        PreviewImage.Height = height;
        PreviewSurface.Width = width;
        PreviewSurface.Height = height;
    }

    private void EnableInPlaceMode()
    {
        Background = Brushes.Black;
        // The centered host sits above the in-place layer in z-order. If it stays
        // visible even briefly, its empty card and transparent scroll area steal clicks.
        CenteredHost.Visibility = Visibility.Collapsed;
        CenteredHost.IsHitTestVisible = false;
        CenteredSurfaceBorder.Visibility = Visibility.Collapsed;
        CenteredSurfaceBorder.IsHitTestVisible = false;
        CenteredSurfaceBorder.Effect = null;
        InPlaceHost.Visibility = Visibility.Visible;
        FullScreenImage.Source = _fullScreenshot;

        if (CenteredSurfaceBorder.Child == PreviewSurface)
            CenteredSurfaceBorder.Child = null;
        InPlaceSurfaceSlot.Children.Clear();
        InPlaceSurfaceSlot.Children.Add(PreviewSurface);
        PreviewSurface.Background = Brushes.Transparent;
        PreviewSurface.HorizontalAlignment = HorizontalAlignment.Stretch;
        PreviewSurface.VerticalAlignment = VerticalAlignment.Stretch;

        InPlaceDimOverlay.Fill = Brushes.Black;
        InPlaceDimOverlay.Opacity = _dimOpacity;
        AttachToolbarToInPlaceCanvas();
        UpdateInPlaceLayout();
        SourceInitialized += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            UpdateInPlaceLayout();
            PositionEditorToolbar();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
        DpiChanged += (_, _) =>
        {
            UpdateInPlaceLayout();
            PositionEditorToolbar();
        };
    }

    private void AttachToolbarToInPlaceCanvas()
    {
        if (!_inPlaceMode || ReferenceEquals(EditorToolbar.Parent, InPlaceCanvas))
            return;

        if (EditorToolbar.Parent is System.Windows.Controls.Panel parent)
            parent.Children.Remove(EditorToolbar);

        InPlaceCanvas.Children.Add(EditorToolbar);
        System.Windows.Controls.Panel.SetZIndex(EditorToolbar, 1000);
        EditorToolbar.Margin = new Thickness(0);
        EditorToolbar.HorizontalAlignment = HorizontalAlignment.Left;
        EditorToolbar.VerticalAlignment = VerticalAlignment.Top;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_inPlaceMode)
            UpdateInPlaceLayout();
        else
            FitCapturedImageToHost();
        PositionEditorToolbar();
        // DisplayLayout pins the window after the first layout pass. Reposition once
        // the final monitor size is applied so the bar stays under the region.
        Dispatcher.BeginInvoke(() =>
        {
            if (_inPlaceMode)
                UpdateInPlaceLayout();
            PositionEditorToolbar();
            EnsureEditorKeyboardFocus();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
        EnsureEditorKeyboardFocus();
        _editorReadyForSpace = true;
        if (!AppShortcuts.IsChordKeyDown(Shortcut(ShortcutId.EditorCopy)))
            _suppressSpaceCopy = false;
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        // A focused annotation TextBox can remain Keyboard.FocusedElement after close.
        if (Keyboard.FocusedElement is DependencyObject focused &&
            Window.GetWindow(focused) == this)
        {
            Keyboard.ClearFocus();
        }
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_inPlaceMode)
            UpdateInPlaceLayout();
        else
            FitCapturedImageToHost();
        PositionEditorToolbar();
    }

    private void FitCapturedImageToHost()
    {
        if (_inPlaceMode || _fittedToHost || ActualWidth < 2 || ActualHeight < 2)
            return;
        if (AnnotationCanvas.Strokes.Count > 0 || AnnotationCanvas.Children.Count > 0)
            return;

        var hostWidth = Math.Max(1, ActualWidth - 48);
        var hostHeight = Math.Max(1, ActualHeight - 48);

        // Full-page stitches are taller than the window. Keep aspect ratio, fit the
        // width, and scroll so the whole page stays visible and annotatable.
        if (PreviewImage.Source is BitmapSource source &&
            source.PixelWidth > 0 &&
            source.PixelHeight > 0)
        {
            var nativeWidth = source.PixelWidth * 96d / Math.Max(1d, source.DpiX);
            var nativeHeight = source.PixelHeight * 96d / Math.Max(1d, source.DpiY);
            if (nativeHeight > hostHeight + 1)
            {
                var scale = hostWidth / Math.Max(1d, nativeWidth);
                ApplyAnnotationSurfaceSize(nativeWidth * scale, nativeHeight * scale);
                AlignCenteredPreview(scrollTall: true);
                _fittedToHost = true;
                PositionEditorToolbar();
                Dispatcher.BeginInvoke(() =>
                {
                    CenteredHost.ScrollToHome();
                    PositionEditorToolbar();
                }, DispatcherPriority.Loaded);
                return;
            }
        }

        // Match the centered host's padding so a multi-monitor capture fills the window
        // instead of scrolling off the display it was captured from.
        ApplyAnnotationSurfaceSize(hostWidth, hostHeight);
        AlignCenteredPreview(scrollTall: false);
        _fittedToHost = true;
        PositionEditorToolbar();
    }

    private void AlignCenteredPreview(bool scrollTall)
    {
        if (CenteredPreviewHost is null)
            return;

        CenteredPreviewHost.HorizontalAlignment = HorizontalAlignment.Center;
        CenteredPreviewHost.VerticalAlignment = scrollTall ? VerticalAlignment.Top : VerticalAlignment.Center;
    }

    private void SetTool(EditorTool tool)
    {
        CommitInlineText(save: true);
        if (tool != EditorTool.Select)
            ClearAnnotationSelection();

        _tool = tool;
        _inkStraightMode = false;
        // Use None for Select — InkCanvas's built-in Select mode fights our Preview mouse
        // handlers and fails on Line/Path children with zero layout size. Custom hit-test
        // selection below handles both shapes and ink strokes.
        // Erase uses custom hit-testing (shapes + ink). Built-in EraseByPoint only removes strokes.
        AnnotationCanvas.EditingMode = tool switch
        {
            EditorTool.Pen or EditorTool.Highlight => InkCanvasEditingMode.Ink,
            _ => InkCanvasEditingMode.None
        };

        AnnotationCanvas.Cursor = ToolCursor();
        ApplyDrawingAttributes();
        UpdateActiveToolButton();
        UpdateOptionsStrip();
        UpdateNumberStyleStrip();
        UpdateStickerStrip();
        UpdateMarkStyleStrip();
        AnnotationCanvas?.Focus();
    }

    private void ApplyDrawingAttributes()
    {
        var color = _tool == EditorTool.Highlight
            ? Color.FromArgb(_highlightAlpha, _annotationColor.R, _annotationColor.G, _annotationColor.B)
            : _annotationColor;
        var size = _tool == EditorTool.Highlight ? _highlightThickness : _penThickness;
        AnnotationCanvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = color,
            Width = size,
            Height = size,
            FitToCurve = true,
            IgnorePressure = true,
            IsHighlighter = _tool == EditorTool.Highlight
        };
    }

    private void SetAnnotationColor(Color color)
    {
        if (_selectedElement is not null || _selectedStroke is not null)
        {
            ApplyColorToSelection(color);
            return;
        }

        _annotationColor = color;
        ApplyDrawingAttributes();
        UpdateColorSwatches();
    }

    private void ApplyColorToSelection(Color color)
    {
        if (_selectedStroke is not null)
        {
            SaveUndoPoint();
            var attrs = _selectedStroke.DrawingAttributes;
            attrs.Color = attrs.IsHighlighter
                ? Color.FromArgb(attrs.Color.A == 0 ? _highlightAlpha : attrs.Color.A, color.R, color.G, color.B)
                : color;
            _annotationColor = Color.FromRgb(color.R, color.G, color.B);
            ApplyDrawingAttributes();
            UpdateColorSwatches();
            UpdateSelectionChrome();
            return;
        }

        if (_selectedElement is null || IsEffectAnnotation(_selectedElement))
            return;

        SaveUndoPoint();
        var brush = new SolidColorBrush(color);
        brush.Freeze();

        switch (_selectedElement)
        {
            case StepMarker marker:
                marker.Color = color;
                break;
            case StickerAnnotation sticker when sticker.IsIcon:
                sticker.Color = color;
                break;
            case TextBlock text:
                text.Foreground = brush;
                break;
            case Path arrow:
                arrow.Stroke = brush;
                arrow.Fill = arrow.Tag is ArrowAnnotation { Style: ArrowStyle.Open } ? Brushes.Transparent : brush;
                break;
            case Rectangle area when IsAreaHighlight(area):
                area.Stroke = brush;
                area.StrokeThickness = AreaHighlightBorderThickness;
                break;
            case Shape shape:
                shape.Stroke = brush;
                break;
        }

        _annotationColor = Color.FromRgb(color.R, color.G, color.B);
        ApplyDrawingAttributes();
        UpdateColorSwatches();
        UpdateSelectionChrome();
    }

    private void ColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || string.IsNullOrWhiteSpace(button.Uid))
            return;
        try
        {
            if (ColorConverter.ConvertFromString(button.Uid) is Color color)
                SetAnnotationColor(color);
        }
        catch
        {
            // Ignore invalid palette colors.
        }
    }

    private void UpdateColorSwatches()
    {
        void sync(Button button, string hex)
        {
            button.Uid = hex;
            var active = false;
            try
            {
                if (ColorConverter.ConvertFromString(hex) is Color color)
                    active = color.R == _annotationColor.R && color.G == _annotationColor.G && color.B == _annotationColor.B;
            }
            catch
            {
                active = false;
            }

            button.Tag = active ? "Active" : null;
            button.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        }

        sync(ColorRedButton, "#FFE11D48");
        sync(ColorOrangeButton, "#FFF97316");
        sync(ColorYellowButton, "#FFFACC15");
        sync(ColorGreenButton, "#FF22C55E");
        sync(ColorBlueButton, "#FF3B82F6");
        sync(ColorPurpleButton, "#FFA855F7");
        sync(ColorWhiteButton, "#FFF8FAFC");
        sync(ColorBlackButton, "#FF0F172A");
    }

    private enum OptionMode { None, Pen, Highlight, AreaHighlight, Shape, Text, Number, Sticker, Blur, Pixelate }

    private OptionMode ResolveOptionMode()
    {
        if (_selectedStroke is not null)
            return _selectedStroke.DrawingAttributes.IsHighlighter ? OptionMode.Highlight : OptionMode.Pen;

        if (_selectedElement is not null)
        {
            return _selectedElement switch
            {
                StepMarker => OptionMode.Number,
                StickerAnnotation => OptionMode.Sticker,
                TextBlock => OptionMode.Text,
                Rectangle effect when IsEffectAnnotation(effect) =>
                    GetEffectKind(effect) == EffectBlurTag ? OptionMode.Blur : OptionMode.Pixelate,
                Rectangle area when IsAreaHighlight(area) => OptionMode.AreaHighlight,
                Shape when !IsEffectAnnotation(_selectedElement) => OptionMode.Shape,
                _ => OptionMode.None
            };
        }

        return _tool switch
        {
            EditorTool.Pen => OptionMode.Pen,
            EditorTool.Highlight => OptionMode.Highlight,
            EditorTool.AreaHighlight => OptionMode.AreaHighlight,
            EditorTool.Arrow or EditorTool.Line or EditorTool.Rectangle or EditorTool.Ellipse => OptionMode.Shape,
            EditorTool.Text => OptionMode.Text,
            EditorTool.Number => OptionMode.Number,
            EditorTool.Sticker => OptionMode.Sticker,
            EditorTool.Blur => OptionMode.Blur,
            EditorTool.Pixelate => OptionMode.Pixelate,
            _ => OptionMode.None
        };
    }

    private void UpdateOptionsStrip()
    {
        if (OptionsStrip is null)
            return;

        var mode = ResolveOptionMode();
        if (mode == OptionMode.None)
        {
            OptionsStrip.Visibility = Visibility.Collapsed;
            PositionEditorToolbar();
            return;
        }

        OptionsStrip.Visibility = Visibility.Visible;
        OptionSecondaryHost.Visibility = mode == OptionMode.Highlight ? Visibility.Visible : Visibility.Collapsed;

        _suppressOptionSync = true;
        try
        {
            switch (mode)
            {
                case OptionMode.Pen:
                    OptionPrimaryLabel.Text = "Thickness";
                    OptionPrimarySlider.Minimum = 1;
                    OptionPrimarySlider.Maximum = 24;
                    OptionPrimarySlider.TickFrequency = 1;
                    OptionPrimarySlider.IsSnapToTickEnabled = true;
                    OptionPrimarySlider.Value = _penThickness;
                    OptionPrimaryValue.Text = $"{_penThickness:0}";
                    break;
                case OptionMode.Highlight:
                    OptionPrimaryLabel.Text = "Thickness";
                    OptionPrimarySlider.Minimum = 8;
                    OptionPrimarySlider.Maximum = 48;
                    OptionPrimarySlider.TickFrequency = 1;
                    OptionPrimarySlider.IsSnapToTickEnabled = true;
                    OptionPrimarySlider.Value = _highlightThickness;
                    OptionPrimaryValue.Text = $"{_highlightThickness:0}";
                    OptionSecondaryLabel.Text = "Opacity";
                    OptionSecondarySlider.Minimum = 20;
                    OptionSecondarySlider.Maximum = 90;
                    OptionSecondarySlider.TickFrequency = 5;
                    OptionSecondarySlider.IsSnapToTickEnabled = true;
                    var opacityPct = Math.Clamp((int)Math.Round(_highlightAlpha * 100d / 255d), 20, 90);
                    OptionSecondarySlider.Value = opacityPct;
                    OptionSecondaryValue.Text = $"{opacityPct}%";
                    break;
                case OptionMode.AreaHighlight:
                    OptionPrimaryLabel.Text = "Opacity";
                    OptionPrimarySlider.Minimum = 20;
                    OptionPrimarySlider.Maximum = 90;
                    OptionPrimarySlider.TickFrequency = 5;
                    OptionPrimarySlider.IsSnapToTickEnabled = true;
                    var areaOpacityPct = Math.Clamp((int)Math.Round(_areaHighlightAlpha * 100d / 255d), 20, 90);
                    OptionPrimarySlider.Value = areaOpacityPct;
                    OptionPrimaryValue.Text = $"{areaOpacityPct}%";
                    break;
                case OptionMode.Shape:
                    OptionPrimaryLabel.Text = "Thickness";
                    OptionPrimarySlider.Minimum = 1;
                    OptionPrimarySlider.Maximum = 24;
                    OptionPrimarySlider.TickFrequency = 1;
                    OptionPrimarySlider.IsSnapToTickEnabled = true;
                    OptionPrimarySlider.Value = _shapeThickness;
                    OptionPrimaryValue.Text = $"{_shapeThickness:0}";
                    break;
                case OptionMode.Text:
                    OptionPrimaryLabel.Text = "Size";
                    OptionPrimarySlider.Minimum = 10;
                    OptionPrimarySlider.Maximum = 72;
                    OptionPrimarySlider.TickFrequency = 1;
                    OptionPrimarySlider.IsSnapToTickEnabled = true;
                    OptionPrimarySlider.Value = _textFontSize;
                    OptionPrimaryValue.Text = $"{_textFontSize:0}";
                    break;
                case OptionMode.Number:
                    OptionPrimaryLabel.Text = "Size";
                    OptionPrimarySlider.Minimum = 18;
                    OptionPrimarySlider.Maximum = 72;
                    OptionPrimarySlider.TickFrequency = 1;
                    OptionPrimarySlider.IsSnapToTickEnabled = true;
                    OptionPrimarySlider.Value = _numberSize;
                    OptionPrimaryValue.Text = $"{_numberSize:0}";
                    break;
                case OptionMode.Sticker:
                    OptionPrimaryLabel.Text = "Size";
                    OptionPrimarySlider.Minimum = 24;
                    OptionPrimarySlider.Maximum = 96;
                    OptionPrimarySlider.TickFrequency = 1;
                    OptionPrimarySlider.IsSnapToTickEnabled = true;
                    OptionPrimarySlider.Value = _stickerSize;
                    OptionPrimaryValue.Text = $"{_stickerSize:0}";
                    break;
                case OptionMode.Blur:
                    OptionPrimaryLabel.Text = "Strength";
                    OptionPrimarySlider.Minimum = 3;
                    OptionPrimarySlider.Maximum = 24;
                    OptionPrimarySlider.TickFrequency = 1;
                    OptionPrimarySlider.IsSnapToTickEnabled = true;
                    OptionPrimarySlider.Value = _blurBlockSize;
                    OptionPrimaryValue.Text = $"{_blurBlockSize}";
                    break;
                case OptionMode.Pixelate:
                    OptionPrimaryLabel.Text = "Block";
                    OptionPrimarySlider.Minimum = 4;
                    OptionPrimarySlider.Maximum = 48;
                    OptionPrimarySlider.TickFrequency = 1;
                    OptionPrimarySlider.IsSnapToTickEnabled = true;
                    OptionPrimarySlider.Value = _pixelateBlockSize;
                    OptionPrimaryValue.Text = $"{_pixelateBlockSize}";
                    break;
            }
        }
        finally
        {
            _suppressOptionSync = false;
        }

        PositionEditorToolbar();
    }

    private void UpdateNumberStyleStrip()
    {
        if (NumberStyleStrip is null)
            return;

        var show = _tool == EditorTool.Number || _selectedElement is StepMarker;
        NumberStyleStrip.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show)
        {
            PositionEditorToolbar();
            return;
        }

        void sync(Button button, NumberingStyle style)
        {
            button.Tag = _numberingStyle == style ? "Active" : null;
        }

        sync(NumberStyleDecimalButton, NumberingStyle.Decimal);
        sync(NumberStyleAlphaButton, NumberingStyle.Alpha);
        sync(NumberStyleOutlineDotButton, NumberingStyle.OutlineDot);
        sync(NumberStyleOutlineLetterButton, NumberingStyle.OutlineLetter);

        var nestEnabled = StepNumbering.SupportsNesting(_numberingStyle);
        NumberNestButton.IsEnabled = nestEnabled;
        NumberNestButton.Opacity = nestEnabled ? 1 : 0.4;
        NumberNestButton.Tag = nestEnabled && _numberNestMode ? "Active" : null;
        if (!nestEnabled)
            _numberNestMode = false;

        PositionEditorToolbar();
    }

    private void NumberStyle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
            return;

        var style = button.Uid switch
        {
            "Alpha" => NumberingStyle.Alpha,
            "OutlineDot" => NumberingStyle.OutlineDot,
            "OutlineLetter" => NumberingStyle.OutlineLetter,
            _ => NumberingStyle.Decimal
        };

        if (_numberingStyle == style)
            return;

        _numberingStyle = style;
        if (!StepNumbering.SupportsNesting(style))
            _numberNestMode = false;
        _lastPlacedStepLabel = null;
        SaveNumberingPreferences();
        UpdateNumberStyleStrip();
    }

    private void NumberNest_Click(object sender, RoutedEventArgs e)
    {
        if (!StepNumbering.SupportsNesting(_numberingStyle))
            return;

        _numberNestMode = !_numberNestMode;
        UpdateNumberStyleStrip();
    }

    private void UpdateMarkStyleStrip()
    {
        if (MarkStyleStrip is null)
            return;

        var arrow = _selectedElement is Path { Tag: ArrowAnnotation }
                    || (_selectedElement is null && _tool == EditorTool.Arrow);
        var outline = IsOutlineStyleTarget(_selectedElement)
                      || (_selectedElement is null && _tool is EditorTool.Line or EditorTool.Rectangle or EditorTool.Ellipse);

        MarkStyleStrip.Visibility = arrow || outline ? Visibility.Visible : Visibility.Collapsed;
        ArrowStyleHost.Visibility = arrow ? Visibility.Visible : Visibility.Collapsed;
        OutlineStyleHost.Visibility = outline ? Visibility.Visible : Visibility.Collapsed;
        if (!arrow && !outline)
        {
            PositionEditorToolbar();
            return;
        }

        if (arrow)
        {
            ArrowStyleSingleButton.Tag = _arrowStyle == ArrowStyle.Single ? "Active" : null;
            ArrowStyleDoubleButton.Tag = _arrowStyle == ArrowStyle.Double ? "Active" : null;
            ArrowStyleOpenButton.Tag = _arrowStyle == ArrowStyle.Open ? "Active" : null;
        }

        if (outline)
        {
            OutlineSolidButton.Tag = _shapeDashed ? null : "Active";
            OutlineDashedButton.Tag = _shapeDashed ? "Active" : null;
        }

        PositionEditorToolbar();
    }

    private void ArrowStyle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
            return;

        var style = button.Uid switch
        {
            "Double" => ArrowStyle.Double,
            "Open" => ArrowStyle.Open,
            _ => ArrowStyle.Single
        };

        var selectedArrow = _selectedElement is Path { Tag: ArrowAnnotation arrow } ? arrow : null;
        if (_arrowStyle == style && (selectedArrow is null || selectedArrow.Style == style))
            return;

        _arrowStyle = style;
        if (_previewShape is Path preview && preview.Tag is ArrowAnnotation drawing)
        {
            drawing.Style = style;
            RefreshArrow(preview, drawing);
        }

        if (_selectedElement is Path path && selectedArrow is not null && selectedArrow.Style != style)
        {
            SaveUndoPoint();
            selectedArrow.Style = style;
            RefreshArrow(path, selectedArrow);
            UpdateSelectionChrome();
        }

        UpdateMarkStyleStrip();
    }

    private void OutlineStyle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
            return;

        var dashed = button.Uid == "Dashed";
        var selected = IsOutlineStyleTarget(_selectedElement) ? _selectedElement as Shape : null;
        if (_shapeDashed == dashed && (selected is null || IsDashed(selected) == dashed))
            return;

        _shapeDashed = dashed;
        if (_previewShape is Shape preview && IsOutlineStyleTarget(preview))
            ApplyOutlineStyle(preview);

        if (selected is not null && IsDashed(selected) != dashed)
        {
            SaveUndoPoint();
            ApplyOutlineStyle(selected);
        }

        UpdateMarkStyleStrip();
    }

    private static bool IsOutlineStyleTarget(UIElement? element) =>
        element is Line or Ellipse
        || element is Rectangle rectangle && !IsAreaHighlight(rectangle) && !IsEffectAnnotation(rectangle);

    private void UpdateStickerStrip()
    {
        if (StickerStrip is null)
            return;

        var show = _tool == EditorTool.Sticker
                   || _selectedElement is StickerAnnotation
                   || ResolveOptionMode() == OptionMode.Sticker;
        StickerStrip.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show)
        {
            PositionEditorToolbar();
            return;
        }

        EnsureStickerPalette();
        foreach (var child in StickerPalette.Children.OfType<Button>())
            child.Tag = string.Equals(child.Uid, _activeStickerId, StringComparison.Ordinal) ? "Active" : null;

        PositionEditorToolbar();
    }

    private void EnsureStickerPalette()
    {
        if (StickerPalette.Children.Count > 0)
            return;

        foreach (var (id, label) in StickerCatalog)
        {
            var button = new Button
            {
                Uid = id,
                ToolTip = label,
                Width = 30,
                Height = 30,
                Margin = new Thickness(1),
                Focusable = false,
                FocusVisualStyle = null,
                Style = (Style)FindResource("EditorToolButton")
            };
            System.Windows.Automation.AutomationProperties.SetName(button, label);

            if (id.StartsWith("emoji:", StringComparison.Ordinal))
            {
                button.Content = new TextBlock
                {
                    Text = id["emoji:".Length..],
                    FontSize = 15,
                    FontFamily = new System.Windows.Media.FontFamily("Segoe UI Emoji"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, -1, 0, 0)
                };
            }
            else
            {
                var preview = new StickerAnnotation(id, Color.FromRgb(0x00, 0xAA, 0x4F))
                {
                    Width = 18,
                    Height = 18,
                    IsHitTestVisible = false
                };
                button.Content = preview;
            }

            button.Click += StickerPick_Click;
            StickerPalette.Children.Add(button);
        }
    }

    private void StickerPick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || string.IsNullOrWhiteSpace(button.Uid))
            return;

        _activeStickerId = button.Uid;
        if (_tool != EditorTool.Sticker)
            SetTool(EditorTool.Sticker);
        else
            UpdateStickerStrip();

        if (_selectedElement is StickerAnnotation selected
            && !string.Equals(selected.StickerId, _activeStickerId, StringComparison.Ordinal))
        {
            // Swap glyph on the selected sticker when picking from the strip.
            SaveUndoPoint();
            var left = InkCanvas.GetLeft(selected);
            var top = InkCanvas.GetTop(selected);
            if (double.IsNaN(left)) left = 0;
            if (double.IsNaN(top)) top = 0;
            var replacement = new StickerAnnotation(_activeStickerId, selected.IsIcon ? selected.Color : _annotationColor)
            {
                Width = selected.Width,
                Height = selected.Height
            };
            var index = AnnotationCanvas.Children.IndexOf(selected);
            AnnotationCanvas.Children.Remove(selected);
            PlaceElement(replacement, left, top);
            if (index >= 0 && index <= AnnotationCanvas.Children.Count)
                AnnotationCanvas.Children.Insert(index, replacement);
            else
                AnnotationCanvas.Children.Add(replacement);
            SelectAnnotationElement(replacement);
        }
    }

    private void OptionSlider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _optionSliderDragging = true;
        if (_selectedElement is null && _selectedStroke is null)
            return;
        // Capture undo lazily on the first real change so the thumb stays responsive.
        _optionEditUndo = null;
        _optionEditDirty = false;
    }

    private void OptionSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) =>
        EndOptionSliderDrag();

    private void OptionSlider_LostMouseCapture(object sender, MouseEventArgs e) =>
        EndOptionSliderDrag();

    private void EndOptionSliderDrag()
    {
        if (!_optionSliderDragging)
            return;

        _optionSliderDragging = false;
        FlushPendingEffectPreview();
        if (_selectedElement is not null || _selectedStroke is not null)
            UpdateSelectionChrome();
        CommitOptionEditUndo();
    }

    private void EnsureOptionEditUndo()
    {
        if (_optionEditUndo is not null)
            return;
        if (_selectedElement is null && _selectedStroke is null)
            return;
        _optionEditUndo = CaptureAnnotationSnapshot();
    }

    private void CommitOptionEditUndo()
    {
        if (_optionEditDirty && _optionEditUndo is not null)
            SaveUndoPointFrom(_optionEditUndo);
        _optionEditUndo = null;
        _optionEditDirty = false;
    }

    private void ScheduleEffectPreviewRefresh(Rectangle effect)
    {
        _pendingEffectPreview = effect;
        // Apply block size immediately; rebuild the mosaic on the next tick so the
        // slider thumb keeps moving while strength changes.
        _effectPreviewTimer ??= new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _effectPreviewTimer.Tick -= EffectPreviewTimer_Tick;
        _effectPreviewTimer.Tick += EffectPreviewTimer_Tick;
        _effectPreviewTimer.Stop();
        _effectPreviewTimer.Start();
    }

    private void EffectPreviewTimer_Tick(object? sender, EventArgs e)
    {
        _effectPreviewTimer?.Stop();
        FlushPendingEffectPreview();
    }

    private void FlushPendingEffectPreview()
    {
        _effectPreviewTimer?.Stop();
        if (_pendingEffectPreview is null)
            return;
        var effect = _pendingEffectPreview;
        _pendingEffectPreview = null;
        if (AnnotationCanvas.Children.Contains(effect))
            RefreshEffectPreview(effect);
    }

    private void OptionPrimarySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressOptionSync || OptionsStrip?.Visibility != Visibility.Visible)
            return;

        var mode = ResolveOptionMode();
        var value = e.NewValue;
        switch (mode)
        {
            case OptionMode.Pen:
                _penThickness = Math.Clamp(Math.Round(value), 1, 24);
                OptionPrimaryValue.Text = $"{_penThickness:0}";
                if (_tool is EditorTool.Pen or EditorTool.Highlight)
                    ApplyDrawingAttributes();
                ApplyPrimaryOptionToSelection(mode, _penThickness);
                break;
            case OptionMode.Highlight:
                _highlightThickness = Math.Clamp(Math.Round(value), 8, 48);
                OptionPrimaryValue.Text = $"{_highlightThickness:0}";
                if (_tool is EditorTool.Pen or EditorTool.Highlight)
                    ApplyDrawingAttributes();
                ApplyPrimaryOptionToSelection(mode, _highlightThickness);
                break;
            case OptionMode.AreaHighlight:
                var areaPct = (int)Math.Clamp(Math.Round(value), 20, 90);
                var nextAreaAlpha = (byte)Math.Clamp((int)Math.Round(areaPct * 255d / 100d), 40, 230);
                OptionPrimaryValue.Text = $"{areaPct}%";
                if (nextAreaAlpha != _areaHighlightAlpha && AnnotationCanvas.Children.OfType<Rectangle>().Any(IsAreaHighlight))
                {
                    _optionEditUndo ??= CaptureAnnotationSnapshot();
                    _optionEditDirty = true;
                }
                _areaHighlightAlpha = nextAreaAlpha;
                RefreshAreaHighlightDim();
                break;
            case OptionMode.Shape:
                _shapeThickness = Math.Clamp(Math.Round(value), 1, 24);
                OptionPrimaryValue.Text = $"{_shapeThickness:0}";
                ApplyPrimaryOptionToSelection(mode, _shapeThickness);
                break;
            case OptionMode.Text:
                _textFontSize = Math.Clamp(Math.Round(value), 10, 72);
                OptionPrimaryValue.Text = $"{_textFontSize:0}";
                ApplyPrimaryOptionToSelection(mode, _textFontSize);
                break;
            case OptionMode.Number:
                _numberSize = Math.Clamp(Math.Round(value), 18, 72);
                OptionPrimaryValue.Text = $"{_numberSize:0}";
                ApplyPrimaryOptionToSelection(mode, _numberSize);
                break;
            case OptionMode.Sticker:
                _stickerSize = Math.Clamp(Math.Round(value), 24, 96);
                OptionPrimaryValue.Text = $"{_stickerSize:0}";
                ApplyPrimaryOptionToSelection(mode, _stickerSize);
                break;
            case OptionMode.Blur:
                _blurBlockSize = (int)Math.Clamp(Math.Round(value), 3, 24);
                OptionPrimaryValue.Text = $"{_blurBlockSize}";
                ApplyPrimaryOptionToSelection(mode, _blurBlockSize);
                break;
            case OptionMode.Pixelate:
                _pixelateBlockSize = (int)Math.Clamp(Math.Round(value), 4, 48);
                OptionPrimaryValue.Text = $"{_pixelateBlockSize}";
                ApplyPrimaryOptionToSelection(mode, _pixelateBlockSize);
                break;
        }
    }

    private void OptionSecondarySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressOptionSync || OptionsStrip?.Visibility != Visibility.Visible)
            return;
        if (ResolveOptionMode() != OptionMode.Highlight)
            return;

        var pct = (int)Math.Clamp(Math.Round(e.NewValue), 20, 90);
        _highlightAlpha = (byte)Math.Clamp((int)Math.Round(pct * 255d / 100d), 40, 230);
        OptionSecondaryValue.Text = $"{pct}%";
        if (_tool is EditorTool.Pen or EditorTool.Highlight)
            ApplyDrawingAttributes();

        if (_selectedStroke is { DrawingAttributes.IsHighlighter: true })
        {
            EnsureOptionEditUndo();
            _optionEditDirty = true;
            // Mutate in place so InkCanvas repaints on every tick while dragging.
            var attrs = _selectedStroke.DrawingAttributes;
            attrs.Color = Color.FromArgb(_highlightAlpha, attrs.Color.R, attrs.Color.G, attrs.Color.B);
            if (!_optionSliderDragging)
                UpdateSelectionChrome();
        }
    }

    private void ApplyPrimaryOptionToSelection(OptionMode mode, double value)
    {
        if (_selectedStroke is not null)
        {
            if (mode is not (OptionMode.Pen or OptionMode.Highlight))
                return;
            EnsureOptionEditUndo();
            _optionEditDirty = true;
            // Mutate in place — replacing DrawingAttributes can defer the visual until mouse-up.
            var attrs = _selectedStroke.DrawingAttributes;
            attrs.Width = value;
            attrs.Height = value;
            if (!_optionSliderDragging)
                UpdateSelectionChrome();
            return;
        }

        if (_selectedElement is null)
            return;

        EnsureOptionEditUndo();
        _optionEditDirty = true;
        switch (mode)
        {
            case OptionMode.AreaHighlight when _selectedElement is Rectangle area && IsAreaHighlight(area):
                RefreshAreaHighlightDim();
                break;
            case OptionMode.Shape when _selectedElement is Shape shape && !IsEffectAnnotation(shape) && !IsAreaHighlight(shape):
                shape.StrokeThickness = value;
                if (shape is Path path && path.Tag is ArrowAnnotation arrow)
                    RefreshArrow(path, arrow);
                break;
            case OptionMode.Text when _selectedElement is TextBlock text:
                text.FontSize = value;
                break;
            case OptionMode.Number when _selectedElement is StepMarker marker:
                var centerX = (double.IsNaN(InkCanvas.GetLeft(marker)) ? 0 : InkCanvas.GetLeft(marker)) + marker.Width / 2;
                var centerY = (double.IsNaN(InkCanvas.GetTop(marker)) ? 0 : InkCanvas.GetTop(marker)) + marker.Height / 2;
                marker.Width = value;
                marker.Height = value;
                PlaceElement(marker, centerX - value / 2, centerY - value / 2);
                marker.InvalidateVisual();
                break;
            case OptionMode.Sticker when _selectedElement is StickerAnnotation sticker:
                var stickerCx = (double.IsNaN(InkCanvas.GetLeft(sticker)) ? 0 : InkCanvas.GetLeft(sticker)) + sticker.Width / 2;
                var stickerCy = (double.IsNaN(InkCanvas.GetTop(sticker)) ? 0 : InkCanvas.GetTop(sticker)) + sticker.Height / 2;
                sticker.Width = value;
                sticker.Height = value;
                PlaceElement(sticker, stickerCx - value / 2, stickerCy - value / 2);
                sticker.InvalidateVisual();
                break;
            case OptionMode.Blur or OptionMode.Pixelate when _selectedElement is Rectangle effect && IsEffectAnnotation(effect):
                if (effect.Tag is EffectAnnotation annotation)
                {
                    annotation.BlockSize = (int)Math.Round(value);
                    if (_optionSliderDragging)
                        ScheduleEffectPreviewRefresh(effect);
                    else
                        RefreshEffectPreview(effect);
                }
                break;
        }

        if (!_optionSliderDragging)
            UpdateSelectionChrome();
    }

    private void UpdateActiveToolButton()
    {
        foreach (var button in new[]
                 {
                     PenButton, HighlightButton, ArrowButton, LineButton, RectangleButton, AreaHighlightButton, EllipseButton,
                     TextButton, NumberButton, StickerButton, BlurButton, PixelateButton, EraseButton, SelectButton
                 })
            button.Tag = null;

        Button active = _tool switch
        {
            EditorTool.Pen => PenButton,
            EditorTool.Highlight => HighlightButton,
            EditorTool.Arrow => ArrowButton,
            EditorTool.Line => LineButton,
            EditorTool.Rectangle => RectangleButton,
            EditorTool.AreaHighlight => AreaHighlightButton,
            EditorTool.Ellipse => EllipseButton,
            EditorTool.Text => TextButton,
            EditorTool.Number => NumberButton,
            EditorTool.Sticker => StickerButton,
            EditorTool.Blur => BlurButton,
            EditorTool.Pixelate => PixelateButton,
            EditorTool.Erase => EraseButton,
            _ => SelectButton
        };
        active.Tag = "Active";
    }

    private void Pen_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Pen);
    private void Highlight_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Highlight);
    private void Erase_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Erase);
    private void Select_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Select);
    private void Arrow_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Arrow);
    private void Line_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Line);
    private void Rectangle_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Rectangle);
    private void AreaHighlight_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.AreaHighlight);
    private void Ellipse_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Ellipse);
    private void Text_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Text);
    private void Number_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Number);
    private void Sticker_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Sticker);
    private void Blur_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Blur);
    private void Pixelate_Click(object sender, RoutedEventArgs e) => SetTool(EditorTool.Pixelate);

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // While typing a text annotation, never steal keys (especially Space → copy/close).
        if (IsEditingTextAnnotation())
            return;

        if (AppShortcuts.Matches(e, Shortcut(ShortcutId.EditorClose)))
        {
            if (_selectedElement is not null || _selectedStroke is not null)
            {
                ClearAnnotationSelection();
                e.Handled = true;
                return;
            }

            Close();
            e.Handled = true;
            return;
        }

        if (AppShortcuts.Matches(e, Shortcut(ShortcutId.EditorRedoAlternate)) ||
            AppShortcuts.Matches(e, Shortcut(ShortcutId.EditorRedo)))
        {
            Redo_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (AppShortcuts.Matches(e, Shortcut(ShortcutId.EditorUndo)))
        {
            Undo_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (AppShortcuts.Matches(e, Shortcut(ShortcutId.EditorDelete)))
        {
            DeleteSelection();
            e.Handled = true;
        }
        else if (AppShortcuts.MatchesCopy(e, Shortcut(ShortcutId.EditorCopy)))
        {
            if (e.IsRepeat || _suppressSpaceCopy || !_editorReadyForSpace)
            {
                e.Handled = true;
                return;
            }

            CopyAndClose();
            e.Handled = true;
        }
    }

    private bool IsEditingTextAnnotation() =>
        _inlineTextHost is not null || Keyboard.FocusedElement is TextBox;

    private void DeleteSelection_Click(object sender, RoutedEventArgs e) => DeleteSelection();

    private void DeleteSelection()
    {
        CommitInlineText(save: false);

        if (_selectedElement is not null || _selectedStroke is not null)
        {
            SaveUndoPoint();
            if (_selectedElement is not null)
                AnnotationCanvas.Children.Remove(_selectedElement);
            if (_selectedStroke is not null)
                AnnotationCanvas.Strokes.Remove(_selectedStroke);
            ClearAnnotationSelection();
            RefreshAreaHighlightDim();
            return;
        }

        var selectedStrokes = AnnotationCanvas.GetSelectedStrokes();
        var selectedElements = AnnotationCanvas.GetSelectedElements().Cast<UIElement>().ToArray();
        if (selectedStrokes.Count > 0 || selectedElements.Length > 0)
        {
            SaveUndoPoint();
            selectedStrokes.Clear();
            foreach (var element in selectedElements)
                AnnotationCanvas.Children.Remove(element);
            RefreshAreaHighlightDim();
            return;
        }

        // Nothing selected: remove the most recent annotation so Delete always does something useful.
        for (var i = AnnotationCanvas.Children.Count - 1; i >= 0; i--)
        {
            if (AnnotationCanvas.Children[i] is not UIElement child || !IsMovableAnnotation(child))
                continue;

            SaveUndoPoint();
            AnnotationCanvas.Children.RemoveAt(i);
            RefreshAreaHighlightDim();
            return;
        }

        if (AnnotationCanvas.Strokes.Count > 0)
        {
            SaveUndoPoint();
            AnnotationCanvas.Strokes.RemoveAt(AnnotationCanvas.Strokes.Count - 1);
        }
    }

    private BitmapSource RenderAnnotatedImage()
    {
        if (PreviewImage.Source is not BitmapSource source || source.PixelWidth < 1 || source.PixelHeight < 1)
            throw new InvalidOperationException("There is no screenshot to copy.");

        var pixelWidth = source.PixelWidth;
        var pixelHeight = source.PixelHeight;
        var dpiX = source.DpiX > 0 ? source.DpiX : 96d;
        var dpiY = source.DpiY > 0 ? source.DpiY : 96d;

        // Draw the captured pixels directly. Rendering the live editor visual copies the
        // dark window behind it, which is what turned a paste into a black image.
        var effectRegions = CollectEffectRegions().ToArray();
        var hidden = new List<(UIElement Element, Visibility Visibility)>();
        void hide(UIElement? element)
        {
            if (element is null || element.Visibility == Visibility.Collapsed)
                return;
            hidden.Add((element, element.Visibility));
            element.Visibility = Visibility.Collapsed;
        }

        hide(_selectionChrome);
        foreach (var handle in _resizeHandles.Values)
            hide(handle);
        foreach (var effect in AnnotationCanvas.Children.OfType<UIElement>().Where(IsEffectAnnotation))
            hide(effect);

        var canvasBackground = AnnotationCanvas.Background;
        try
        {
            AnnotationCanvas.Background = Brushes.Transparent;
            BitmapSource output = DrawCapturedImage(source);
            foreach (var (bounds, block) in effectRegions)
                output = ApplyMosaicToBitmap(output, bounds, block);

            var overlay = RenderAnnotationLayer(pixelWidth, pixelHeight, dpiX, dpiY);
            return CompositeOver(output, overlay);
        }
        finally
        {
            AnnotationCanvas.Background = canvasBackground;
            foreach (var (element, visibility) in hidden)
                element.Visibility = visibility;
        }
    }

    private static BitmapSource DrawCapturedImage(BitmapSource source)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, source.PixelWidth, source.PixelHeight));
            context.DrawImage(source, new Rect(0, 0, source.PixelWidth, source.PixelHeight));
        }

        var rendered = new RenderTargetBitmap(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY, PixelFormats.Pbgra32);
        rendered.Render(visual);
        rendered.Freeze();
        return rendered;
    }

    private BitmapSource RenderAnnotationLayer(int pixelWidth, int pixelHeight, double dpiX, double dpiY)
    {
        var dipWidth = AnnotationCanvas.Width > 1 ? AnnotationCanvas.Width : pixelWidth;
        var dipHeight = AnnotationCanvas.Height > 1 ? AnnotationCanvas.Height : pixelHeight;
        AnnotationCanvas.Measure(new Size(dipWidth, dipHeight));
        AnnotationCanvas.Arrange(new Rect(0, 0, dipWidth, dipHeight));
        AnnotationCanvas.UpdateLayout();

        var brush = new VisualBrush(AnnotationCanvas)
        {
            Stretch = Stretch.Fill,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, dipWidth, dipHeight)
        };
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawRectangle(brush, null, new Rect(0, 0, pixelWidth, pixelHeight));

        var rendered = new RenderTargetBitmap(pixelWidth, pixelHeight, dpiX, dpiY, PixelFormats.Pbgra32);
        rendered.Render(visual);
        rendered.Freeze();
        return rendered;
    }

    private static BitmapSource CompositeOver(BitmapSource baseImage, BitmapSource overlay)
    {
        var width = baseImage.PixelWidth;
        var height = baseImage.PixelHeight;
        var dpiX = baseImage.DpiX > 0 ? baseImage.DpiX : 96d;
        var dpiY = baseImage.DpiY > 0 ? baseImage.DpiY : 96d;
        var bottom = new FormatConvertedBitmap(baseImage, PixelFormats.Bgra32, null, 0);
        var top = new FormatConvertedBitmap(overlay, PixelFormats.Pbgra32, null, 0);
        var stride = width * 4;
        var pixels = new byte[stride * height];
        var marks = new byte[stride * height];
        bottom.CopyPixels(pixels, stride, 0);
        top.CopyPixels(marks, stride, 0);

        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = marks[i + 3];
            if (alpha <= 0)
            {
                pixels[i + 3] = 255;
                continue;
            }

            if (alpha >= 255)
            {
                pixels[i] = marks[i];
                pixels[i + 1] = marks[i + 1];
                pixels[i + 2] = marks[i + 2];
                pixels[i + 3] = 255;
                continue;
            }

            var inverse = 255 - alpha;
            pixels[i] = (byte)(marks[i] + pixels[i] * inverse / 255);
            pixels[i + 1] = (byte)(marks[i + 1] + pixels[i + 1] * inverse / 255);
            pixels[i + 2] = (byte)(marks[i + 2] + pixels[i + 2] * inverse / 255);
            pixels[i + 3] = 255;
        }

        var result = new WriteableBitmap(width, height, dpiX, dpiY, PixelFormats.Bgra32, null);
        result.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
        result.Freeze();
        return result;
    }

    private void SaveUndoPoint() => SaveUndoPointFrom(CaptureAnnotationSnapshot());

    private void SaveUndoPointFrom(AnnotationSnapshot snapshot)
    {
        _undo.Push(snapshot);
        _redo.Clear();
    }

    private void ApplySnapshot(AnnotationSnapshot snapshot)
    {
        ClearAnnotationSelection();
        AnnotationCanvas.Strokes.Clear();
        AnnotationCanvas.Children.Clear();
        _areaHighlightDim = null;
        _resizeHandles.Clear();
        _previewShape = null;

        if (_inPlaceMode && snapshot.RegionBounds is Rect region)
        {
            _pendingRegion = null;
            _regionBounds = region;
            UpdateInPlaceLayout();
        }

        foreach (var stroke in snapshot.Strokes)
            AnnotationCanvas.Strokes.Add(stroke.Clone());
        foreach (var element in snapshot.Elements)
            AnnotationCanvas.Children.Add(CloneAnnotation(element));
        _areaHighlightAlpha = snapshot.AreaHighlightAlpha;
        // Always derive the next number from what's on the canvas (fills gaps after delete/undo).
        _stepNumber = NextAvailableStepNumber();
        var markers = AnnotationCanvas.Children.OfType<StepMarker>().ToArray();
        if (_lastPlacedStepLabel is not null &&
            markers.All(marker => !string.Equals(marker.Text, _lastPlacedStepLabel, StringComparison.Ordinal)))
            _lastPlacedStepLabel = markers.LastOrDefault()?.Text;
        foreach (var effect in AnnotationCanvas.Children.OfType<Rectangle>().Where(IsEffectAnnotation))
            RefreshEffectPreview(effect);
        RefreshAreaHighlightDim();

        UpdateOptionsStrip();
        UpdateNumberStyleStrip();
        UpdateStickerStrip();
        UpdateMarkStyleStrip();
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_undo.Count == 0)
            return;
        _redo.Push(CaptureAnnotationSnapshot());
        ApplySnapshot(_undo.Pop());
    }

    private void Redo_Click(object sender, RoutedEventArgs e)
    {
        if (_redo.Count == 0)
            return;
        _undo.Push(CaptureAnnotationSnapshot());
        ApplySnapshot(_redo.Pop());
    }

    private void AnnotationCanvas_StrokeCollected(object sender, InkCanvasStrokeCollectedEventArgs e)
    {
        // Stroke undo is captured on pointer-down so the complete previous state is retained.
        if (_tool is not (EditorTool.Pen or EditorTool.Highlight))
            return;

        if (!ConstrainHeld())
            return;

        var points = e.Stroke.StylusPoints;
        if (points.Count < 2)
            return;

        var start = new Point(points[0].X, points[0].Y);
        var end = SnapPointToAxisOrDiagonal(start, new Point(points[^1].X, points[^1].Y));
        e.Stroke.StylusPoints = new StylusPointCollection
        {
            new StylusPoint(start.X, start.Y),
            new StylusPoint(end.X, end.Y)
        };
    }

    private void AnnotationCanvas_StrokeErasing(object sender, InkCanvasStrokeErasingEventArgs e)
    {
        if (!_drawing)
        {
            _beforeAction = CaptureAnnotationSnapshot();
            _drawing = true;
            _eraseChanged = false;
        }
        _eraseChanged = true;
    }

    private void AnnotationCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var position = e.GetPosition(AnnotationCanvas);

        if (_inlineTextHost is not null && !_inlineTextHost.IsMouseOver)
            CommitInlineText(save: true);

        // A mark already on the capture can be moved or resized without switching to Select.
        if (_tool != EditorTool.Erase && (_inlineTextHost is null || !_inlineTextHost.IsMouseOver)
            && TryBeginDirectEdit(position))
        {
            e.Handled = true;
            return;
        }

        if (_tool is EditorTool.Pen or EditorTool.Highlight)
        {
            if (_selectedElement is not null || _selectedStroke is not null)
                ClearAnnotationSelection();

            _beforeAction = CaptureAnnotationSnapshot();
            _drawing = true;
            _start = position;
            if (ConstrainHeld())
            {
                // Straight ink: suppress freehand and draw a constrained stroke preview.
                _inkStraightMode = true;
                AnnotationCanvas.EditingMode = InkCanvasEditingMode.None;
                var brush = new SolidColorBrush(GetStrokeColor());
                brush.Freeze();
                _previewShape = new Line
                {
                    Stroke = brush,
                    StrokeThickness = _tool == EditorTool.Highlight ? _highlightThickness : _penThickness,
                    Opacity = _tool == EditorTool.Highlight ? _highlightAlpha / 255d : 1,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                AnnotationCanvas.Children.Add(_previewShape);
                UpdateShape(ConstrainDrawingPoint(position));
                AnnotationCanvas.CaptureMouse();
                e.Handled = true;
            }
            else
            {
                _inkStraightMode = false;
            }

            return;
        }

        if (_tool == EditorTool.Erase)
        {
            _beforeAction = CaptureAnnotationSnapshot();
            _drawing = true;
            _eraseChanged = false;
            EraseAt(position);
            AnnotationCanvas.CaptureMouse();
            e.Handled = true;
            return;
        }

        if (_tool == EditorTool.Select)
        {
            BeginSelectionAt(position);
            e.Handled = true;
            return;
        }

        if (_selectedElement is not null || _selectedStroke is not null)
            ClearAnnotationSelection();

        _start = position;
        _beforeAction = CaptureAnnotationSnapshot();
        _drawing = true;

        if (_tool == EditorTool.Text)
        {
            BeginInlineText(position);
            _drawing = false;
            e.Handled = true;
            return;
        }

        if (_tool == EditorTool.Number)
        {
            if (_beforeAction is { } beforeNumber)
                SaveUndoPointFrom(beforeNumber);
            var half = _numberSize / 2;
            var nest = StepNumbering.SupportsNesting(_numberingStyle)
                       && (_numberNestMode || ConstrainHeld());
            var label = AllocateNextStepLabel(nest);
            var marker = new StepMarker(label, _annotationColor)
            {
                Width = _numberSize,
                Height = _numberSize
            };
            PlaceElement(marker, _start.X - half, _start.Y - half);
            AnnotationCanvas.Children.Add(marker);
            _lastPlacedStepLabel = label;
            _stepNumber = NextAvailableStepNumber();
            _drawing = false;
            e.Handled = true;
            return;
        }

        if (_tool == EditorTool.Sticker)
        {
            if (_beforeAction is { } beforeSticker)
                SaveUndoPointFrom(beforeSticker);
            var half = _stickerSize / 2;
            var sticker = new StickerAnnotation(_activeStickerId, _annotationColor)
            {
                Width = _stickerSize,
                Height = _stickerSize
            };
            PlaceElement(sticker, _start.X - half, _start.Y - half);
            AnnotationCanvas.Children.Add(sticker);
            _drawing = false;
            e.Handled = true;
            return;
        }

        if (_tool is EditorTool.Arrow or EditorTool.Line or EditorTool.Rectangle or EditorTool.AreaHighlight or EditorTool.Ellipse)
        {
            _previewShape = CreateShape(_tool);
            AnnotationCanvas.Children.Add(_previewShape);
            UpdateShape(ConstrainDrawingPoint(position));
            AnnotationCanvas.CaptureMouse();
            e.Handled = true;
            return;
        }

        if (_tool is EditorTool.Blur or EditorTool.Pixelate)
        {
            _previewShape = CreateEffectShape(_tool == EditorTool.Blur);
            AnnotationCanvas.Children.Add(_previewShape);
            UpdateShape(ConstrainDrawingPoint(position));
            AnnotationCanvas.CaptureMouse();
            e.Handled = true;
        }
    }

    private void AnnotationCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        var position = e.GetPosition(AnnotationCanvas);
        if (_selectionResizing)
        {
            ResizeSelectionTo(position);
            e.Handled = true;
            return;
        }

        if (_selectionMoving)
        {
            MoveSelectionTo(position);
            e.Handled = true;
            return;
        }

        if (!_drawing)
        {
            UpdateHoverEditCursor(position);
            return;
        }

        if (_tool == EditorTool.Erase)
        {
            EraseAt(position);
            e.Handled = true;
        }
        else if (_previewShape is not null)
        {
            UpdateShape(ConstrainDrawingPoint(position));
            e.Handled = true;
        }
    }

    private void AnnotationCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_selectionResizing)
        {
            EndSelectionResize();
            e.Handled = true;
            return;
        }

        if (_selectionMoving)
        {
            EndSelectionMove();
            e.Handled = true;
            return;
        }

        if (!_drawing)
            return;

        if (_tool is EditorTool.Pen or EditorTool.Highlight)
        {
            if (_inkStraightMode && _previewShape is Line preview)
            {
                var straightEnd = ConstrainDrawingPoint(e.GetPosition(AnnotationCanvas));
                UpdateShape(straightEnd);
                AnnotationCanvas.Children.Remove(preview);
                _previewShape = null;
                AnnotationCanvas.ReleaseMouseCapture();
                _inkStraightMode = false;
                _drawing = false;
                e.Handled = true;

                if (Math.Abs(straightEnd.X - _start.X) >= 2 || Math.Abs(straightEnd.Y - _start.Y) >= 2)
                {
                    if (_beforeAction is not null)
                        SaveUndoPointFrom(_beforeAction);
                    var attrs = AnnotationCanvas.DefaultDrawingAttributes.Clone();
                    var stroke = new Stroke(new StylusPointCollection
                    {
                        new StylusPoint(_start.X, _start.Y),
                        new StylusPoint(straightEnd.X, straightEnd.Y)
                    }, attrs);
                    AnnotationCanvas.Strokes.Add(stroke);
                }

                AnnotationCanvas.EditingMode = InkCanvasEditingMode.Ink;
                return;
            }

            _drawing = false;
            _inkStraightMode = false;
            if (_beforeAction is not null)
                SaveUndoPointFrom(_beforeAction);
            return;
        }

        if (_tool == EditorTool.Erase)
        {
            _drawing = false;
            AnnotationCanvas.ReleaseMouseCapture();
            if (_beforeAction is not null && _eraseChanged)
                SaveUndoPointFrom(_beforeAction);
            _eraseChanged = false;
            e.Handled = true;
            return;
        }

        if (_previewShape is null)
        {
            _drawing = false;
            return;
        }

        AnnotationCanvas.ReleaseMouseCapture();
        var end = ConstrainDrawingPoint(e.GetPosition(AnnotationCanvas));
        UpdateShape(end);
        AnnotationCanvas.Children.Remove(_previewShape);
        _previewShape = null;
        _drawing = false;
        e.Handled = true;

        var rect = MakeRect(_start, end);
        // Lines/arrows can be axis-aligned (width or height ~0 with Shift). Require length, not both dims.
        if (_tool is EditorTool.Line or EditorTool.Arrow)
        {
            var length = Math.Sqrt(
                (end.X - _start.X) * (end.X - _start.X) +
                (end.Y - _start.Y) * (end.Y - _start.Y));
            if (length < 3)
                return;
        }
        else if (rect.Width < 3 || rect.Height < 3)
        {
            RefreshAreaHighlightDim();
            return;
        }

        if (_beforeAction is not null)
            SaveUndoPointFrom(_beforeAction);

        if (_tool is EditorTool.Blur or EditorTool.Pixelate)
        {
            var effect = CreateEffectShape(_tool == EditorTool.Blur);
            PlaceElement(effect, rect.Left, rect.Top);
            effect.Width = rect.Width;
            effect.Height = rect.Height;
            AnnotationCanvas.Children.Add(effect);
            RefreshEffectPreview(effect);
            return;
        }

        var shape = CreateShape(_tool);
        if (shape is Line line)
        {
            line.X1 = _start.X;
            line.Y1 = _start.Y;
            line.X2 = end.X;
            line.Y2 = end.Y;
            PlaceElement(shape, 0, 0);
        }
        else if (shape is Path arrow)
        {
            PlaceElement(arrow, 0, 0);
            arrow.Tag = new ArrowAnnotation { Start = _start, End = end, Style = _arrowStyle };
            RefreshArrow(arrow, (ArrowAnnotation)arrow.Tag);
        }
        else
        {
            PlaceElement(shape, rect.Left, rect.Top);
            shape.Width = rect.Width;
            shape.Height = rect.Height;
        }

        AnnotationCanvas.Children.Add(shape);
        RefreshAreaHighlightDim();
    }

    private Rectangle CreateEffectShape(bool blur) =>
        CreateEffectShape(blur, blur ? _blurBlockSize : _pixelateBlockSize);

    private static Rectangle CreateEffectShape(bool blur, int blockSize) => new()
    {
        Tag = new EffectAnnotation
        {
            Kind = blur ? EffectBlurTag : EffectPixelateTag,
            BlockSize = Math.Clamp(blockSize, 2, 64)
        },
        Stroke = blur
            ? new SolidColorBrush(Color.FromArgb(220, 96, 165, 250))
            : new SolidColorBrush(Color.FromArgb(220, 251, 146, 60)),
        StrokeThickness = 1.5,
        StrokeDashArray = new DoubleCollection { 4, 2 },
        Fill = blur
            ? new SolidColorBrush(Color.FromArgb(55, 96, 165, 250))
            : new SolidColorBrush(Color.FromArgb(55, 251, 146, 60))
    };

    private void RefreshEffectPreview(Rectangle effect)
    {
        if (PreviewImage.Source is not BitmapSource source)
            return;

        var kind = GetEffectKind(effect);
        if (kind is null)
            return;

        var left = InkCanvas.GetLeft(effect);
        var top = InkCanvas.GetTop(effect);
        if (double.IsNaN(left)) left = 0;
        if (double.IsNaN(top)) top = 0;
        var bounds = new Rect(left, top, Math.Max(1, effect.Width), Math.Max(1, effect.Height));
        var block = GetEffectBlockSize(effect, kind);

        try
        {
            var mosaicked = ApplyMosaicToBitmap(source, bounds, block);
            var pixels = ToPixelRect(bounds, source,
                Math.Max(1, AnnotationCanvas.Width),
                Math.Max(1, AnnotationCanvas.Height));
            if (pixels.Width < 1 || pixels.Height < 1)
                return;

            var crop = new CroppedBitmap(mosaicked, pixels);
            crop.Freeze();
            effect.Fill = new ImageBrush(crop) { Stretch = Stretch.Fill };
        }
        catch
        {
            // Keep the tinted placeholder if preview generation fails.
        }
    }

    private void RefreshAllEffectPreviews()
    {
        foreach (var effect in AnnotationCanvas.Children.OfType<Rectangle>().Where(IsEffectAnnotation))
            RefreshEffectPreview(effect);
    }

    private static string? GetEffectKind(UIElement element) => element switch
    {
        Shape { Tag: EffectAnnotation effect } => effect.Kind,
        Shape { Tag: string tag } when tag is EffectBlurTag or EffectPixelateTag => tag,
        _ => null
    };

    private Point ConstrainDrawingPoint(Point current)
    {
        if (!ConstrainHeld() && !_inkStraightMode)
            return current;

        return _tool switch
        {
            EditorTool.Line or EditorTool.Arrow or EditorTool.Pen or EditorTool.Highlight
                => SnapPointToAxisOrDiagonal(_start, current),
            EditorTool.Rectangle or EditorTool.AreaHighlight or EditorTool.Ellipse or EditorTool.Blur or EditorTool.Pixelate
                => SnapPointToSquare(_start, current),
            _ => current
        };
    }

    private Color GetStrokeColor() =>
        _tool == EditorTool.Highlight
            ? Color.FromArgb(_highlightAlpha, _annotationColor.R, _annotationColor.G, _annotationColor.B)
            : _annotationColor;

    private SolidColorBrush CreateAnnotationBrush()
    {
        var brush = new SolidColorBrush(_annotationColor);
        brush.Freeze();
        return brush;
    }

    private static bool IsAreaHighlight(UIElement element) =>
        element is Rectangle { Tag: AreaHighlightTag };

    private void RefreshAreaHighlightDim()
    {
        if (AnnotationCanvas is null)
            return;

        if (_areaHighlightDim is not null && !AnnotationCanvas.Children.Contains(_areaHighlightDim))
            _areaHighlightDim = null;

        var holes = new List<Rect>();
        foreach (var child in AnnotationCanvas.Children.OfType<Rectangle>())
        {
            if (!IsAreaHighlight(child))
                continue;
            // Keep the stroke fully on the clear side of the dim edge.
            var bounds = GetLayoutBounds(child);
            bounds.Inflate(AreaHighlightBorderThickness / 2, AreaHighlightBorderThickness / 2);
            if (bounds.Width >= 1 && bounds.Height >= 1)
                holes.Add(bounds);
        }

        if (holes.Count == 0)
        {
            if (_areaHighlightDim is not null)
            {
                AnnotationCanvas.Children.Remove(_areaHighlightDim);
                _areaHighlightDim = null;
            }
            return;
        }

        var width = AnnotationCanvas.Width;
        var height = AnnotationCanvas.Height;
        if (double.IsNaN(width) || width < 1)
            width = Math.Max(1, AnnotationCanvas.ActualWidth);
        if (double.IsNaN(height) || height < 1)
            height = Math.Max(1, AnnotationCanvas.ActualHeight);
        var fill = new SolidColorBrush(Color.FromArgb(_areaHighlightAlpha, 0, 0, 0));
        fill.Freeze();

        if (_areaHighlightDim is null)
        {
            _areaHighlightDim = new Path
            {
                Tag = AreaHighlightDimTag,
                IsHitTestVisible = false,
                Stretch = Stretch.None
            };
            AnnotationCanvas.Children.Insert(0, _areaHighlightDim);
        }
        else if (AnnotationCanvas.Children.IndexOf(_areaHighlightDim) != 0)
        {
            AnnotationCanvas.Children.Remove(_areaHighlightDim);
            AnnotationCanvas.Children.Insert(0, _areaHighlightDim);
        }

        _areaHighlightDim.Fill = fill;
        _areaHighlightDim.Data = BuildAreaHighlightDimGeometry(width, height, holes);
        PlaceElement(_areaHighlightDim, 0, 0);
    }

    private static Geometry BuildAreaHighlightDimGeometry(double width, double height, IReadOnlyList<Rect> holes)
    {
        Geometry hole = FreezeGeometry(new RectangleGeometry(holes[0]));
        for (var i = 1; i < holes.Count; i++)
        {
            hole = FreezeGeometry(new CombinedGeometry(
                GeometryCombineMode.Union,
                hole,
                FreezeGeometry(new RectangleGeometry(holes[i]))));
        }

        return FreezeGeometry(new CombinedGeometry(
            GeometryCombineMode.Exclude,
            FreezeGeometry(new RectangleGeometry(new Rect(0, 0, width, height))),
            hole));
    }

    private static Geometry FreezeGeometry(Geometry geometry)
    {
        if (geometry.CanFreeze)
            geometry.Freeze();
        return geometry;
    }

    private static int GetEffectBlockSize(UIElement element, string? kind = null)
    {
        if (element is Shape { Tag: EffectAnnotation effect })
            return Math.Clamp(effect.BlockSize <= 0 ? (effect.Kind == EffectBlurTag ? 7 : 16) : effect.BlockSize, 2, 64);

        kind ??= GetEffectKind(element);
        return kind == EffectBlurTag ? 7 : 16;
    }

    private static Point SnapPointToAxisOrDiagonal(Point start, Point current)
    {
        var dx = current.X - start.X;
        var dy = current.Y - start.Y;
        var absX = Math.Abs(dx);
        var absY = Math.Abs(dy);
        if (absX < 0.001 && absY < 0.001)
            return current;

        var angle = Math.Atan2(dy, dx) * 180d / Math.PI;
        var snapped = Math.Round(angle / 45d) * 45d;
        var radians = snapped * Math.PI / 180d;
        var length = Math.Sqrt(dx * dx + dy * dy);
        return new Point(start.X + Math.Cos(radians) * length, start.Y + Math.Sin(radians) * length);
    }

    private static Point SnapPointToSquare(Point start, Point current)
    {
        var dx = current.X - start.X;
        var dy = current.Y - start.Y;
        var side = Math.Max(Math.Abs(dx), Math.Abs(dy));
        return new Point(
            start.X + Math.Sign(dx == 0 ? 1 : dx) * side,
            start.Y + Math.Sign(dy == 0 ? 1 : dy) * side);
    }

    private Shape CreateShape(EditorTool tool)
    {
        var brush = CreateAnnotationBrush();
        var thickness = _shapeThickness;
        return tool switch
        {
            EditorTool.Line => ApplyOutlineStyle(new Line { Stroke = brush, StrokeThickness = thickness }),
            EditorTool.Arrow => new Path
            {
                Stroke = brush,
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = _arrowStyle == ArrowStyle.Open ? Brushes.Transparent : brush
            },
            EditorTool.Ellipse => ApplyOutlineStyle(new Ellipse { Stroke = brush, StrokeThickness = thickness, Fill = Brushes.Transparent }),
            EditorTool.AreaHighlight => new Rectangle
            {
                Tag = AreaHighlightTag,
                Fill = Brushes.Transparent,
                Stroke = brush,
                StrokeThickness = AreaHighlightBorderThickness,
                StrokeLineJoin = PenLineJoin.Miter,
                SnapsToDevicePixels = true
            },
            _ => ApplyOutlineStyle(new Rectangle { Stroke = brush, StrokeThickness = thickness, Fill = Brushes.Transparent })
        };
    }

    private void UpdateShape(Point end)
    {
        if (_previewShape is null)
            return;

        var rect = MakeRect(_start, end);
        if (_previewShape is Line line)
        {
            PlaceElement(line, 0, 0);
            line.X1 = _start.X;
            line.Y1 = _start.Y;
            line.X2 = end.X;
            line.Y2 = end.Y;
        }
        else if (_previewShape is Path arrow)
        {
            PlaceElement(arrow, 0, 0);
            RefreshArrow(arrow, new ArrowAnnotation { Start = _start, End = end, Style = _arrowStyle });
        }
        else
        {
            PlaceElement(_previewShape, rect.Left, rect.Top);
            _previewShape.Width = Math.Max(1, rect.Width);
            _previewShape.Height = Math.Max(1, rect.Height);
        }

        if (IsAreaHighlight(_previewShape))
            RefreshAreaHighlightDim();
    }

    private static void PlaceElement(UIElement element, double left, double top)
    {
        // InkCanvas ignores Canvas.Left/Top. Use its own attached properties so shapes
        // follow the pointer instead of sticking to the top-left corner.
        InkCanvas.SetLeft(element, left);
        InkCanvas.SetTop(element, top);
    }

    private static Geometry BuildArrowGeometry(Point start, Point end, double thickness, ArrowStyle style)
    {
        double dx = end.X - start.X, dy = end.Y - start.Y;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 1)
            return Geometry.Empty;

        thickness = Math.Clamp(thickness, 1, 24);
        double ux = dx / length, uy = dy / length;
        var headBudget = style == ArrowStyle.Double ? 0.28 : 0.42;
        double headLength = Math.Min(length * headBudget, Math.Max(10, thickness * 3.6));
        double halfWidth = Math.Max(thickness * 1.35, headLength * 0.55);
        double px = -uy * halfWidth, py = ux * halfWidth;

        var shaftStart = start;
        var shaftEnd = end;
        if (style is ArrowStyle.Single or ArrowStyle.Double)
            shaftEnd = new Point(end.X - ux * headLength, end.Y - uy * headLength);
        if (style == ArrowStyle.Double)
            shaftStart = new Point(start.X + ux * headLength, start.Y + uy * headLength);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(shaftStart, false, false);
            ctx.LineTo(shaftEnd, true, false);
            AddArrowHead(ctx, end, ux, uy, headLength, px, py, style == ArrowStyle.Open);
            if (style == ArrowStyle.Double)
                AddArrowHead(ctx, start, -ux, -uy, headLength, px, py, open: false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static void AddArrowHead(
        StreamGeometryContext ctx,
        Point tip,
        double ux,
        double uy,
        double headLength,
        double px,
        double py,
        bool open)
    {
        var basePoint = new Point(tip.X - ux * headLength, tip.Y - uy * headLength);
        var left = new Point(basePoint.X + px, basePoint.Y + py);
        var right = new Point(basePoint.X - px, basePoint.Y - py);
        if (open)
        {
            ctx.BeginFigure(left, false, false);
            ctx.LineTo(tip, true, false);
            ctx.LineTo(right, true, false);
            return;
        }

        ctx.BeginFigure(left, true, true);
        ctx.LineTo(tip, true, false);
        ctx.LineTo(right, true, false);
    }

    private static void RefreshArrow(Path path, ArrowAnnotation arrow)
    {
        path.Tag = arrow;
        path.Data = BuildArrowGeometry(arrow.Start, arrow.End, path.StrokeThickness, arrow.Style);
        path.Fill = arrow.Style == ArrowStyle.Open
            ? Brushes.Transparent
            : path.Stroke ?? Brushes.Transparent;
    }

    private static ArrowAnnotation CopyArrow(ArrowAnnotation arrow) => new()
    {
        Start = arrow.Start,
        End = arrow.End,
        Style = arrow.Style
    };

    private T ApplyOutlineStyle<T>(T shape) where T : Shape
    {
        shape.StrokeDashArray = _shapeDashed ? new DoubleCollection { 2.4, 1.8 } : null;
        return shape;
    }

    private static bool IsDashed(Shape shape) =>
        shape.StrokeDashArray is { Count: > 0 };

    private void EraseAt(Point point)
    {
        const double radius = 20;
        // Only the top mark. A number drawn on pixelation must not take the pixelation with it.
        if (EraseTopElementAt(point, radius))
            return;
        EraseTopStrokeAt(point, radius);
    }

    private bool EraseTopElementAt(Point point, double radius)
    {
        var hit = AnnotationCanvas.Children.Cast<UIElement>()
            .Where(IsMovableAnnotation)
            .Where(element => HitTestAnnotation(element, point, radius))
            .LastOrDefault();
        if (hit is null)
            return false;

        if (hit == _selectedElement)
            ClearAnnotationSelection();
        AnnotationCanvas.Children.Remove(hit);
        _eraseChanged = true;
        RefreshAreaHighlightDim();
        return true;
    }

    private void EraseTopStrokeAt(Point point, double radius)
    {
        var hits = AnnotationCanvas.Strokes.HitTest(point, radius);
        if (hits.Count == 0)
            return;

        Stroke? top = null;
        foreach (var stroke in AnnotationCanvas.Strokes)
        {
            if (hits.Contains(stroke))
                top = stroke;
        }

        if (top is null)
            return;
        if (ReferenceEquals(top, _selectedStroke))
            ClearAnnotationSelection();
        AnnotationCanvas.Strokes.Remove(top);
        _eraseChanged = true;
    }

    private void BeginSelectionAt(Point position)
    {
        if (TryBeginDirectEdit(position))
            return;

        ClearAnnotationSelection();
    }

    private bool TryBeginDirectEdit(Point position)
    {
        if (TryBeginResizeAt(position))
            return true;

        var element = HitTestTopAnnotation(position);
        if (element is not null)
        {
            SelectAnnotationElement(element);
            StartSelectionMove(position);
            return true;
        }

        var strokes = AnnotationCanvas.Strokes.HitTest(position, 14);
        if (strokes.Count > 0)
        {
            // Prefer the top-most (last drawn) stroke under the pointer.
            SelectAnnotationStroke(strokes[^1]);
            StartSelectionMove(position);
            return true;
        }

        return false;
    }

    private void UpdateHoverEditCursor(Point position)
    {
        if (_tool == EditorTool.Erase || _inlineTextHost is not null)
        {
            AnnotationCanvas.Cursor = ToolCursor();
            return;
        }

        if (_selectedElement is not null && IsResizableAnnotation(_selectedElement)
            && HitTestResizeHandle(position) is string edge)
        {
            AnnotationCanvas.Cursor = CursorForResizeEdge(edge);
            return;
        }

        var element = HitTestTopAnnotation(position);
        if (element is not null)
        {
            if (!ReferenceEquals(element, _selectedElement))
                SelectAnnotationElement(element);
            AnnotationCanvas.Cursor = Cursors.SizeAll;
            return;
        }

        var strokes = AnnotationCanvas.Strokes.HitTest(position, 14);
        if (strokes.Count > 0)
        {
            if (!ReferenceEquals(strokes[^1], _selectedStroke))
                SelectAnnotationStroke(strokes[^1]);
            AnnotationCanvas.Cursor = Cursors.SizeAll;
            return;
        }

        AnnotationCanvas.Cursor = ToolCursor();
    }

    private System.Windows.Input.Cursor ToolCursor() => _tool switch
    {
        EditorTool.Blur or EditorTool.Pixelate or EditorTool.Rectangle or EditorTool.AreaHighlight or EditorTool.Ellipse or EditorTool.Arrow or EditorTool.Line => Cursors.Cross,
        EditorTool.Erase => Cursors.Cross,
        EditorTool.Select => Cursors.Hand,
        EditorTool.Text or EditorTool.Number => Cursors.IBeam,
        EditorTool.Sticker => Cursors.Hand,
        _ => Cursors.Pen
    };

    private static System.Windows.Input.Cursor CursorForResizeEdge(string edge) => edge switch
    {
        "Start" or "End" => Cursors.Cross,
        "N" or "S" => Cursors.SizeNS,
        "E" or "W" => Cursors.SizeWE,
        "NE" or "SW" => Cursors.SizeNESW,
        _ => Cursors.SizeNWSE
    };

    private void StartSelectionMove(Point position)
    {
        _selectionMoving = true;
        _selectionDragStart = position;
        _beforeAction = CaptureAnnotationSnapshot();
        _resizeOriginGeometry = _selectedElement is not null
            ? CaptureGeometrySnapshot(_selectedElement)
            : null;

        if (_selectedElement is not null)
        {
            _selectionOriginLeft = InkCanvas.GetLeft(_selectedElement);
            _selectionOriginTop = InkCanvas.GetTop(_selectedElement);
            if (double.IsNaN(_selectionOriginLeft)) _selectionOriginLeft = 0;
            if (double.IsNaN(_selectionOriginTop)) _selectionOriginTop = 0;
        }
        else if (_selectedStroke is not null)
        {
            _selectionStrokeOrigin = new StylusPointCollection(_selectedStroke.StylusPoints);
        }

        AnnotationCanvas.CaptureMouse();
    }

    private void MoveSelectionTo(Point position)
    {
        var dx = position.X - _selectionDragStart.X;
        var dy = position.Y - _selectionDragStart.Y;

        if (_selectedElement is not null)
        {
            if (_selectedElement is Line line && _resizeOriginGeometry is (double x1, double y1, double x2, double y2, double left, double top))
            {
                line.X1 = x1;
                line.Y1 = y1;
                line.X2 = x2;
                line.Y2 = y2;
                PlaceElement(line, left + dx, top + dy);
            }
            else if (_selectedElement is Path path && _resizeOriginGeometry is ArrowAnnotation originArrow)
            {
                var moved = new ArrowAnnotation
                {
                    Start = new Point(originArrow.Start.X + dx, originArrow.Start.Y + dy),
                    End = new Point(originArrow.End.X + dx, originArrow.End.Y + dy),
                    Style = originArrow.Style
                };
                RefreshArrow(path, moved);
                PlaceElement(path, 0, 0);
            }
            else
            {
                PlaceElement(_selectedElement, _selectionOriginLeft + dx, _selectionOriginTop + dy);
            }

            if (_selectedElement is Rectangle effect && IsEffectAnnotation(effect))
                RefreshEffectPreview(effect);
            if (_selectedElement is not null && IsAreaHighlight(_selectedElement))
                RefreshAreaHighlightDim();

            UpdateSelectionChrome();
            return;
        }

        if (_selectedStroke is not null && _selectionStrokeOrigin is not null)
        {
            var moved = new StylusPointCollection(_selectionStrokeOrigin.Count);
            foreach (var point in _selectionStrokeOrigin)
                moved.Add(new StylusPoint(point.X + dx, point.Y + dy, point.PressureFactor));
            _selectedStroke.StylusPoints = moved;
            UpdateSelectionChrome();
        }
    }

    private void EndSelectionMove()
    {
        if (!_selectionMoving)
            return;

        _selectionMoving = false;
        AnnotationCanvas.ReleaseMouseCapture();

        var moved = false;
        if (_selectedElement is not null)
        {
            var left = InkCanvas.GetLeft(_selectedElement);
            var top = InkCanvas.GetTop(_selectedElement);
            if (double.IsNaN(left)) left = 0;
            if (double.IsNaN(top)) top = 0;
            moved = Math.Abs(left - _selectionOriginLeft) > 0.5 || Math.Abs(top - _selectionOriginTop) > 0.5;
            if (!moved && _selectedElement is Path { Tag: ArrowAnnotation arrow }
                && _resizeOriginGeometry is ArrowAnnotation originArrow)
            {
                moved = Math.Abs(arrow.Start.X - originArrow.Start.X) > 0.5
                        || Math.Abs(arrow.Start.Y - originArrow.Start.Y) > 0.5
                        || Math.Abs(arrow.End.X - originArrow.End.X) > 0.5
                        || Math.Abs(arrow.End.Y - originArrow.End.Y) > 0.5;
            }
        }
        else if (_selectedStroke is not null && _selectionStrokeOrigin is not null && _selectedStroke.StylusPoints.Count > 0)
        {
            var first = _selectedStroke.StylusPoints[0];
            var origin = _selectionStrokeOrigin[0];
            moved = Math.Abs(first.X - origin.X) > 0.5 || Math.Abs(first.Y - origin.Y) > 0.5;
        }

        if (moved && _beforeAction is not null)
            SaveUndoPointFrom(_beforeAction);

        _selectionStrokeOrigin = null;
        _beforeAction = null;
    }

    private void SelectAnnotationElement(UIElement element)
    {
        _selectedStroke = null;
        _selectedElement = element;
        SyncDefaultsFromSelection();
        UpdateSelectionChrome();
        UpdateOptionsStrip();
        UpdateNumberStyleStrip();
        UpdateStickerStrip();
        UpdateMarkStyleStrip();
    }

    private void SelectAnnotationStroke(Stroke stroke)
    {
        _selectedElement = null;
        _selectedStroke = stroke;
        SyncDefaultsFromSelection();
        UpdateSelectionChrome();
        UpdateOptionsStrip();
        UpdateNumberStyleStrip();
        UpdateStickerStrip();
        UpdateMarkStyleStrip();
    }

    private void ClearAnnotationSelection()
    {
        if ((_selectionMoving || _selectionResizing) && AnnotationCanvas.IsMouseCaptured)
            AnnotationCanvas.ReleaseMouseCapture();

        _selectionMoving = false;
        _selectionResizing = false;
        _resizeEdge = null;
        _selectedElement = null;
        _selectedStroke = null;
        _selectionStrokeOrigin = null;
        if (_selectionChrome is not null)
        {
            AnnotationCanvas.Children.Remove(_selectionChrome);
            _selectionChrome = null;
        }

        HideResizeHandles();
        UpdateOptionsStrip();
        UpdateNumberStyleStrip();
        UpdateStickerStrip();
        UpdateMarkStyleStrip();
    }

    private void SyncDefaultsFromSelection()
    {
        if (_selectedStroke is not null)
        {
            var attrs = _selectedStroke.DrawingAttributes;
            _annotationColor = Color.FromRgb(attrs.Color.R, attrs.Color.G, attrs.Color.B);
            if (attrs.IsHighlighter)
            {
                _highlightThickness = Math.Clamp(attrs.Width, 8, 48);
                _highlightAlpha = attrs.Color.A == 0 ? _highlightAlpha : attrs.Color.A;
            }
            else
            {
                _penThickness = Math.Clamp(attrs.Width, 1, 24);
            }

            UpdateColorSwatches();
            return;
        }

        switch (_selectedElement)
        {
            case StepMarker marker:
                _annotationColor = marker.Color;
                _numberSize = Math.Clamp(Math.Max(marker.Width, marker.Height), 18, 72);
                UpdateColorSwatches();
                break;
            case StickerAnnotation sticker:
                _activeStickerId = sticker.StickerId;
                _stickerSize = Math.Clamp(Math.Max(sticker.Width, sticker.Height), 24, 96);
                if (sticker.IsIcon)
                {
                    _annotationColor = sticker.Color;
                    UpdateColorSwatches();
                }
                break;
            case TextBlock text:
                if (text.Foreground is SolidColorBrush textBrush)
                    _annotationColor = textBrush.Color;
                _textFontSize = Math.Clamp(text.FontSize, 10, 96);
                UpdateColorSwatches();
                break;
            case Rectangle area when IsAreaHighlight(area):
                if (area.Stroke is SolidColorBrush areaBrush)
                    _annotationColor = Color.FromRgb(areaBrush.Color.R, areaBrush.Color.G, areaBrush.Color.B);
                UpdateColorSwatches();
                break;
            case Shape shape when !IsEffectAnnotation(shape):
                if (shape.Stroke is SolidColorBrush strokeBrush)
                    _annotationColor = Color.FromRgb(strokeBrush.Color.R, strokeBrush.Color.G, strokeBrush.Color.B);
                _shapeThickness = Math.Clamp(shape.StrokeThickness, 1, 24);
                if (shape is Path { Tag: ArrowAnnotation arrow })
                    _arrowStyle = arrow.Style;
                else if (shape is Line or Rectangle or Ellipse)
                    _shapeDashed = IsDashed(shape);
                UpdateColorSwatches();
                UpdateMarkStyleStrip();
                break;
            case Rectangle effect when IsEffectAnnotation(effect):
                var kind = GetEffectKind(effect);
                var block = GetEffectBlockSize(effect, kind);
                if (kind == EffectBlurTag)
                    _blurBlockSize = block;
                else
                    _pixelateBlockSize = block;
                break;
        }
    }

    private void UpdateSelectionChrome()
    {
        var bounds = GetSelectionBounds();
        if (bounds is null)
        {
            if (_selectionChrome is not null)
            {
                AnnotationCanvas.Children.Remove(_selectionChrome);
                _selectionChrome = null;
            }

            HideResizeHandles();
            return;
        }

        var rect = bounds.Value;
        rect.Inflate(4, 4);

        if (_selectionChrome is null)
        {
            _selectionChrome = new Rectangle
            {
                Tag = "SelectionChrome",
                Stroke = Brushes.White,
                StrokeThickness = 1.25,
                StrokeDashArray = new DoubleCollection { 4, 2 },
                Fill = Brushes.Transparent,
                IsHitTestVisible = false
            };
            AnnotationCanvas.Children.Add(_selectionChrome);
        }

        if (_selectedElement is not null && UsesEndpointHandles(_selectedElement))
        {
            // Lines/arrows use endpoint grips instead of a bounding-box chrome.
            if (_selectionChrome is not null)
                _selectionChrome.Visibility = Visibility.Collapsed;
            UpdateEndpointHandles(_selectedElement);
            return;
        }

        var chrome = _selectionChrome!;
        chrome.Visibility = Visibility.Visible;

        PlaceElement(chrome, rect.Left, rect.Top);
        chrome.Width = Math.Max(1, rect.Width);
        chrome.Height = Math.Max(1, rect.Height);

        // Keep chrome above the selection target.
        AnnotationCanvas.Children.Remove(chrome);
        AnnotationCanvas.Children.Add(chrome);

        if (_selectedElement is not null && IsResizableAnnotation(_selectedElement))
            UpdateResizeHandles(bounds.Value);
        else
            HideResizeHandles();
    }

    private bool IsResizableAnnotation(UIElement element) =>
        IsMovableAnnotation(element);

    private static bool UsesEndpointHandles(UIElement element) =>
        element is Line || element is Path { Tag: ArrowAnnotation };

    private static bool IsEffectAnnotation(UIElement element) =>
        GetEffectKind(element) is not null;

    private IEnumerable<(Rect Bounds, int Block)> CollectEffectRegions()
    {
        foreach (var child in AnnotationCanvas.Children.OfType<UIElement>())
        {
            var kind = GetEffectKind(child);
            if (kind is null)
                continue;
            yield return (GetLayoutBounds(child), GetEffectBlockSize(child, kind));
        }
    }

    private static Rect GetLayoutBounds(UIElement element)
    {
        var left = InkCanvas.GetLeft(element);
        var top = InkCanvas.GetTop(element);
        if (double.IsNaN(left)) left = 0;
        if (double.IsNaN(top)) top = 0;

        if (element is Line line)
        {
            return new Rect(
                Math.Min(line.X1, line.X2) + left,
                Math.Min(line.Y1, line.Y2) + top,
                Math.Max(1, Math.Abs(line.X2 - line.X1)),
                Math.Max(1, Math.Abs(line.Y2 - line.Y1)));
        }

        if (element is Path path && path.Tag is ArrowAnnotation arrow)
        {
            return new Rect(
                Math.Min(arrow.Start.X, arrow.End.X),
                Math.Min(arrow.Start.Y, arrow.End.Y),
                Math.Max(1, Math.Abs(arrow.End.X - arrow.Start.X)),
                Math.Max(1, Math.Abs(arrow.End.Y - arrow.Start.Y)));
        }

        if (element is FrameworkElement fe && !double.IsNaN(fe.Width) && !double.IsNaN(fe.Height)
            && fe.Width > 0 && fe.Height > 0)
        {
            return new Rect(left, top, fe.Width, fe.Height);
        }

        return GetAnnotationBounds(element);
    }

    private bool TryBeginResizeAt(Point position)
    {
        if (_selectedElement is null || !IsResizableAnnotation(_selectedElement))
            return false;

        var edge = HitTestResizeHandle(position);
        if (edge is null)
            return false;

        var bounds = GetLayoutBounds(_selectedElement);
        _selectionResizing = true;
        _selectionMoving = false;
        _resizeEdge = edge;
        _selectionDragStart = position;
        _resizeOriginBounds = bounds;
        _resizeOriginGeometry = CaptureGeometrySnapshot(_selectedElement);
        _beforeAction = CaptureAnnotationSnapshot();
        AnnotationCanvas.CaptureMouse();
        return true;
    }

    private object? CaptureGeometrySnapshot(UIElement element) => element switch
    {
        Line line => (line.X1, line.Y1, line.X2, line.Y2,
            double.IsNaN(InkCanvas.GetLeft(line)) ? 0 : InkCanvas.GetLeft(line),
            double.IsNaN(InkCanvas.GetTop(line)) ? 0 : InkCanvas.GetTop(line)),
        Path { Tag: ArrowAnnotation arrow } => CopyArrow(arrow),
        Path path => new ArrowAnnotation
        {
            Start = new Point(GetLayoutBounds(path).Left, GetLayoutBounds(path).Bottom),
            End = new Point(GetLayoutBounds(path).Right, GetLayoutBounds(path).Top),
            Style = _arrowStyle
        },
        TextBlock text => text.FontSize,
        Border border => (border.Width, border.Height),
        FrameworkElement fe => (fe.Width, fe.Height,
            double.IsNaN(InkCanvas.GetLeft(fe)) ? 0 : InkCanvas.GetLeft(fe),
            double.IsNaN(InkCanvas.GetTop(fe)) ? 0 : InkCanvas.GetTop(fe)),
        _ => null
    };

    private string? HitTestResizeHandle(Point position)
    {
        const double hit = 10;
        foreach (var (edge, handle) in _resizeHandles)
        {
            if (handle.Visibility != Visibility.Visible)
                continue;
            var left = InkCanvas.GetLeft(handle);
            var top = InkCanvas.GetTop(handle);
            if (double.IsNaN(left) || double.IsNaN(top))
                continue;
            var center = new Point(left + handle.Width / 2, top + handle.Height / 2);
            if (Math.Abs(position.X - center.X) <= hit && Math.Abs(position.Y - center.Y) <= hit)
                return edge;
        }

        return null;
    }

    private void EnsureResizeHandles()
    {
        if (_resizeHandles.Count > 0)
            return;

        foreach (var edge in ResizeEdges)
        {
            var isEndpoint = edge is "Start" or "End";
            var handle = new Ellipse
            {
                Tag = ResizeHandleTag,
                Width = isEndpoint ? 12 : 9,
                Height = isEndpoint ? 12 : 9,
                Fill = Brushes.White,
                Stroke = isEndpoint
                    ? new SolidColorBrush(Color.FromRgb(0xE1, 0x1D, 0x48))
                    : new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x1D)),
                StrokeThickness = isEndpoint ? 2 : 1,
                Cursor = edge is "Start" or "End" ? Cursors.Cross
                    : edge is "N" or "S" ? Cursors.SizeNS
                    : edge is "E" or "W" ? Cursors.SizeWE
                    : edge is "NE" or "SW" ? Cursors.SizeNESW
                    : Cursors.SizeNWSE
            };
            _resizeHandles[edge] = handle;
            AnnotationCanvas.Children.Add(handle);
        }
    }

    private void HideResizeHandles()
    {
        foreach (var handle in _resizeHandles.Values)
            handle.Visibility = Visibility.Collapsed;
    }

    private void PlaceHandle(string edge, double x, double y)
    {
        var handle = _resizeHandles[edge];
        handle.Visibility = Visibility.Visible;
        PlaceElement(handle, x - handle.Width / 2, y - handle.Height / 2);
        AnnotationCanvas.Children.Remove(handle);
        AnnotationCanvas.Children.Add(handle);
    }

    private void UpdateResizeHandles(Rect bounds)
    {
        EnsureResizeHandles();
        HideResizeHandles();

        PlaceHandle("NW", bounds.Left, bounds.Top);
        PlaceHandle("N", bounds.Left + bounds.Width / 2, bounds.Top);
        PlaceHandle("NE", bounds.Right, bounds.Top);
        PlaceHandle("E", bounds.Right, bounds.Top + bounds.Height / 2);
        PlaceHandle("SE", bounds.Right, bounds.Bottom);
        PlaceHandle("S", bounds.Left + bounds.Width / 2, bounds.Bottom);
        PlaceHandle("SW", bounds.Left, bounds.Bottom);
        PlaceHandle("W", bounds.Left, bounds.Top + bounds.Height / 2);
    }

    private void UpdateEndpointHandles(UIElement element)
    {
        EnsureResizeHandles();
        HideResizeHandles();

        var endpoints = GetEndpoints(element);
        if (endpoints is null)
            return;

        PlaceHandle("Start", endpoints.Value.Start.X, endpoints.Value.Start.Y);
        PlaceHandle("End", endpoints.Value.End.X, endpoints.Value.End.Y);
    }

    private (Point Start, Point End)? GetEndpoints(UIElement element)
    {
        if (element is Line line)
        {
            var left = InkCanvas.GetLeft(line);
            var top = InkCanvas.GetTop(line);
            if (double.IsNaN(left)) left = 0;
            if (double.IsNaN(top)) top = 0;
            return (new Point(line.X1 + left, line.Y1 + top), new Point(line.X2 + left, line.Y2 + top));
        }

        if (element is Path { Tag: ArrowAnnotation arrow })
            return (arrow.Start, arrow.End);

        if (element is Path path && CaptureGeometrySnapshot(path) is ArrowAnnotation inferred)
            return (inferred.Start, inferred.End);

        return null;
    }

    private void ResizeSelectionTo(Point position)
    {
        if (_selectedElement is null || _resizeEdge is null)
            return;

        if (_resizeEdge is "Start" or "End")
        {
            DragEndpointTo(position);
            return;
        }

        var left = _resizeOriginBounds.Left;
        var top = _resizeOriginBounds.Top;
        var right = _resizeOriginBounds.Right;
        var bottom = _resizeOriginBounds.Bottom;
        var dx = position.X - _selectionDragStart.X;
        var dy = position.Y - _selectionDragStart.Y;

        switch (_resizeEdge)
        {
            case "NW":
                left += dx;
                top += dy;
                break;
            case "N":
                top += dy;
                break;
            case "NE":
                right += dx;
                top += dy;
                break;
            case "E":
                right += dx;
                break;
            case "SE":
                right += dx;
                bottom += dy;
                break;
            case "S":
                bottom += dy;
                break;
            case "SW":
                left += dx;
                bottom += dy;
                break;
            case "W":
                left += dx;
                break;
        }

        // Hold the constrain key while resizing to keep a square / circle.
        if (ConstrainHeld())
        {
            var width = Math.Abs(right - left);
            var height = Math.Abs(bottom - top);
            var side = Math.Max(width, height);
            if (_resizeEdge.Contains('E'))
                right = left + Math.Sign(right - left == 0 ? 1 : right - left) * side;
            else if (_resizeEdge.Contains('W'))
                left = right - Math.Sign(right - left == 0 ? 1 : right - left) * side;
            if (_resizeEdge.Contains('S'))
                bottom = top + Math.Sign(bottom - top == 0 ? 1 : bottom - top) * side;
            else if (_resizeEdge.Contains('N'))
                top = bottom - Math.Sign(bottom - top == 0 ? 1 : bottom - top) * side;
        }

        const double minSize = 12;
        if (right - left < minSize)
        {
            if (_resizeEdge is "E" or "NE" or "SE")
                right = left + minSize;
            else
                left = right - minSize;
        }

        if (bottom - top < minSize)
        {
            if (_resizeEdge is "S" or "SE" or "SW")
                bottom = top + minSize;
            else
                top = bottom - minSize;
        }

        ApplyBoundsToElement(_selectedElement, new Rect(left, top, right - left, bottom - top));
        if (IsAreaHighlight(_selectedElement))
            RefreshAreaHighlightDim();
        UpdateSelectionChrome();
    }

    private void DragEndpointTo(Point position)
    {
        if (_selectedElement is null || _resizeEdge is null)
            return;

        Point originStart;
        Point originEnd;
        if (_resizeOriginGeometry is (double x1, double y1, double x2, double y2, double left, double top))
        {
            originStart = new Point(x1 + left, y1 + top);
            originEnd = new Point(x2 + left, y2 + top);
        }
        else if (_resizeOriginGeometry is ArrowAnnotation arrow)
        {
            originStart = arrow.Start;
            originEnd = arrow.End;
        }
        else if (GetEndpoints(_selectedElement) is { } current)
        {
            originStart = current.Start;
            originEnd = current.End;
        }
        else
        {
            return;
        }

        var anchor = _resizeEdge == "Start" ? originEnd : originStart;
        var moving = position;
        if (ConstrainHeld())
            moving = SnapPointToAxisOrDiagonal(anchor, position);

        var length = Math.Sqrt(
            (moving.X - anchor.X) * (moving.X - anchor.X) +
            (moving.Y - anchor.Y) * (moving.Y - anchor.Y));
        if (length < 3)
            return;

        var start = _resizeEdge == "Start" ? moving : originStart;
        var end = _resizeEdge == "End" ? moving : originEnd;
        // When dragging Start, keep End fixed at originEnd; when dragging End, keep Start at originStart.
        if (_resizeEdge == "Start")
            end = originEnd;
        else
            start = originStart;

        if (_selectedElement is Line line)
        {
            line.X1 = start.X;
            line.Y1 = start.Y;
            line.X2 = end.X;
            line.Y2 = end.Y;
            PlaceElement(line, 0, 0);
        }
        else if (_selectedElement is Path path)
        {
            var style = _resizeOriginGeometry is ArrowAnnotation origin ? origin.Style : _arrowStyle;
            RefreshArrow(path, new ArrowAnnotation { Start = start, End = end, Style = style });
            PlaceElement(path, 0, 0);
        }

        UpdateSelectionChrome();
    }

    private void EndSelectionResize()
    {
        if (!_selectionResizing)
            return;

        _selectionResizing = false;
        AnnotationCanvas.ReleaseMouseCapture();

        var changed = false;
        if (_selectedElement is not null)
        {
            if (_resizeEdge is "Start" or "End")
            {
                var now = GetEndpoints(_selectedElement);
                if (now is not null && _resizeOriginGeometry is not null)
                {
                    Point originStart;
                    Point originEnd;
                    if (_resizeOriginGeometry is (double x1, double y1, double x2, double y2, double left, double top))
                    {
                        originStart = new Point(x1 + left, y1 + top);
                        originEnd = new Point(x2 + left, y2 + top);
                    }
                    else if (_resizeOriginGeometry is ArrowAnnotation arrow)
                    {
                        originStart = arrow.Start;
                        originEnd = arrow.End;
                    }
                    else
                    {
                        originStart = now.Value.Start;
                        originEnd = now.Value.End;
                    }

                    changed = Math.Abs(now.Value.Start.X - originStart.X) > 0.5
                              || Math.Abs(now.Value.Start.Y - originStart.Y) > 0.5
                              || Math.Abs(now.Value.End.X - originEnd.X) > 0.5
                              || Math.Abs(now.Value.End.Y - originEnd.Y) > 0.5;
                }
            }
            else
            {
                var bounds = GetLayoutBounds(_selectedElement);
                changed = Math.Abs(bounds.Left - _resizeOriginBounds.Left) > 0.5
                          || Math.Abs(bounds.Top - _resizeOriginBounds.Top) > 0.5
                          || Math.Abs(bounds.Width - _resizeOriginBounds.Width) > 0.5
                          || Math.Abs(bounds.Height - _resizeOriginBounds.Height) > 0.5;
            }

            if (_selectedElement is Rectangle effect && IsEffectAnnotation(effect))
                RefreshEffectPreview(effect);
        }

        if (changed && _beforeAction is not null)
            SaveUndoPointFrom(_beforeAction);

        _resizeEdge = null;
        _resizeOriginGeometry = null;
        _beforeAction = null;
    }

    private void ApplyBoundsToElement(UIElement element, Rect bounds)
    {
        var old = _resizeOriginBounds;
        if (old.Width < 0.001 || old.Height < 0.001)
            return;

        double MapX(double x) => bounds.Left + (x - old.Left) / old.Width * bounds.Width;
        double MapY(double y) => bounds.Top + (y - old.Top) / old.Height * bounds.Height;

        switch (element)
        {
            case Line line when _resizeOriginGeometry is (double x1, double y1, double x2, double y2, double left, double top):
                line.X1 = MapX(x1 + left);
                line.Y1 = MapY(y1 + top);
                line.X2 = MapX(x2 + left);
                line.Y2 = MapY(y2 + top);
                PlaceElement(line, 0, 0);
                break;

            case Path path when _resizeOriginGeometry is ArrowAnnotation originArrow:
                var start = new Point(MapX(originArrow.Start.X), MapY(originArrow.Start.Y));
                var end = new Point(MapX(originArrow.End.X), MapY(originArrow.End.Y));
                RefreshArrow(path, new ArrowAnnotation { Start = start, End = end, Style = originArrow.Style });
                PlaceElement(path, 0, 0);
                break;

            case TextBlock text when _resizeOriginGeometry is double fontSize:
                PlaceElement(text, bounds.Left, bounds.Top);
                text.FontSize = Math.Max(8, fontSize * bounds.Height / old.Height);
                break;

            case Border border:
                PlaceElement(border, bounds.Left, bounds.Top);
                border.Width = Math.Max(12, bounds.Width);
                border.Height = Math.Max(12, bounds.Height);
                break;

            case FrameworkElement fe:
                PlaceElement(fe, bounds.Left, bounds.Top);
                fe.Width = Math.Max(1, bounds.Width);
                fe.Height = Math.Max(1, bounds.Height);
                if (fe is Rectangle effect && IsEffectAnnotation(effect))
                    RefreshEffectPreview(effect);
                break;
        }
    }

    private Rect? GetSelectionBounds()
    {
        if (_selectedElement is not null)
            return GetLayoutBounds(_selectedElement);

        if (_selectedStroke is not null)
        {
            var bounds = _selectedStroke.GetBounds();
            if (bounds.IsEmpty)
                return null;
            return bounds;
        }

        return null;
    }

    private bool IsMovableAnnotation(UIElement element) =>
        element != _selectionChrome
        && element != _inlineTextHost
        && element != _previewShape
        && element is not Shape { Tag: ResizeHandleTag }
        && element is not Path { Tag: AreaHighlightDimTag }
        && element is Shape or TextBlock or Border or StepMarker or StickerAnnotation;

    private UIElement? HitTestTopAnnotation(Point point)
    {
        const double radius = 12;
        return AnnotationCanvas.Children.Cast<UIElement>()
            .Where(element => element != _inlineTextHost)
            .Where(element => element != _selectionChrome)
            .Where(IsMovableAnnotation)
            .Reverse()
            .FirstOrDefault(element => HitTestAnnotation(element, point, radius));
    }

    private static Rect GetAnnotationBounds(UIElement element)
    {
        var left = InkCanvas.GetLeft(element);
        var top = InkCanvas.GetTop(element);
        if (double.IsNaN(left)) left = 0;
        if (double.IsNaN(top)) top = 0;

        Rect local;
        if (element is Line line)
        {
            local = new Rect(
                Math.Min(line.X1, line.X2),
                Math.Min(line.Y1, line.Y2),
                Math.Max(1, Math.Abs(line.X2 - line.X1)),
                Math.Max(1, Math.Abs(line.Y2 - line.Y1)));
            // Thin axis-aligned lines need a minimum hit/chrome thickness.
            if (local.Height < 8) local.Inflate(0, (8 - local.Height) / 2);
            if (local.Width < 8) local.Inflate((8 - local.Width) / 2, 0);
        }
        else if (element is Path path && path.Data is not null)
        {
            local = path.Data.Bounds;
            if (local.IsEmpty)
                local = path.RenderedGeometry.Bounds;
            if (local.IsEmpty)
                local = new Rect(0, 0, 8, 8);
            if (local.Height < 8) local.Inflate(0, (8 - local.Height) / 2);
            if (local.Width < 8) local.Inflate((8 - local.Width) / 2, 0);
        }
        else if (element is Shape shape)
        {
            var geometryBounds = shape.RenderedGeometry.Bounds;
            if (geometryBounds.IsEmpty || double.IsNaN(geometryBounds.Width))
            {
                var width = shape.ActualWidth > 0 ? shape.ActualWidth : shape.Width;
                var height = shape.ActualHeight > 0 ? shape.ActualHeight : shape.Height;
                local = new Rect(0, 0, Math.Max(1, double.IsNaN(width) ? 8 : width),
                    Math.Max(1, double.IsNaN(height) ? 8 : height));
            }
            else
            {
                local = geometryBounds;
            }
        }
        else
        {
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = element.DesiredSize;
            if (size.Width < 1 || size.Height < 1)
                size = element.RenderSize;
            local = new Rect(0, 0, Math.Max(size.Width, 8), Math.Max(size.Height, 8));
        }

        return new Rect(left + local.Left, top + local.Top, Math.Max(local.Width, 1), Math.Max(local.Height, 1));
    }

    private static bool HitTestAnnotation(UIElement element, Point point, double radius)
    {
        var left = InkCanvas.GetLeft(element);
        var top = InkCanvas.GetTop(element);
        if (double.IsNaN(left)) left = 0;
        if (double.IsNaN(top)) top = 0;
        var localPoint = new Point(point.X - left, point.Y - top);

        if (element is Line line)
            return DistanceToSegment(localPoint, new Point(line.X1, line.Y1), new Point(line.X2, line.Y2)) <= radius;

        if (element is Path path && path.Data is not null)
        {
            var strokeWidth = Math.Max(path.StrokeThickness, 1) + radius * 2;
            var pen = new Pen(Brushes.Transparent, strokeWidth);
            if (path.Data.StrokeContains(pen, localPoint, 0.25, ToleranceType.Absolute))
                return true;
            if (path.Data.FillContains(localPoint, 0.25, ToleranceType.Absolute))
                return true;
        }

        var bounds = GetAnnotationBounds(element);
        bounds.Inflate(radius, radius);
        return bounds.Contains(point);
    }

    private static double DistanceToSegment(Point point, Point a, Point b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        if (Math.Abs(dx) < 0.0001 && Math.Abs(dy) < 0.0001)
            return Math.Sqrt((point.X - a.X) * (point.X - a.X) + (point.Y - a.Y) * (point.Y - a.Y));

        var t = ((point.X - a.X) * dx + (point.Y - a.Y) * dy) / (dx * dx + dy * dy);
        t = Math.Clamp(t, 0, 1);
        var projX = a.X + t * dx;
        var projY = a.Y + t * dy;
        return Math.Sqrt((point.X - projX) * (point.X - projX) + (point.Y - projY) * (point.Y - projY));
    }

    private void BeginInlineText(Point position)
    {
        CommitInlineText(save: true);
        _inlineTextUndo = _beforeAction;

        var brush = CreateAnnotationBrush();
        _inlineTextBox = new TextBox
        {
            MinWidth = 140,
            FontSize = _textFontSize,
            FontWeight = FontWeights.SemiBold,
            Foreground = brush,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CaretBrush = brush,
            Padding = new Thickness(2, 0, 2, 0),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap
        };
        _inlineTextBox.KeyDown += InlineTextBox_KeyDown;
        _inlineTextBox.LostKeyboardFocus += (_, _) => CommitInlineText(save: true);

        _inlineTextHost = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
            BorderBrush = brush,
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 4, 6, 4),
            Child = _inlineTextBox
        };

        PlaceElement(_inlineTextHost, position.X, position.Y);
        AnnotationCanvas.Children.Add(_inlineTextHost);
        _inlineTextBox.Focus();
        Keyboard.Focus(_inlineTextBox);
        Dispatcher.BeginInvoke(() =>
        {
            _inlineTextBox?.Focus();
            Keyboard.Focus(_inlineTextBox);
        });
    }

    private void InlineTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (AppShortcuts.Matches(e, Shortcut(ShortcutId.EditorCancelText)))
        {
            CommitInlineText(save: false);
            e.Handled = true;
        }
    }

    private void CommitInlineText(bool save)
    {
        if (_inlineTextHost is null)
            return;

        var text = _inlineTextBox?.Text?.Trim() ?? string.Empty;
        var left = InkCanvas.GetLeft(_inlineTextHost);
        var top = InkCanvas.GetTop(_inlineTextHost);
        if (double.IsNaN(left)) left = 0;
        if (double.IsNaN(top)) top = 0;

        if (_inlineTextBox is not null)
            _inlineTextBox.KeyDown -= InlineTextBox_KeyDown;

        AnnotationCanvas.Children.Remove(_inlineTextHost);
        _inlineTextHost = null;
        _inlineTextBox = null;

        if (!save || string.IsNullOrWhiteSpace(text))
        {
            _inlineTextUndo = null;
            return;
        }

        if (_inlineTextUndo is not null)
            SaveUndoPointFrom(_inlineTextUndo);
        else
            SaveUndoPoint();

        var block = new TextBlock
        {
            Text = text,
            FontSize = _textFontSize,
            FontWeight = FontWeights.SemiBold,
            Foreground = CreateAnnotationBrush(),
            Background = Brushes.Transparent,
            TextWrapping = TextWrapping.Wrap
        };
        PlaceElement(block, left, top);
        AnnotationCanvas.Children.Add(block);
        _inlineTextUndo = null;
    }

    private static Rect MakeRect(Point a, Point b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private double HostWidth()
    {
        if (ActualWidth > 1)
            return ActualWidth;
        if (_coverPixels is { Width: > 0 } cover)
        {
            DisplayLayout.GetMonitorDpi(cover, out var dpiX, out _);
            return DisplayLayout.ToDip(cover.Width, dpiX);
        }

        return SystemParameters.VirtualScreenWidth;
    }

    private double HostHeight()
    {
        if (ActualHeight > 1)
            return ActualHeight;
        if (_coverPixels is { Height: > 0 } cover)
        {
            DisplayLayout.GetMonitorDpi(cover, out _, out var dpiY);
            return DisplayLayout.ToDip(cover.Height, dpiY);
        }

        return SystemParameters.VirtualScreenHeight;
    }

    private AnnotationSnapshot CaptureAnnotationSnapshot() => new()
    {
        Strokes = AnnotationCanvas.Strokes.Select(stroke => stroke.Clone()).ToArray(),
        Elements = AnnotationCanvas.Children.OfType<UIElement>().Where(IsMovableAnnotation).Select(CloneAnnotation).ToArray(),
        StepNumber = NextAvailableStepNumber(),
        AreaHighlightAlpha = _areaHighlightAlpha,
        RegionBounds = _inPlaceMode ? _regionBounds : null
    };

    /// <summary>
    /// Lowest positive integer not already used by a plain decimal step marker.
    /// Kept for undo snapshot bookkeeping; placement uses <see cref="AllocateNextStepLabel"/>.
    /// </summary>
    private int NextAvailableStepNumber()
    {
        var label = StepNumbering.NextLabel(
            NumberingStyle.Decimal,
            AnnotationCanvas.Children.OfType<StepMarker>().Select(m => m.Text),
            nest: false,
            lastPlaced: null);
        return int.TryParse(label, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : 1;
    }

    private string AllocateNextStepLabel(bool nest) =>
        StepNumbering.NextLabel(
            _numberingStyle,
            AnnotationCanvas.Children.OfType<StepMarker>().Select(m => m.Text),
            nest,
            _lastPlacedStepLabel);

    private UIElement CloneAnnotation(UIElement element)
    {
        var left = InkCanvas.GetLeft(element);
        var top = InkCanvas.GetTop(element);
        if (double.IsNaN(left)) left = 0;
        if (double.IsNaN(top)) top = 0;

        UIElement clone = element switch
        {
            StepMarker step => new StepMarker(step.Text, step.Color) { Width = step.Width, Height = step.Height },
            StickerAnnotation sticker => new StickerAnnotation(sticker.StickerId, sticker.Color)
            {
                Width = sticker.Width,
                Height = sticker.Height
            },
            TextBlock text => new TextBlock
            {
                Text = text.Text,
                FontSize = text.FontSize,
                FontWeight = text.FontWeight,
                Foreground = CloneBrush(text.Foreground),
                Background = Brushes.Transparent,
                TextWrapping = text.TextWrapping
            },
            Line line => new Line
            {
                X1 = line.X1,
                Y1 = line.Y1,
                X2 = line.X2,
                Y2 = line.Y2,
                Stroke = CloneBrush(line.Stroke),
                StrokeThickness = line.StrokeThickness,
                StrokeStartLineCap = line.StrokeStartLineCap,
                StrokeEndLineCap = line.StrokeEndLineCap,
                StrokeDashArray = CopyDashArray(line.StrokeDashArray),
                Opacity = line.Opacity
            },
            Path path => ClonePath(path),
            Rectangle rectangle when GetEffectKind(rectangle) is string kind => CloneEffect(rectangle, kind),
            Rectangle rectangle when IsAreaHighlight(rectangle) => CloneAreaHighlight(rectangle),
            Rectangle rectangle => CloneBox(new Rectangle(), rectangle),
            Ellipse ellipse => CloneBox(new Ellipse(), ellipse),
            _ => new Rectangle { Width = 8, Height = 8, Fill = Brushes.Transparent }
        };

        PlaceElement(clone, left, top);
        return clone;
    }

    private static Rectangle CloneAreaHighlight(Rectangle source)
    {
        var clone = CloneBox(new Rectangle(), source);
        clone.Tag = AreaHighlightTag;
        clone.Fill = Brushes.Transparent;
        clone.StrokeThickness = AreaHighlightBorderThickness;
        clone.StrokeDashArray = null;
        clone.StrokeLineJoin = PenLineJoin.Miter;
        clone.SnapsToDevicePixels = true;
        return clone;
    }

    private static DoubleCollection? CopyDashArray(DoubleCollection? source) =>
        source is { Count: > 0 } ? new DoubleCollection(source) : null;

    private static T CloneBox<T>(T clone, Shape source) where T : Shape
    {
        clone.Width = source.Width;
        clone.Height = source.Height;
        clone.Stroke = CloneBrush(source.Stroke);
        clone.StrokeThickness = source.StrokeThickness;
        clone.StrokeDashArray = CopyDashArray(source.StrokeDashArray);
        clone.StrokeStartLineCap = source.StrokeStartLineCap;
        clone.StrokeEndLineCap = source.StrokeEndLineCap;
        clone.Fill = source.Fill is SolidColorBrush ? CloneBrush(source.Fill) : Brushes.Transparent;
        return clone;
    }

    private static Rectangle CloneEffect(Rectangle source, string kind)
    {
        var block = GetEffectBlockSize(source, kind);
        var clone = CreateEffectShape(kind == EffectBlurTag, block);
        clone.Width = source.Width;
        clone.Height = source.Height;
        return clone;
    }

    private Path ClonePath(Path source)
    {
        var clone = new Path
        {
            Stroke = CloneBrush(source.Stroke),
            Fill = CloneBrush(source.Fill),
            StrokeThickness = source.StrokeThickness,
            StrokeStartLineCap = source.StrokeStartLineCap,
            StrokeEndLineCap = source.StrokeEndLineCap,
            StrokeLineJoin = source.StrokeLineJoin
        };
        if (source.Tag is ArrowAnnotation arrow)
        {
            var copy = CopyArrow(arrow);
            clone.Tag = copy;
            RefreshArrow(clone, copy);
        }
        else if (source.Data is not null)
        {
            clone.Data = source.Data.Clone();
        }

        return clone;
    }

    private static Brush CloneBrush(Brush? brush)
    {
        if (brush is SolidColorBrush solid)
        {
            var copy = new SolidColorBrush(solid.Color);
            copy.Freeze();
            return copy;
        }

        return Brushes.Transparent;
    }

    private BitmapSource ApplyMosaicToBitmap(BitmapSource source, Rect selection, int block)
    {
        var overlayWidth = Math.Max(1d, AnnotationCanvas.Width);
        var overlayHeight = Math.Max(1d, AnnotationCanvas.Height);
        var scaleX = source.PixelWidth / overlayWidth;
        var scaleY = source.PixelHeight / overlayHeight;
        var left = Math.Clamp(Math.Min(selection.Left, selection.Right), 0, overlayWidth);
        var top = Math.Clamp(Math.Min(selection.Top, selection.Bottom), 0, overlayHeight);
        var right = Math.Clamp(Math.Max(selection.Left, selection.Right), 0, overlayWidth);
        var bottom = Math.Clamp(Math.Max(selection.Top, selection.Bottom), 0, overlayHeight);
        var x = Math.Clamp((int)Math.Floor(left * scaleX), 0, source.PixelWidth - 1);
        var y = Math.Clamp((int)Math.Floor(top * scaleY), 0, source.PixelHeight - 1);
        var endX = Math.Clamp((int)Math.Ceiling(right * scaleX), x + 1, source.PixelWidth);
        var endY = Math.Clamp((int)Math.Ceiling(bottom * scaleY), y + 1, source.PixelHeight);
        var w = endX - x;
        var h = endY - y;
        var crop = new CroppedBitmap(source, new Int32Rect(x, y, w, h));
        var converted = new FormatConvertedBitmap(crop, PixelFormats.Bgra32, null, 0);
        var stride = w * 4;
        var pixels = new byte[h * stride];
        converted.CopyPixels(pixels, stride, 0);
        var smallW = Math.Max(1, (w + block - 1) / block);
        var smallH = Math.Max(1, (h + block - 1) / block);
        var small = new byte[smallW * smallH * 4];
        for (int by = 0; by < smallH; by++)
        for (int bx = 0; bx < smallW; bx++)
        {
            long bsum = 0, gsum = 0, rsum = 0, asum = 0, count = 0;
            for (int py = by * block; py < Math.Min(h, (by + 1) * block); py++)
            for (int px = bx * block; px < Math.Min(w, (bx + 1) * block); px++)
            {
                int i = py * stride + px * 4;
                bsum += pixels[i];
                gsum += pixels[i + 1];
                rsum += pixels[i + 2];
                asum += pixels[i + 3];
                count++;
            }

            int o = (by * smallW + bx) * 4;
            small[o] = (byte)(bsum / count);
            small[o + 1] = (byte)(gsum / count);
            small[o + 2] = (byte)(rsum / count);
            small[o + 3] = (byte)(asum / count);
        }

        var effect = new WriteableBitmap(w, h, source.DpiX, source.DpiY, PixelFormats.Bgra32, null);
        var expanded = new byte[h * stride];
        for (int py = 0; py < h; py++)
        for (int px = 0; px < w; px++)
        {
            int src = ((py / block) * smallW + (px / block)) * 4;
            Buffer.BlockCopy(small, src, expanded, py * stride + px * 4, 4);
        }

        effect.WritePixels(new Int32Rect(0, 0, w, h), expanded, stride, 0);
        effect.Freeze();
        var full = new DrawingVisual();
        using (var dc = full.RenderOpen())
        {
            dc.DrawImage(source, new Rect(0, 0, source.PixelWidth, source.PixelHeight));
            dc.DrawImage(effect, new Rect(x, y, w, h));
        }

        var rendered = new RenderTargetBitmap(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY, PixelFormats.Pbgra32);
        rendered.Render(full);
        rendered.Freeze();
        return rendered;
    }

    internal static void CopyBitmapToClipboard(BitmapSource image)
    {
        // A custom PNG block makes other apps reject the paste ("format is not possible").
        // A 24-bit picture is the format Paint, Word, and browsers accept.
        var opaque = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
        var encoder = new BmpBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(opaque));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;

        using var loaded = new System.Drawing.Bitmap(stream);
        using var bitmap = loaded.Clone(
            new System.Drawing.Rectangle(0, 0, loaded.Width, loaded.Height),
            System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        System.Windows.Forms.Clipboard.SetImage(bitmap);
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressCopyClick)
        {
            e.Handled = true;
            return;
        }

        CopyAndClose();
    }

    private void CopyAndClose()
    {
        CommitInlineText(save: true);
        try
        {
            CopyBitmapToClipboard(RenderAnnotatedImage());
            WasCopied = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Clipboard error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        CommitInlineText(save: true);
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save screenshot",
            Filter = "PNG image (*.png)|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            FileName = $"VelvetShot-{DateTime.Now:yyyyMMdd-HHmmss}.png"
        };
        _shortcutSettings.ApplyScreenshotSaveDialog(dialog);
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(RenderAnnotatedImage()));
            using var stream = File.Create(dialog.FileName);
            encoder.Save(stream);
            WasSaved = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Save error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void UpdateInPlaceLayout(bool refreshCrop = true)
    {
        if (!_inPlaceMode || _fullScreenshot is null)
            return;

        var hostWidth = HostWidth();
        var hostHeight = HostHeight();
        if (hostWidth <= 1 || hostHeight <= 1)
            return;

        EnsureRegionPixels();
        if (_regionPixels is { } pixels && TryPhysicalToLocal(pixels, out var local))
            _regionBounds = local;
        else if (_regionBounds.Width > 1 && _regionBounds.Height > 1)
            _regionBounds = ClampRegionBounds(_regionBounds, hostWidth, hostHeight);
        else
            // The host size is not ready yet. Do not shrink the ink surface to the
            // 24×24 clamp minimum — that left drawing stuck in the top-left corner.
            return;

        if (_regionBounds.Width <= 1 || _regionBounds.Height <= 1)
            return;

        Canvas.SetLeft(RegionChromeShade, _regionBounds.Left - 1);
        Canvas.SetTop(RegionChromeShade, _regionBounds.Top - 1);
        RegionChromeShade.Width = _regionBounds.Width + 2;
        RegionChromeShade.Height = _regionBounds.Height + 2;
        Canvas.SetLeft(RegionChrome, _regionBounds.Left);
        Canvas.SetTop(RegionChrome, _regionBounds.Top);
        RegionChrome.Width = _regionBounds.Width;
        RegionChrome.Height = _regionBounds.Height;

        ApplyAnnotationSurfaceSize(_regionBounds.Width, _regionBounds.Height);

        if (refreshCrop)
            RefreshRegionCrop();
        else
            UpdateInPlaceSizeBadgeText();

        RefreshInPlaceDim(hostWidth, hostHeight);
        PositionResizeHandles();
        PositionInPlaceSizeBadge();
        PositionEditorToolbar();
    }

    /// <summary>
    /// InkCanvas can keep a stale input area after an early tiny measure. Set the
    /// size on the surface and force a layout pass so drawing covers the region.
    /// </summary>
    private void ApplyAnnotationSurfaceSize(double width, double height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);

        PreviewSurface.Width = width;
        PreviewSurface.Height = height;
        PreviewImage.Width = width;
        PreviewImage.Height = height;
        AnnotationCanvas.Width = width;
        AnnotationCanvas.Height = height;
        AnnotationCanvas.MinWidth = width;
        AnnotationCanvas.MinHeight = height;
        RefreshAreaHighlightDim();

        PreviewSurface.InvalidateMeasure();
        PreviewSurface.InvalidateArrange();
        AnnotationCanvas.InvalidateMeasure();
        AnnotationCanvas.InvalidateArrange();
        PreviewSurface.UpdateLayout();
        AnnotationCanvas.UpdateLayout();

        // Re-apply editing mode so the ink presenter picks up the new size.
        var mode = AnnotationCanvas.EditingMode;
        AnnotationCanvas.EditingMode = InkCanvasEditingMode.None;
        AnnotationCanvas.EditingMode = mode;
    }

    /// <summary>
    /// Keep the toolbar immediately under the capture. If there is no room below,
    /// place it just above the region so every tool stays on screen and clickable.
    /// </summary>
    private void PositionEditorToolbar()
    {
        if (EditorToolbar is null || ActualWidth < 2 || ActualHeight < 2)
            return;

        if (_inPlaceMode)
            AttachToolbarToInPlaceCanvas();

        var maxWidth = Math.Max(160, ActualWidth - 16);
        EditorToolbar.MaxWidth = maxWidth;
        EditorToolbar.UpdateLayout();
        EditorToolbar.Measure(new Size(maxWidth, double.PositiveInfinity));
        var barWidth = Math.Min(Math.Max(EditorToolbar.DesiredSize.Width, 1), maxWidth);
        var barHeight = EditorToolbar.DesiredSize.Height;
        if (barHeight < 1)
            barHeight = Math.Max(EditorToolbar.ActualHeight, 88);

        double anchorLeft;
        double anchorTop;
        double anchorWidth;
        double anchorBottom;
        double hostWidth;
        double hostHeight;

        if (_inPlaceMode && _regionBounds.Width > 1 && _regionBounds.Height > 1)
        {
            anchorLeft = _regionBounds.Left;
            anchorTop = _regionBounds.Top;
            anchorWidth = _regionBounds.Width;
            anchorBottom = _regionBounds.Bottom;
            hostWidth = HostWidth();
            hostHeight = HostHeight();
        }
        else if (CenteredHost.Visibility == Visibility.Visible &&
                 CenteredSurfaceBorder.IsVisible &&
                 CenteredSurfaceBorder.ActualWidth > 0 &&
                 PresentationSource.FromVisual(CenteredSurfaceBorder) is not null)
        {
            var topLeft = CenteredSurfaceBorder.TranslatePoint(new Point(0, 0), this);
            anchorLeft = topLeft.X;
            anchorTop = topLeft.Y;
            anchorWidth = CenteredSurfaceBorder.ActualWidth;
            anchorBottom = topLeft.Y + CenteredSurfaceBorder.ActualHeight;
            hostWidth = ActualWidth;
            hostHeight = ActualHeight;
        }
        else
        {
            return;
        }

        const double gap = 10;
        var left = anchorLeft + (anchorWidth - barWidth) / 2;
        double top;
        var spaceBelow = hostHeight - anchorBottom - 8;
        var spaceAbove = anchorTop - 8;
        if (spaceBelow >= barHeight + gap)
            top = anchorBottom + gap;
        else if (spaceAbove >= barHeight + gap)
            top = anchorTop - barHeight - gap;
        else
            // Prefer hugging the region over jumping to the window edge.
            top = spaceBelow >= spaceAbove
                ? Math.Max(8, hostHeight - barHeight - 8)
                : Math.Max(8, anchorTop - barHeight - gap);

        left = Math.Clamp(left, 8, Math.Max(8, hostWidth - barWidth - 8));
        top = Math.Clamp(top, 8, Math.Max(8, hostHeight - barHeight - 8));

        if (ReferenceEquals(EditorToolbar.Parent, InPlaceCanvas))
        {
            Canvas.SetLeft(EditorToolbar, left);
            Canvas.SetTop(EditorToolbar, top);
            EditorToolbar.Margin = new Thickness(0);
        }
        else
        {
            EditorToolbar.Margin = new Thickness(left, top, 0, 0);
        }
    }

    private void UpdateInPlaceSizeBadgeText()
    {
        if (_regionPixels is { } region)
        {
            InPlaceSizeText.Text = $"{region.Width} × {region.Height}";
            return;
        }

        if (_fullScreenshot is null)
            return;

        var pixels = ToPixelRect(_regionBounds, _fullScreenshot, HostWidth(), HostHeight());
        InPlaceSizeText.Text = $"{pixels.Width} × {pixels.Height}";
    }

    private void RefreshRegionCrop()
    {
        if (_fullScreenshot is null)
            return;

        Int32Rect pixels;
        if (_regionPixels is { } region && _coverPixels is { } cover)
        {
            var scaleX = _fullScreenshot.PixelWidth / (double)Math.Max(1, cover.Width);
            var scaleY = _fullScreenshot.PixelHeight / (double)Math.Max(1, cover.Height);
            var x = (int)Math.Round((region.Left - cover.Left) * scaleX);
            var y = (int)Math.Round((region.Top - cover.Top) * scaleY);
            var width = (int)Math.Round(region.Width * scaleX);
            var height = (int)Math.Round(region.Height * scaleY);
            x = Math.Clamp(x, 0, Math.Max(0, _fullScreenshot.PixelWidth - 1));
            y = Math.Clamp(y, 0, Math.Max(0, _fullScreenshot.PixelHeight - 1));
            width = Math.Clamp(width, 1, _fullScreenshot.PixelWidth - x);
            height = Math.Clamp(height, 1, _fullScreenshot.PixelHeight - y);
            pixels = new Int32Rect(x, y, width, height);
        }
        else
        {
            pixels = ToPixelRect(_regionBounds, _fullScreenshot, HostWidth(), HostHeight());
        }

        if (pixels.Width < 1 || pixels.Height < 1)
            return;

        var cropped = new CroppedBitmap(_fullScreenshot, pixels);
        cropped.Freeze();
        PreviewImage.Source = cropped;
        InPlaceSizeText.Text = $"{pixels.Width} × {pixels.Height}";
    }

    private void EnsureRegionPixels()
    {
        if (_regionPixels is not null || _pendingRegion is not { } fractions || _coverPixels is not { } cover)
            return;
        if (ActualWidth <= 1 || ActualHeight <= 1 || PresentationSource.FromVisual(this) is null)
            return;

        _pendingRegion = null;
        _regionPixels = new DrawingRectangle(
            cover.Left + (int)Math.Round(fractions.Left * cover.Width),
            cover.Top + (int)Math.Round(fractions.Top * cover.Height),
            Math.Max(1, (int)Math.Round(fractions.Width * cover.Width)),
            Math.Max(1, (int)Math.Round(fractions.Height * cover.Height)));
    }

    private bool TryPhysicalToLocal(DrawingRectangle pixels, out Rect local)
    {
        local = Rect.Empty;
        if (PresentationSource.FromVisual(InPlaceCanvas) is null)
            return false;

        var topLeft = InPlaceCanvas.PointFromScreen(new Point(pixels.Left, pixels.Top));
        var bottomRight = InPlaceCanvas.PointFromScreen(new Point(pixels.Right, pixels.Bottom));
        local = new Rect(topLeft, bottomRight);
        return local.Width > 1 && local.Height > 1;
    }

    private DrawingRectangle LocalToPhysical(Rect local)
    {
        var cover = _coverPixels ?? DrawingRectangle.Empty;
        var topLeft = InPlaceCanvas.PointToScreen(new Point(local.Left, local.Top));
        var bottomRight = InPlaceCanvas.PointToScreen(new Point(local.Right, local.Bottom));
        var left = (int)Math.Round(Math.Min(topLeft.X, bottomRight.X));
        var top = (int)Math.Round(Math.Min(topLeft.Y, bottomRight.Y));
        var right = (int)Math.Round(Math.Max(topLeft.X, bottomRight.X));
        var bottom = (int)Math.Round(Math.Max(topLeft.Y, bottomRight.Y));
        if (cover.Width > 0 && cover.Height > 0)
        {
            left = Math.Clamp(left, cover.Left, Math.Max(cover.Left, cover.Right - 1));
            top = Math.Clamp(top, cover.Top, Math.Max(cover.Top, cover.Bottom - 1));
            right = Math.Clamp(right, left + 1, cover.Right);
            bottom = Math.Clamp(bottom, top + 1, cover.Bottom);
        }

        return DrawingRectangle.FromLTRB(left, top, right, bottom);
    }

    private void RefreshInPlaceDim(double width, double height)
    {
        var geometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
        geometry.Children.Add(new RectangleGeometry(new Rect(0, 0, width, height)));
        if (_regionBounds.Width > 0 && _regionBounds.Height > 0)
            geometry.Children.Add(new RectangleGeometry(_regionBounds));
        geometry.Freeze();
        InPlaceDimOverlay.Data = geometry;
        InPlaceDimOverlay.Fill = Brushes.Black;
        InPlaceDimOverlay.Opacity = _dimOpacity;
    }

    private void PositionResizeHandles()
    {
        void place(Thumb handle, double x, double y)
        {
            Canvas.SetLeft(handle, x - handle.Width / 2);
            Canvas.SetTop(handle, y - handle.Height / 2);
        }

        var r = _regionBounds;
        place(HandleNW, r.Left, r.Top);
        place(HandleN, r.Left + r.Width / 2, r.Top);
        place(HandleNE, r.Right, r.Top);
        place(HandleE, r.Right, r.Top + r.Height / 2);
        place(HandleSE, r.Right, r.Bottom);
        place(HandleS, r.Left + r.Width / 2, r.Bottom);
        place(HandleSW, r.Left, r.Bottom);
        place(HandleW, r.Left, r.Top + r.Height / 2);
    }

    private void PositionInPlaceSizeBadge()
    {
        InPlaceSizeBadge.UpdateLayout();
        var badgeWidth = Math.Max(InPlaceSizeBadge.ActualWidth, 64);
        var badgeHeight = Math.Max(InPlaceSizeBadge.ActualHeight, 24);
        var left = _regionBounds.Left + (_regionBounds.Width - badgeWidth) / 2;
        var top = _regionBounds.Top - badgeHeight - 8;
        if (top < 8)
            top = _regionBounds.Top + 8;
        Canvas.SetLeft(InPlaceSizeBadge, Math.Max(8, left));
        Canvas.SetTop(InPlaceSizeBadge, top);
    }

    private void ResizeHandle_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!_inPlaceMode || sender is not Thumb handle || handle.Tag is not string edge)
            return;

        var left = _regionBounds.Left;
        var top = _regionBounds.Top;
        var right = _regionBounds.Right;
        var bottom = _regionBounds.Bottom;
        const double minSize = 24;

        switch (edge)
        {
            case "NW":
                left += e.HorizontalChange;
                top += e.VerticalChange;
                break;
            case "N":
                top += e.VerticalChange;
                break;
            case "NE":
                right += e.HorizontalChange;
                top += e.VerticalChange;
                break;
            case "E":
                right += e.HorizontalChange;
                break;
            case "SE":
                right += e.HorizontalChange;
                bottom += e.VerticalChange;
                break;
            case "S":
                bottom += e.VerticalChange;
                break;
            case "SW":
                left += e.HorizontalChange;
                bottom += e.VerticalChange;
                break;
            case "W":
                left += e.HorizontalChange;
                break;
        }

        if (right - left < minSize)
        {
            if (edge is "E" or "NE" or "SE")
                right = left + minSize;
            else
                left = right - minSize;
        }

        if (bottom - top < minSize)
        {
            if (edge is "S" or "SE" or "SW")
                bottom = top + minSize;
            else
                top = bottom - minSize;
        }

        var hostWidth = HostWidth();
        var hostHeight = HostHeight();

        // Snapshot the previous region before the bounds change, so undo restores that crop.
        if (AnnotationCanvas.Strokes.Count > 0 || AnnotationCanvas.Children.Count > 0)
            SaveUndoPoint();
        _regionBounds = ClampRegionBounds(new Rect(left, top, right - left, bottom - top), hostWidth, hostHeight);
        if (PresentationSource.FromVisual(InPlaceCanvas) is not null)
            _regionPixels = LocalToPhysical(_regionBounds);

        // Resizing replaces the crop; clear annotations so coordinates stay coherent.
        AnnotationCanvas.Strokes.Clear();
        AnnotationCanvas.Children.Clear();
        _areaHighlightDim = null;
        ClearAnnotationSelection();
        UpdateInPlaceLayout();
    }

    private static Rect ClampRegionBounds(Rect bounds, double hostWidth, double hostHeight)
    {
        var width = Math.Clamp(bounds.Width, 24, Math.Max(24, hostWidth));
        var height = Math.Clamp(bounds.Height, 24, Math.Max(24, hostHeight));
        var left = Math.Clamp(bounds.Left, 0, Math.Max(0, hostWidth - width));
        var top = Math.Clamp(bounds.Top, 0, Math.Max(0, hostHeight - height));
        return new Rect(left, top, width, height);
    }

    private static Int32Rect ToPixelRect(Rect bounds, BitmapSource screenshot, double hostWidth, double hostHeight)
    {
        var scaleX = screenshot.PixelWidth / Math.Max(1, hostWidth);
        var scaleY = screenshot.PixelHeight / Math.Max(1, hostHeight);
        var x = Math.Clamp((int)Math.Floor(bounds.Left * scaleX), 0, Math.Max(0, screenshot.PixelWidth - 1));
        var y = Math.Clamp((int)Math.Floor(bounds.Top * scaleY), 0, Math.Max(0, screenshot.PixelHeight - 1));
        var cropWidth = Math.Clamp((int)Math.Ceiling(bounds.Width * scaleX), 1, screenshot.PixelWidth - x);
        var cropHeight = Math.Clamp((int)Math.Ceiling(bounds.Height * scaleY), 1, screenshot.PixelHeight - y);
        return new Int32Rect(x, y, cropWidth, cropHeight);
    }
}
