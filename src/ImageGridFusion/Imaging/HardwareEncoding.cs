using System.Runtime.InteropServices;

namespace ImageGridFusion.Imaging;

/// <summary>
/// The GPU's H.264 encoder (workfiles/20261120-long-video-export-speed.md § Choices): whether Windows has one, the
/// Direct3D 11 device the Sink Writer hands to it, and whether a writer actually took it.
/// </summary>
internal static class HardwareEncoding
{
    private const int HardwareDriver = 1;
    private const int VideoSupport = 0x800;
    private const int BgraSupport = 0x20;
    private const int SdkVersion = 7;
    private const int EnumHardware = 0x4;
    private const int EnumSortAndFilter = 0x40;

    private static readonly Guid VideoEncoderCategory = new("f79eac7d-e545-4387-bdee-d647d7bde42a");
    private static readonly Guid HardwareUrl = new("2fb866ac-b078-4942-ab6c-003d05cda674");
    private static readonly Guid MultithreadId = new("9b7e4e00-342c-4106-a19f-4f2704f689f0");

    private static readonly Lazy<bool> HasEncoder = new(FindEncoder);

    /// <summary>Whether Windows lists a hardware H.264 encoder; read once.</summary>
    public static bool Available => HasEncoder.Value;

    /// <summary>
    /// A Direct3D 11 device on the default adapter, multithread-protected, in a DXGI device manager the Sink Writer
    /// hands to the hardware encoder; <c>null</c> when none can be made. The caller disposes it after the writer.
    /// </summary>
    public static DeviceManager? CreateDeviceManager()
    {
        MediaFoundation.EnsureStarted();
        IntPtr device = IntPtr.Zero;
        IntPtr context = IntPtr.Zero;
        try
        {
            if (D3D11CreateDevice(IntPtr.Zero, HardwareDriver, IntPtr.Zero, VideoSupport | BgraSupport, IntPtr.Zero, 0, SdkVersion, out device, out _, out context) < 0)
            {
                return null;
            }

            // The encoder and the writer call the device from their own threads.
            if (Marshal.QueryInterface(device, in MultithreadId, out var multithread) >= 0)
            {
                var protection = (ID3D10Multithread)Marshal.GetObjectForIUnknown(multithread);
                protection.SetMultithreadProtected(true);
                Marshal.ReleaseComObject(protection);
                Marshal.Release(multithread);
            }

            if (MFCreateDXGIDeviceManager(out int token, out var manager) < 0)
            {
                return null;
            }

            try
            {
                manager.ResetDevice(device, token);
            }
            catch (COMException)
            {
                Marshal.ReleaseComObject(manager);
                return null;
            }

            var made = new DeviceManager(manager, device);
            device = IntPtr.Zero;
            return made;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or COMException)
        {
            return null;
        }
        finally
        {
            if (context != IntPtr.Zero)
            {
                Marshal.Release(context);
            }

            if (device != IntPtr.Zero)
            {
                Marshal.Release(device);
            }
        }
    }

    /// <summary>Whether the encoder <paramref name="writer"/> holds for <paramref name="stream"/> is a hardware one.</summary>
    public static bool UsesHardware(IMFSinkWriter writer, int stream)
    {
        if (writer is not IMFSinkWriterEx extended)
        {
            return false;
        }

        for (int i = 0; i < 8; i++)
        {
            if (extended.GetTransformForStream(stream, i, out var category, out var transform) < 0)
            {
                return false;
            }

            try
            {
                if (category != VideoEncoderCategory)
                {
                    continue;
                }

                var mft = (IMFTransform)Marshal.GetObjectForIUnknown(transform);
                try
                {
                    return mft.GetAttributes(out var attributes) >= 0 && attributes is not null && HoldsHardwareUrl(attributes);
                }
                finally
                {
                    Marshal.ReleaseComObject(mft);
                }
            }
            finally
            {
                Marshal.Release(transform);
            }
        }

        return false;
    }

    private static bool HoldsHardwareUrl(IMFAttributes attributes)
    {
        try
        {
            return attributes.GetStringLength(HardwareUrl, out int length) >= 0 && length > 0;
        }
        finally
        {
            Marshal.ReleaseComObject(attributes);
        }
    }

    private static bool FindEncoder()
    {
        try
        {
            MediaFoundation.EnsureStarted();
            var output = new RegisterTypeInfo { MajorType = MediaFoundation.Formats.Video, Subtype = MediaFoundation.Formats.H264 };
            if (MFTEnumEx(VideoEncoderCategory, EnumHardware | EnumSortAndFilter, IntPtr.Zero, ref output, out var activates, out int count) < 0)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                Marshal.Release(Marshal.ReadIntPtr(activates, i * IntPtr.Size));
            }

            Marshal.FreeCoTaskMem(activates);
            return count > 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or COMException)
        {
            return false;
        }
    }

    /// <summary>The device manager given to a Sink Writer and the device it holds: released after the writer.</summary>
    public sealed class DeviceManager : IDisposable
    {
        private IntPtr _device;

        public DeviceManager(IMFDXGIDeviceManager manager, IntPtr device)
        {
            this.Manager = manager;
            this._device = device;
        }

        public IMFDXGIDeviceManager Manager { get; }

        public void Dispose()
        {
            MediaFoundation.Release(this.Manager);
            if (this._device != IntPtr.Zero)
            {
                Marshal.Release(this._device);
                this._device = IntPtr.Zero;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RegisterTypeInfo
    {
        public Guid MajorType;
        public Guid Subtype;
    }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, int flags, IntPtr featureLevels, int levels, int sdkVersion, out IntPtr device, out int level, out IntPtr context);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateDXGIDeviceManager(out int resetToken, out IMFDXGIDeviceManager manager);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFTEnumEx(Guid category, int flags, IntPtr inputType, ref RegisterTypeInfo outputType, out IntPtr activates, out int count);
}

[ComImport, Guid("9b7e4e00-342c-4106-a19f-4f2704f689f0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ID3D10Multithread
{
    [PreserveSig] void Enter();
    [PreserveSig] void Leave();
    [PreserveSig] int SetMultithreadProtected([MarshalAs(UnmanagedType.Bool)] bool protect);
    [PreserveSig] int GetMultithreadProtected();
}

[ComImport, Guid("eb533d5d-2db6-40f8-97a9-494692014f07"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFDXGIDeviceManager
{
    void CloseDeviceHandle(IntPtr device);
    void GetVideoService(IntPtr device, in Guid riid, out IntPtr service);
    void LockDevice(IntPtr device, in Guid riid, out IntPtr unknown, [MarshalAs(UnmanagedType.Bool)] bool block);
    void OpenDeviceHandle(out IntPtr device);
    void ResetDevice(IntPtr unknownDevice, int resetToken);
    [PreserveSig] int TestDevice(IntPtr device);
    void UnlockDevice(IntPtr device, [MarshalAs(UnmanagedType.Bool)] bool saveState);
}

/// <summary>IMFTransform, as far as <see cref="GetAttributes"/>: the methods before it hold their places only.</summary>
[ComImport, Guid("bf94c121-5b05-4e6f-8000-ba598961414d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFTransform
{
    [PreserveSig] int GetStreamLimits(out int inputMinimum, out int inputMaximum, out int outputMinimum, out int outputMaximum);
    [PreserveSig] int GetStreamCount(out int inputs, out int outputs);
    [PreserveSig] int GetStreamIDs(int inputSize, IntPtr inputs, int outputSize, IntPtr outputs);
    [PreserveSig] int GetInputStreamInfo(int stream, IntPtr info);
    [PreserveSig] int GetOutputStreamInfo(int stream, IntPtr info);
    [PreserveSig] int GetAttributes(out IMFAttributes? attributes);
}
