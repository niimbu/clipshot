using System.Diagnostics;
using System.IO;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ClipShot.Services;

internal enum ScreenRecordingStopReason
{
    Saved,
    Cancelled,
    Failed
}

internal sealed class ScreenRecordingResult
{
    public required ScreenRecordingStopReason Reason { get; init; }
    public string? Path { get; init; }
    public string? Error { get; init; }
}

/// <summary>
/// Captures a virtual-screen rectangle to a local MP4. No microphone, no system audio, no upload.
/// </summary>
internal sealed class ScreenRecorder : IDisposable
{
    public const int FramesPerSecond = 15;
    private readonly CaptureService _capture;
    private readonly DrawingRectangle _bounds;
    private readonly string _outputPath;
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource<ScreenRecordingResult> _completed =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Thread? _thread;
    private bool _cancel;
    private bool _disposed;

    public ScreenRecorder(CaptureService capture, DrawingRectangle bounds, string outputPath)
    {
        _capture = capture;
        _bounds = bounds;
        _outputPath = outputPath;
    }

    public string OutputPath => _outputPath;

    public bool IsRunning => _thread is { IsAlive: true };

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_thread is not null)
            throw new InvalidOperationException("Recording is already running.");

        Directory.CreateDirectory(Path.GetDirectoryName(_outputPath)!);
        _thread = new Thread(CaptureLoop)
        {
            IsBackground = true,
            Name = "VelvetShot.Record"
        };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public Task<ScreenRecordingResult> StopAsync()
    {
        _cancel = false;
        _stop.Cancel();
        return _completed.Task;
    }

    public Task<ScreenRecordingResult> CancelAsync()
    {
        _cancel = true;
        _stop.Cancel();
        return _completed.Task;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _cancel = true;
        try { _stop.Cancel(); } catch { /* already cancelled */ }
        _thread?.Join(TimeSpan.FromSeconds(8));
        _stop.Dispose();
    }

    private void CaptureLoop()
    {
        Mp4SinkWriter? writer = null;
        var frames = 0;
        try
        {
            var first = _capture.CaptureFrame(_bounds);
            var bitrate = BitrateFor(first.Width, first.Height);
            writer = new Mp4SinkWriter(_outputPath, first.Width, first.Height, FramesPerSecond, bitrate);

            var clock = Stopwatch.StartNew();
            var frameDuration = 10_000_000L / FramesPerSecond;
            Write(writer, first, clock.Elapsed, frameDuration);
            frames++;

            var interval = TimeSpan.FromSeconds(1d / FramesPerSecond);
            while (!_stop.IsCancellationRequested)
            {
                var due = TimeSpan.FromTicks(interval.Ticks * frames);
                var remaining = due - clock.Elapsed;
                if (remaining > TimeSpan.Zero && _stop.Token.WaitHandle.WaitOne(remaining))
                    break;

                var frame = _capture.CaptureFrame(_bounds);
                if (frame.Width != first.Width || frame.Height != first.Height)
                    throw new InvalidOperationException("The recording area changed while VelvetShot was recording.");

                Write(writer, frame, clock.Elapsed, frameDuration);
                frames++;
            }

            if (_cancel)
            {
                writer.Dispose();
                writer = null;
                TryDelete(_outputPath);
                _completed.TrySetResult(new ScreenRecordingResult { Reason = ScreenRecordingStopReason.Cancelled });
                return;
            }

            if (frames == 0)
                throw new InvalidOperationException("No frames were captured.");

            writer.Finish();
            writer.Dispose();
            writer = null;
            _completed.TrySetResult(new ScreenRecordingResult
            {
                Reason = ScreenRecordingStopReason.Saved,
                Path = _outputPath
            });
        }
        catch (Exception ex)
        {
            try { writer?.Dispose(); } catch { /* cleanup */ }
            TryDelete(_outputPath);
            StartupLog.WriteException("Recording", ex);
            _completed.TrySetResult(new ScreenRecordingResult
            {
                Reason = ScreenRecordingStopReason.Failed,
                Error = ex.Message
            });
        }
    }

    private static void Write(Mp4SinkWriter writer, CapturedFrame frame, TimeSpan elapsed, long frameDuration)
    {
        var timestamp = (long)(elapsed.TotalSeconds * 10_000_000d);
        writer.WriteFrame(frame.Bgra, timestamp, frameDuration);
    }

    private static int BitrateFor(int width, int height)
    {
        var raw = (int)Math.Clamp(width * (long)height * FramesPerSecond / 6, 2_000_000, 16_000_000);
        return raw;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // The incomplete file can be removed later if Windows still has it open.
        }
    }
}
