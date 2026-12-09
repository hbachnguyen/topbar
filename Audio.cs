using System;
using System.Runtime.InteropServices;

// Core Audio interfaces in native vtable order.
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
class DeviceEnumerator {}
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDevices {
    void EnumEndpoints(int flow, int state, out IntPtr collection);
    void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
}
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDevice {
    void Activate(ref Guid id, uint context, IntPtr args, [MarshalAs(UnmanagedType.IUnknown)] out object value);
}
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IVolume {
    void Register(IntPtr callback);
    void Unregister(IntPtr callback);
    void GetChannelCount(out uint count);
    void SetMasterVolumeLevel(float level, IntPtr context);
    void SetMasterVolumeLevelScalar(float level, IntPtr context);
    void GetMasterVolumeLevel(out float level);
    void GetMasterVolumeLevelScalar(out float level);
    void SetChannelVolumeLevel(uint channel, float level, IntPtr context);
    void SetChannelVolumeLevelScalar(uint channel, float level, IntPtr context);
    void GetChannelVolumeLevel(uint channel, out float level);
    void GetChannelVolumeLevelScalar(uint channel, out float level);
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
}
static class Audio {
    public static bool Use(Action<IVolume> action) {
        IDevices devices = null;
        IDevice device = null;
        object volume = null;
        try {
            devices = (IDevices)new DeviceEnumerator();
            devices.GetDefaultAudioEndpoint(0, 1, out device);
            Guid id = typeof(IVolume).GUID;
            device.Activate(ref id, 23, IntPtr.Zero, out volume);
            action((IVolume)volume);
            return true;
        } catch (COMException) { return false; }
        finally {
            if (volume != null) Marshal.ReleaseComObject(volume);
            if (device != null) Marshal.ReleaseComObject(device);
            if (devices != null) Marshal.ReleaseComObject(devices);
        }
    }
}
