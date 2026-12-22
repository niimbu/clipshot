using System.Drawing;
using System.Drawing.Imaging;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ClipShot.Services;

public sealed class DesktopCapture
{
    public required BitmapSource Image { get; init; }
    public required DrawingRectangle Bounds { get; init; }
}

public sealed class CaptureService
{
    public DesktopCapture CaptureDesktop()
    {
        var bounds = System.Windows.Forms.SystemInformation.VirtualScreen;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            throw new InvalidOperationException("Windows could not find a display.");

        using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Black);
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                if (screen.Bounds.Width <= 0 || screen.Bounds.Height <= 0)
                    continue;

                try
                {
                    graphics.CopyFromScreen(
                        screen.Bounds.Left,
                        screen.Bounds.Top,
                        screen.Bounds.Left - bounds.Left,
                        screen.Bounds.Top - bounds.Top,
                        screen.Bounds.Size,
                        CopyPixelOperation.SourceCopy);
                }
                catch (Exception)
                {
                    // A display can refuse a copy while it is disconnecting. Keep the rest.
                }
            }
        }

        var handle = bitmap.GetHbitmap();
        try
        {
            var source = Imaging.CreateBitmapSourceFromHBitmap(handle, IntPtr.Zero,
                Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return new DesktopCapture { Image = source, Bounds = bounds };
        }
        finally
        {
            NativeMethods.DeleteObject(handle);
        }
    }

    /// <summary>
    /// Live BGRA pixels for a virtual-screen rectangle. Used by local recording.
    /// Width and height are rounded down to even values so H.264 can encode them.
    /// </summary>
    public CapturedFrame CaptureFrame(DrawingRectangle bounds)
    {
        var virtualScreen = System.Windows.Forms.SystemInformation.VirtualScreen;
        var clipped = DrawingRectangle.Intersect(bounds, virtualScreen);
        if (clipped.Width < 2 || clipped.Height < 2)
            throw new InvalidOperationException("That recording area is too small.");

        var width = clipped.Width & ~1;
        var height = clipped.Height & ~1;
        clipped = new DrawingRectangle(clipped.X, clipped.Y, width, height);

        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Black);
            try
            {
                graphics.CopyFromScreen(clipped.Left, clipped.Top, 0, 0, clipped.Size, CopyPixelOperation.SourceCopy);
            }
            catch (Exception)
            {
                foreach (var screen in System.Windows.Forms.Screen.AllScreens)
                {
                    var hit = DrawingRectangle.Intersect(screen.Bounds, clipped);
                    if (hit.Width <= 0 || hit.Height <= 0)
                        continue;

                    try
                    {
                        graphics.CopyFromScreen(
                            hit.Left,
                            hit.Top,
                            hit.Left - clipped.Left,
                            hit.Top - clipped.Top,
                            hit.Size,
                            CopyPixelOperation.SourceCopy);
                    }
                    catch (Exception)
                    {
                        // A display can refuse a copy while it is disconnecting. Keep the rest.
                    }
                }
            }
        }

        var data = bitmap.LockBits(
            new DrawingRectangle(0, 0, width, height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            var stride = width * 4;
            var pixels = new byte[stride * height];
            for (var y = 0; y < height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(
                    data.Scan0 + y * data.Stride,
                    pixels,
                    y * stride,
                    stride);
            }

            return new CapturedFrame(width, height, pixels);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}

public readonly record struct CapturedFrame(int Width, int Height, byte[] Bgra);
