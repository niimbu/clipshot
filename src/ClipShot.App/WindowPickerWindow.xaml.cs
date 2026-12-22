using System.Windows;
using System.Windows.Input;
using ClipShot.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace ClipShot;

public partial class WindowPickerWindow : Window
{
    public CapturableWindow? SelectedWindow { get; private set; }

    public WindowPickerWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => RefreshWindows();
    }

    private void RefreshWindows()
    {
        var windows = WindowCatalog.ListCapturableWindows();
        WindowList.ItemsSource = windows;
        if (windows.Count > 0)
            WindowList.SelectedIndex = 0;
        WindowList.Focus();
    }

    private void Capture_Click(object sender, RoutedEventArgs e) => AcceptSelection();

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void WindowList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => AcceptSelection();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Return)
        {
            AcceptSelection();
            e.Handled = true;
        }
    }

    private void AcceptSelection()
    {
        if (WindowList.SelectedItem is not CapturableWindow selected)
            return;

        SelectedWindow = selected;
        DialogResult = true;
        Close();
    }
}
