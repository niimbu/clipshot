using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace ClipShot;

public partial class RecordingSavedWindow : Window
{
    private readonly string _path;
    private readonly DispatcherTimer _autoClose = new() { Interval = TimeSpan.FromSeconds(10) };

    public RecordingSavedWindow(string path)
    {
        InitializeComponent();
        _path = path;
        PathText.Text = Path.GetFileName(path);
        PathText.ToolTip = path;
        Loaded += (_, _) => PlaceBottomRight();
        _autoClose.Tick += (_, _) => CloseNotice();
        Closed += (_, _) => _autoClose.Stop();
        _autoClose.Start();
    }

    public static void ShowFor(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        var notice = new RecordingSavedWindow(Path.GetFullPath(path));
        notice.Show();
    }

    private void PlaceBottomRight()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Right - ActualWidth - 18;
        Top = work.Bottom - ActualHeight - 18;
    }

    private void ShowInFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (File.Exists(_path))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{_path}\"",
                    UseShellExecute = true
                });
            }
            else
            {
                var folder = Path.GetDirectoryName(_path);
                if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = folder,
                        UseShellExecute = true
                    });
                }
            }
        }
        catch (Exception)
        {
            // The notice still closes if Explorer cannot open the folder.
        }

        CloseNotice();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => CloseNotice();

    private void CloseNotice()
    {
        _autoClose.Stop();
        if (IsLoaded)
            Close();
    }
}
