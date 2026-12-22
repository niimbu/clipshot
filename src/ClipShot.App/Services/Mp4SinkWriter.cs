using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ClipShot.Services;

/// <summary>
/// Writes H.264 MP4 through the Windows Media Foundation sink writer.
/// Frames stay on this PC; nothing is uploaded.
/// </summary>
internal sealed class Mp4SinkWriter : IDisposable
{
    private const uint MfVersion = 0x00020070;
    private const int MfVideoInterlaceProgressive = 2;
    private const uint CoinitMultiThreaded = 0;
    private const int H264ProfileMain = 77;
    private IMFSinkWriter? _writer;
    private int _streamIndex;
    private readonly int _width;
    private readonly int _height;
    private readonly int _stride;
    private readonly string _path;
    private bool _started;
    private bool _finished;
    private bool _disposed;
    private bool _mediaFoundationStarted;
    private bool _comInitialized;

    public static Mp4SinkWriter Create(string path, int width, int height, int framesPerSecond, int bitrate)
    {
        try
        {
            return new Mp4SinkWriter(path, width, height, framesPerSecond, bitrate, enableHardwareTransforms: false);
        }
        catch (Exception softwareError)
        {
            TryDelete(path);
            try
            {
                return new Mp4SinkWriter(path, width, height, framesPerSecond, bitrate, enableHardwareTransforms: true);
            }
            catch (Exception hardwareError)
            {
                TryDelete(path);
                throw new InvalidOperationException(
                    "Windows could not start H.264 encoding for this recording. " +
                    $"Software encoder: {softwareError.Message} Hardware encoder: {hardwareError.Message}");
            }
        }
    }

    private Mp4SinkWriter(string path, int width, int height, int framesPerSecond, int bitrate, bool enableHardwareTransforms)
    {
        if (width < 2 || height < 2 || (width & 1) != 0 || (height & 1) != 0)
            throw new ArgumentOutOfRangeException(nameof(width), "H.264 needs an even frame size of at least 2×2.");
        if (framesPerSecond <= 0)
            throw new ArgumentOutOfRangeException(nameof(framesPerSecond));

        _path = path;
        _width = width;
        _height = height;
        _stride = width * 4;

        var com = Native.CoInitializeEx(IntPtr.Zero, CoinitMultiThreaded);
        if (com >= 0)
            _comInitialized = com == 0;
        else if (com != unchecked((int)0x80010106))
            throw new InvalidOperationException($"Windows COM could not start for recording (0x{com:X8}).");

        Check(Native.MFStartup(MfVersion, 0), "Windows Media Foundation could not start.");
        _mediaFoundationStarted = true;

        IMFAttributes? attributes = null;
        IMFMediaType? outputType = null;
        IMFMediaType? inputType = null;
        try
        {
            Check(Native.MFCreateAttributes(out attributes, 4), "Could not create encoder settings.");
            Check(attributes.SetGUID(Native.MfTranscodeContainerType, Native.MfTranscodeContainerTypeMpeg4),
                "Could not select the MP4 container.");
            Check(attributes.SetUINT32(Native.MfReadwriteEnableHardwareTransforms, enableHardwareTransforms ? 1u : 0u),
                "Could not configure the video encoder.");
            Check(attributes.SetUINT32(Native.MfSinkWriterDisableThrottling, 1),
                "Could not disable sink-writer throttling.");
            Check(attributes.SetUINT32(Native.MfLowLatency, 1), "Could not enable low-latency encoding.");

            Check(Native.MFCreateSinkWriterFromURL(path, IntPtr.Zero, attributes, out _writer),
                "Could not create the MP4 file.");

            Check(Native.MFCreateMediaType(out outputType), "Could not describe the MP4 video stream.");
            Check(outputType.SetGUID(Native.MfMtMajorType, Native.MfMediaTypeVideo), "Could not set the video type.");
            Check(outputType.SetGUID(Native.MfMtSubtype, Native.MfVideoFormatH264), "Could not set H.264 output.");
            Check(outputType.SetUINT32(Native.MfMtAvgBitrate, (uint)Math.Max(bitrate, 200_000)), "Could not set the video bitrate.");
            Check(outputType.SetUINT32(Native.MfMtInterlaceMode, MfVideoInterlaceProgressive), "Could not set progressive video.");
            Check(outputType.SetUINT32(Native.MfMtMpeg2Profile, H264ProfileMain), "Could not set the H.264 Main profile.");
            Check(SetAttributeSize(outputType, Native.MfMtFrameSize, (uint)width, (uint)height), "Could not set the frame size.");
            Check(SetAttributeRatio(outputType, Native.MfMtFrameRate, (uint)framesPerSecond, 1), "Could not set the frame rate.");
            Check(SetAttributeRatio(outputType, Native.MfMtPixelAspectRatio, 1, 1), "Could not set the pixel aspect ratio.");

            Check(_writer.AddStream(outputType, out _streamIndex), "Could not add the MP4 video stream.");

            Check(Native.MFCreateMediaType(out inputType), "Could not describe captured frames.");
            Check(inputType.SetGUID(Native.MfMtMajorType, Native.MfMediaTypeVideo), "Could not set the capture type.");
            Check(inputType.SetGUID(Native.MfMtSubtype, Native.MfVideoFormatRgb32), "Could not set RGB capture frames.");
            Check(inputType.SetUINT32(Native.MfMtInterlaceMode, MfVideoInterlaceProgressive), "Could not set progressive capture.");
            // Positive stride means the first row in memory is the top of the image.
            Check(inputType.SetUINT32(Native.MfMtDefaultStride, (uint)_stride), "Could not set the capture stride.");
            Check(inputType.SetUINT32(Native.MfMtAllSamplesIndependent, 1), "Could not mark capture frames as independent.");
            Check(inputType.SetUINT32(Native.MfMtFixedSizeSamples, 1), "Could not mark capture frames as fixed size.");
            Check(inputType.SetUINT32(Native.MfMtSampleSize, (uint)(_stride * _height)), "Could not set the capture sample size.");
            Check(SetAttributeSize(inputType, Native.MfMtFrameSize, (uint)width, (uint)height), "Could not set the capture size.");
            Check(SetAttributeRatio(inputType, Native.MfMtFrameRate, (uint)framesPerSecond, 1), "Could not set the capture frame rate.");
            Check(SetAttributeRatio(inputType, Native.MfMtPixelAspectRatio, 1, 1), "Could not set the capture pixel aspect.");

            Check(_writer.SetInputMediaType(_streamIndex, inputType, null),
                "Windows could not start H.264 encoding for this recording.");
            Check(_writer.BeginWriting(), "Could not start writing the MP4 file.");
            _started = true;
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            Release(inputType);
            Release(outputType);
            Release(attributes);
        }
    }

    public void WriteFrame(byte[] bgra, long timestampHns, long durationHns)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_writer is null || !_started || _finished)
            throw new InvalidOperationException("The MP4 writer is not ready.");
        if (bgra.Length < _stride * _height)
            throw new ArgumentException("The captured frame is smaller than the recording size.", nameof(bgra));

        IMFMediaBuffer? buffer = null;
        IMFSample? sample = null;
        try
        {
            Check(Native.MFCreateMemoryBuffer((uint)(_stride * _height), out buffer), "Could not allocate a video frame.");
            Check(buffer.Lock(out var data, out _, out _), "Could not lock a video frame.");
            try
            {
                Marshal.Copy(bgra, 0, data, _stride * _height);
                ForceOpaqueAlpha(data, _stride * _height);
            }
            finally
            {
                Check(buffer.Unlock(), "Could not unlock a video frame.");
            }

            Check(buffer.SetCurrentLength((uint)(_stride * _height)), "Could not size a video frame.");
            Check(Native.MFCreateSample(out sample), "Could not create a video sample.");
            Check(sample.AddBuffer(buffer), "Could not attach a video frame.");
            Check(sample.SetSampleTime(timestampHns), "Could not timestamp a video frame.");
            Check(sample.SetSampleDuration(Math.Max(1, durationHns)), "Could not set a video frame duration.");
            Check(_writer.WriteSample(_streamIndex, sample), "Could not write a video frame.");
        }
        finally
        {
            Release(sample);
            Release(buffer);
        }
    }

    public void Finish()
    {
        if (_writer is null || !_started || _finished)
            return;

        // NotifyEndOfSegment is optional: Finalize already places end-of-segment markers
        // and writes the MP4 movie index (moov). Without a successful Finalize the file
        // is an incomplete byte stream and Movies & TV reports 0xC00D36C4.
        Check(_writer.FinalizeSink(), "Could not finish the MP4 file.");
        _finished = true;
        _started = false;
        CloseWriter();
        Mp4FileCheck.EnsurePlayable(_path);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _started = false;
        CloseWriter();
        if (_mediaFoundationStarted)
        {
            Native.MFShutdown();
            _mediaFoundationStarted = false;
        }

        if (_comInitialized)
        {
            Native.CoUninitialize();
            _comInitialized = false;
        }
    }

    private void CloseWriter()
    {
        ReleaseFully(ref _writer);
        // The MPEG-4 sink closes the file when the writer is released. Force the RCW
        // and any leftover COM refs out before another app tries to open the MP4.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static void ForceOpaqueAlpha(IntPtr data, int length)
    {
        for (var i = 3; i < length; i += 4)
            Marshal.WriteByte(data, i, 255);
    }

    private static void Check(int hr, string message)
    {
        if (hr < 0)
            throw new InvalidOperationException($"{message} (0x{hr:X8})");
    }

    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com))
            Marshal.ReleaseComObject(com);
    }

    private static void ReleaseFully<T>(ref T? com) where T : class
    {
        if (com is null)
            return;
        if (Marshal.IsComObject(com))
        {
            try { Marshal.FinalReleaseComObject(com); }
            catch (Exception) { /* already released */ }
        }

        com = null;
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

    // MFSetAttributeSize / MFSetAttributeRatio are mfapi.h inlines, not mfplat.dll exports.
    // They pack two UINT32 values into UINT64 as (high << 32) | low.
    private static int SetAttributeSize(IMFMediaType type, Guid key, uint width, uint height) =>
        type.SetUINT64(key, PackUInt32Pair(width, height));

    private static int SetAttributeRatio(IMFMediaType type, Guid key, uint numerator, uint denominator) =>
        type.SetUINT64(key, PackUInt32Pair(numerator, denominator));

    private static ulong PackUInt32Pair(uint high, uint low) => ((ulong)high << 32) | low;

    private static class Native
    {
        public static readonly Guid MfMtMajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        public static readonly Guid MfMtSubtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        public static readonly Guid MfMtAvgBitrate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        public static readonly Guid MfMtInterlaceMode = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        public static readonly Guid MfMtFrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
        public static readonly Guid MfMtFrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        public static readonly Guid MfMtPixelAspectRatio = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        public static readonly Guid MfMtDefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        public static readonly Guid MfMtMpeg2Profile = new("ad76a80b-2d5c-4e0b-b375-64e520137036");
        public static readonly Guid MfMtAllSamplesIndependent = new("c9173739-5e56-461c-b713-46fb995cb95f");
        public static readonly Guid MfMtFixedSizeSamples = new("b8ebefaf-b718-4e04-b0a9-116775e3321b");
        public static readonly Guid MfMtSampleSize = new("dad3ab78-1990-408b-bce2-eba673dacc10");
        public static readonly Guid MfMediaTypeVideo = new("73646976-0000-0010-8000-00aa00389b71");
        public static readonly Guid MfVideoFormatH264 = new("34363248-0000-0010-8000-00aa00389b71");
        public static readonly Guid MfVideoFormatRgb32 = new("00000016-0000-0010-8000-00aa00389b71");
        public static readonly Guid MfReadwriteEnableHardwareTransforms = new("a634a91c-822b-41b9-a494-4de4643612b0");
        public static readonly Guid MfSinkWriterDisableThrottling = new("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");
        public static readonly Guid MfLowLatency = new("9c27891a-ed7a-40e1-88e8-b22727a024ee");
        public static readonly Guid MfTranscodeContainerType = new("150ff23f-4abc-478b-ac4f-e1916fba1cca");
        public static readonly Guid MfTranscodeContainerTypeMpeg4 = new("dc6cd05d-b9d0-40ef-bd35-fa622c1ab28a");

        [DllImport("ole32.dll", ExactSpelling = true)]
        public static extern int CoInitializeEx(IntPtr reserved, uint coInit);

        [DllImport("ole32.dll", ExactSpelling = true)]
        public static extern void CoUninitialize();

        [DllImport("mfplat.dll", ExactSpelling = true)]
        public static extern int MFStartup(uint version, uint flags);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        public static extern int MFShutdown();

        [DllImport("mfplat.dll", ExactSpelling = true)]
        public static extern int MFCreateMediaType(out IMFMediaType mediaType);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        public static extern int MFCreateAttributes(out IMFAttributes attributes, uint initialSize);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        public static extern int MFCreateMemoryBuffer(uint maxLength, out IMFMediaBuffer buffer);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        public static extern int MFCreateSample(out IMFSample sample);

        [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        public static extern int MFCreateSinkWriterFromURL(
            string outputUrl,
            IntPtr byteStream,
            IMFAttributes attributes,
            out IMFSinkWriter sinkWriter);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3")]
    private interface IMFAttributes
    {
        void GetItem();
        void GetItemType();
        void CompareItem();
        void Compare();
        void GetUINT32();
        void GetUINT64();
        void GetDouble();
        void GetGUID();
        void GetStringLength();
        void GetString();
        void GetAllocatedString();
        void GetBlobSize();
        void GetBlob();
        void GetAllocatedBlob();
        void GetUnknown();
        void SetItem();
        void DeleteItem();
        void DeleteAllItems();
        [PreserveSig] int SetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, uint value);
        [PreserveSig] int SetUINT64([MarshalAs(UnmanagedType.LPStruct)] Guid key, ulong value);
        void SetDouble();
        [PreserveSig] int SetGUID([MarshalAs(UnmanagedType.LPStruct)] Guid key, [MarshalAs(UnmanagedType.LPStruct)] Guid value);
        void SetString();
        void SetBlob();
        void SetUnknown();
        void LockStore();
        void UnlockStore();
        void GetCount();
        void GetItemByIndex();
        void CopyAllItems();
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555")]
    private interface IMFMediaType
    {
        void GetItem();
        void GetItemType();
        void CompareItem();
        void Compare();
        void GetUINT32();
        void GetUINT64();
        void GetDouble();
        void GetGUID();
        void GetStringLength();
        void GetString();
        void GetAllocatedString();
        void GetBlobSize();
        void GetBlob();
        void GetAllocatedBlob();
        void GetUnknown();
        void SetItem();
        void DeleteItem();
        void DeleteAllItems();
        [PreserveSig] int SetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, uint value);
        [PreserveSig] int SetUINT64([MarshalAs(UnmanagedType.LPStruct)] Guid key, ulong value);
        void SetDouble();
        [PreserveSig] int SetGUID([MarshalAs(UnmanagedType.LPStruct)] Guid key, [MarshalAs(UnmanagedType.LPStruct)] Guid value);
        void SetString();
        void SetBlob();
        void SetUnknown();
        void LockStore();
        void UnlockStore();
        void GetCount();
        void GetItemByIndex();
        void CopyAllItems();
        void GetMajorType();
        void IsCompressedFormat();
        void IsEqual();
        void GetRepresentation();
        void FreeRepresentation();
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("045fa593-8799-42b8-bc8d-8968c6453507")]
    private interface IMFMediaBuffer
    {
        [PreserveSig] int Lock(out IntPtr buffer, out int maxLength, out int currentLength);
        [PreserveSig] int Unlock();
        [PreserveSig] int GetCurrentLength(out int currentLength);
        [PreserveSig] int SetCurrentLength(uint currentLength);
        [PreserveSig] int GetMaxLength(out int maxLength);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4")]
    private interface IMFSample
    {
        void GetItem();
        void GetItemType();
        void CompareItem();
        void Compare();
        void GetUINT32();
        void GetUINT64();
        void GetDouble();
        void GetGUID();
        void GetStringLength();
        void GetString();
        void GetAllocatedString();
        void GetBlobSize();
        void GetBlob();
        void GetAllocatedBlob();
        void GetUnknown();
        void SetItem();
        void DeleteItem();
        void DeleteAllItems();
        void SetUINT32();
        void SetUINT64();
        void SetDouble();
        void SetGUID();
        void SetString();
        void SetBlob();
        void SetUnknown();
        void LockStore();
        void UnlockStore();
        void GetCount();
        void GetItemByIndex();
        void CopyAllItems();
        void GetSampleFlags();
        void SetSampleFlags();
        void GetSampleTime();
        [PreserveSig] int SetSampleTime(long sampleTime);
        void GetSampleDuration();
        [PreserveSig] int SetSampleDuration(long sampleDuration);
        void GetBufferCount();
        void GetBufferByIndex();
        void ConvertToContiguousBuffer();
        [PreserveSig] int AddBuffer(IMFMediaBuffer buffer);
        void RemoveBufferByIndex();
        void RemoveAllBuffers();
        void GetTotalLength();
        void CopyToBuffer();
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d")]
    private interface IMFSinkWriter
    {
        [PreserveSig] int AddStream(IMFMediaType targetMediaType, out int streamIndex);
        [PreserveSig] int SetInputMediaType(int streamIndex, IMFMediaType inputMediaType, IMFAttributes? encodingParameters);
        [PreserveSig] int BeginWriting();
        [PreserveSig] int WriteSample(int streamIndex, IMFSample sample);
        void SendStreamTick();
        void PlaceMarker();
        [PreserveSig] int NotifyEndOfSegment(int streamIndex);
        void Flush();
        // Named away from Object.Finalize so the COM movie-index write cannot be confused
        // with the GC finalizer. Vtable order is unchanged.
        [PreserveSig] int FinalizeSink();
    }
}

/// <summary>
/// Confirms a finished recording is a complete H.264 MP4 that Windows can open.
/// </summary>
internal static class Mp4FileCheck
{
    public static void EnsurePlayable(string path)
    {
        WaitUntilReadable(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length < 32)
            throw new InvalidOperationException("The recording file is empty or incomplete.");

        var hasFtyp = false;
        var hasMoov = false;
        var hasMdat = false;
        var hasH264 = false;
        WalkBoxes(stream, 0, stream.Length, ref hasFtyp, ref hasMoov, ref hasMdat, ref hasH264, depth: 0);

        if (!hasFtyp || !hasMoov || !hasMdat)
        {
            throw new InvalidOperationException(
                "The recording was not finalized as a complete MP4. Windows needs a movie index (moov) to open the file.");
        }

        if (!hasH264)
        {
            throw new InvalidOperationException(
                "The recording is missing an H.264 video track that Windows can open.");
        }
    }

    private static void WaitUntilReadable(string path)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length > 0)
                    return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                last = ex;
            }

            Thread.Sleep(50);
        }

        throw new InvalidOperationException(
            "Windows still had the recording file open after save." +
            (last is null ? string.Empty : " " + last.Message));
    }

    private static void WalkBoxes(
        Stream stream,
        long start,
        long end,
        ref bool hasFtyp,
        ref bool hasMoov,
        ref bool hasMdat,
        ref bool hasH264,
        int depth)
    {
        if (depth > 8 || start < 0 || start >= end)
            return;

        var offset = start;
        Span<byte> header = stackalloc byte[16];
        while (offset + 8 <= end)
        {
            stream.Position = offset;
            if (stream.Read(header[..8]) != 8)
                break;

            var size = ReadUInt32(header);
            var type = Encoding.ASCII.GetString(header.Slice(4, 4));
            var headerSize = 8;
            long boxSize = size;
            if (size == 1)
            {
                if (offset + 16 > end || stream.Read(header.Slice(8, 8)) != 8)
                    break;
                boxSize = (long)ReadUInt64(header.Slice(8, 8));
                headerSize = 16;
            }
            else if (size == 0)
            {
                boxSize = end - offset;
            }

            if (boxSize < headerSize || offset + boxSize > end)
                break;

            switch (type)
            {
                case "ftyp":
                    hasFtyp = true;
                    break;
                case "moov":
                    hasMoov = true;
                    break;
                case "mdat":
                    hasMdat = true;
                    break;
                case "avc1":
                case "avc3":
                case "avcC":
                    hasH264 = true;
                    break;
            }

            var payloadStart = offset + headerSize;
            var payloadEnd = offset + boxSize;
            if (type == "stsd")
            {
                // stsd is a FullBox: 4 bytes version/flags, then 4 bytes entry_count,
                // then the sample entries (avc1 / avc3). Walking it as a plain
                // container treats version/flags as a size-0 box and never sees H.264.
                if (payloadStart + 8 <= payloadEnd)
                {
                    WalkBoxes(stream, payloadStart + 8, payloadEnd,
                        ref hasFtyp, ref hasMoov, ref hasMdat, ref hasH264, depth + 1);
                }
            }
            else if (type is "avc1" or "avc3")
            {
                // VisualSampleEntry has 78 bytes of fields after the box header,
                // then child boxes such as avcC.
                if (payloadStart + 78 <= payloadEnd)
                {
                    WalkBoxes(stream, payloadStart + 78, payloadEnd,
                        ref hasFtyp, ref hasMoov, ref hasMdat, ref hasH264, depth + 1);
                }
            }
            else if (IsContainer(type))
            {
                WalkBoxes(stream, payloadStart, payloadEnd,
                    ref hasFtyp, ref hasMoov, ref hasMdat, ref hasH264, depth + 1);
            }

            offset += boxSize;
        }
    }

    private static bool IsContainer(string type) =>
        type is "moov" or "trak" or "mdia" or "minf" or "stbl" or "edts" or "dinf";

    private static uint ReadUInt32(ReadOnlySpan<byte> bytes) =>
        ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];

    private static ulong ReadUInt64(ReadOnlySpan<byte> bytes) =>
        ((ulong)ReadUInt32(bytes) << 32) | ReadUInt32(bytes[4..]);
}
