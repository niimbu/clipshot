using System.Runtime.InteropServices;

namespace ClipShot.Services;

/// <summary>
/// Writes H.264 MP4 through the Windows Media Foundation sink writer.
/// Frames stay on this PC; nothing is uploaded.
/// </summary>
internal sealed class Mp4SinkWriter : IDisposable
{
    private const uint MfVersion = 0x00020070;
    private const int MfVideoInterlaceProgressive = 2;
    private IMFSinkWriter? _writer;
    private int _streamIndex;
    private readonly int _width;
    private readonly int _height;
    private readonly int _stride;
    private bool _started;
    private bool _disposed;
    private bool _mediaFoundationStarted;

    public Mp4SinkWriter(string path, int width, int height, int framesPerSecond, int bitrate)
    {
        if (width < 2 || height < 2 || (width & 1) != 0 || (height & 1) != 0)
            throw new ArgumentOutOfRangeException(nameof(width), "H.264 needs an even frame size of at least 2×2.");
        if (framesPerSecond <= 0)
            throw new ArgumentOutOfRangeException(nameof(framesPerSecond));

        _width = width;
        _height = height;
        _stride = width * 4;

        Check(Native.MFStartup(MfVersion, 0), "Windows Media Foundation could not start.");
        _mediaFoundationStarted = true;

        IMFAttributes? attributes = null;
        IMFMediaType? outputType = null;
        IMFMediaType? inputType = null;
        try
        {
            Check(Native.MFCreateAttributes(out attributes, 1), "Could not create encoder settings.");
            Check(attributes.SetUINT32(Native.MfReadwriteEnableHardwareTransforms, 1), "Could not enable the video encoder.");

            Check(Native.MFCreateSinkWriterFromURL(path, IntPtr.Zero, attributes, out _writer),
                "Could not create the MP4 file.");

            Check(Native.MFCreateMediaType(out outputType), "Could not describe the MP4 video stream.");
            Check(outputType.SetGUID(Native.MfMtMajorType, Native.MfMediaTypeVideo), "Could not set the video type.");
            Check(outputType.SetGUID(Native.MfMtSubtype, Native.MfVideoFormatH264), "Could not set H.264 output.");
            Check(outputType.SetUINT32(Native.MfMtAvgBitrate, (uint)bitrate), "Could not set the video bitrate.");
            Check(outputType.SetUINT32(Native.MfMtInterlaceMode, MfVideoInterlaceProgressive), "Could not set progressive video.");
            Check(SetAttributeSize(outputType, Native.MfMtFrameSize, (uint)width, (uint)height), "Could not set the frame size.");
            Check(SetAttributeRatio(outputType, Native.MfMtFrameRate, (uint)framesPerSecond, 1), "Could not set the frame rate.");
            Check(SetAttributeRatio(outputType, Native.MfMtPixelAspectRatio, 1, 1), "Could not set the pixel aspect ratio.");

            Check(_writer.AddStream(outputType, out _streamIndex), "Could not add the MP4 video stream.");

            Check(Native.MFCreateMediaType(out inputType), "Could not describe captured frames.");
            Check(inputType.SetGUID(Native.MfMtMajorType, Native.MfMediaTypeVideo), "Could not set the capture type.");
            Check(inputType.SetGUID(Native.MfMtSubtype, Native.MfVideoFormatRgb32), "Could not set RGB capture frames.");
            Check(inputType.SetUINT32(Native.MfMtInterlaceMode, MfVideoInterlaceProgressive), "Could not set progressive capture.");
            Check(inputType.SetUINT32(Native.MfMtDefaultStride, (uint)_stride), "Could not set the capture stride.");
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
        if (_writer is null || !_started)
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
            }
            finally
            {
                Check(buffer.Unlock(), "Could not unlock a video frame.");
            }

            Check(buffer.SetCurrentLength((uint)(_stride * _height)), "Could not size a video frame.");
            Check(Native.MFCreateSample(out sample), "Could not create a video sample.");
            Check(sample.AddBuffer(buffer), "Could not attach a video frame.");
            Check(sample.SetSampleTime(timestampHns), "Could not timestamp a video frame.");
            Check(sample.SetSampleDuration(durationHns), "Could not set a video frame duration.");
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
        if (_writer is null || !_started)
            return;

        Check(_writer.Finalize(), "Could not finish the MP4 file.");
        _started = false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _started = false;
        Release(_writer);
        _writer = null;
        if (_mediaFoundationStarted)
        {
            Native.MFShutdown();
            _mediaFoundationStarted = false;
        }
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
        public static readonly Guid MfMediaTypeVideo = new("73646976-0000-0010-8000-00aa00389b71");
        public static readonly Guid MfVideoFormatH264 = new("34363248-0000-0010-8000-00aa00389b71");
        public static readonly Guid MfVideoFormatRgb32 = new("00000016-0000-0010-8000-00aa00389b71");
        public static readonly Guid MfReadwriteEnableHardwareTransforms = new("a634a91c-822b-41b9-a494-4de4643612b0");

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
        void NotifyEndOfSegment();
        void Flush();
        [PreserveSig] int Finalize();
    }
}
