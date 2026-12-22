using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using ClipShot.Services;
using Forms = System.Windows.Forms;

namespace ClipShot;

public partial class RecordingControlWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DateTime _startedUtc = DateTime.UtcNow;

    public event EventHandler? StopRequested;
    public event EventHandler? CancelRequested;

    public RecordingControlWindow(bool regionRecording = false)
    {
        InitializeComponent();
        HintText.Visibility = regionRecording ? Visibility.Visible : Visibility.Collapsed;
        _timer.Tick += (_, _) => UpdateElapsed();
        Loaded += (_, _) =>
        {
            PlaceOnScreen();
            ExcludeFromCapture();
            UpdateElapsed();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
    }

    public TimeSpan Elapsed => DateTime.UtcNow - _startedUtc;

    private void UpdateElapsed()
    {
        var elapsed = Elapsed;
        ElapsedText.Text = elapsed.TotalHours >= 1
            ? elapsed.ToString(@"h\:mm\:ss")
            : elapsed.ToString(@"m\:ss");
    }

    private void PlaceOnScreen()
    {
        var screen = Forms.Screen.PrimaryScreen ?? Forms.Screen.AllScreens[0];
        var work = screen.WorkingArea;
        DisplayLayout.GetMonitorDpi(screen.Bounds, out var dpiX, out var dpiY);
        var width = Width * dpiX / 96d;
        var height = Height * dpiY / 96d;
        Left = (work.Right - width - 16) * 96d / dpiX;
        Top = (work.Bottom - height - 16) * 96d / dpiY;
    }

    private void ExcludeFromCapture()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        // Best effort: Windows 10 2004+ can omit this window from captures.
        NativeMethods.SetWindowDisplayAffinity(hwnd, NativeMethods.WdaExcludeFromCapture);
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => StopRequested?.Invoke(this, EventArgs.Empty);

    private void Cancel_Click(object sender, RoutedEventArgs e) => CancelRequested?.Invoke(this, EventArgs.Empty);
}
