using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace ZlayaPanel;

/// <summary>Описания COM-интерфейсов Windows Core Audio (порядок методов важен).</summary>
internal static class CoreAudio
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    public class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        void RegisterEndpointNotificationCallback(IntPtr client);
        void UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDevice
    {
        void Activate(ref Guid iid, uint clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        void OpenPropertyStore(uint access, out IPropertyStore properties);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out uint state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
        void SetValue(ref PropertyKey key, ref PropVariant value);
        void Commit();
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyKey
    {
        public Guid fmtid;
        public uint pid;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    public struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr ptr;
    }

    [DllImport("ole32.dll")]
    public static extern int PropVariantClear(ref PropVariant pv);

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr notify);
        void UnregisterControlChangeNotify(IntPtr notify);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float level, ref Guid context);
        void SetMasterVolumeLevelScalar(float level, ref Guid context);
        void GetMasterVolumeLevel(out float level);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float level, ref Guid context);
        void SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        void GetChannelVolumeLevel(uint channel, out float level);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        void GetVolumeStepInfo(out uint step, out uint stepCount);
        void VolumeStepUp(ref Guid context);
        void VolumeStepDown(ref Guid context);
        void QueryHardwareSupport(out uint mask);
        void GetVolumeRange(out float min, out float max, out float increment);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionManager2
    {
        void GetAudioSessionControl(IntPtr groupingParam, uint streamFlags, out IAudioSessionControl control);
        void GetSimpleAudioVolume(IntPtr groupingParam, uint streamFlags, out ISimpleAudioVolume volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        void RegisterSessionNotification(IntPtr notification);
        void UnregisterSessionNotification(IntPtr notification);
        void RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionId, IntPtr duck);
        void UnregisterDuckNotification(IntPtr duck);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, out IAudioSessionControl session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionControl
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        void GetGroupingParam(out Guid grouping);
        void SetGroupingParam(ref Guid grouping, ref Guid context);
        void RegisterAudioSessionNotification(IntPtr notification);
        void UnregisterAudioSessionNotification(IntPtr notification);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        void GetGroupingParam(out Guid grouping);
        void SetGroupingParam(ref Guid grouping, ref Guid context);
        void RegisterAudioSessionNotification(IntPtr notification);
        void UnregisterAudioSessionNotification(IntPtr notification);
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        void SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid context);
        void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}

public sealed record AudioState(float Volume, bool Muted, string Device);

public sealed record AudioSession(uint Pid, bool IsSystem, string Name, string? ExePath, float Volume, bool Muted)
{
    /// <summary>Ключ строки в микшере: все сеансы одной программы объединяются.</summary>
    public int Key => IsSystem ? 0 : (int)Pid;
}

/// <summary>Громкость системы и программ. Любая ошибка → null/пустой список, программа не падает.</summary>
internal static class AudioService
{
    private const uint CLSCTX_ALL = 23;
    private static readonly Dictionary<uint, (string Name, string? Path)> NameCache = new();

    private static CoreAudio.IMMDevice? DefaultDevice()
    {
        var enumerator = (CoreAudio.IMMDeviceEnumerator)new CoreAudio.MMDeviceEnumeratorCom();
        try
        {
            enumerator.GetDefaultAudioEndpoint(0 /* render */, 1 /* multimedia */, out var device);
            return device;
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    private static T? Activate<T>(CoreAudio.IMMDevice device) where T : class
    {
        Guid iid = typeof(T).GUID;
        device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out object obj);
        return obj as T;
    }

    public static AudioState? GetState()
    {
        try
        {
            var device = DefaultDevice();
            if (device == null) return null;
            try
            {
                var volume = Activate<CoreAudio.IAudioEndpointVolume>(device);
                if (volume == null) return null;
                try
                {
                    volume.GetMasterVolumeLevelScalar(out float level);
                    volume.GetMute(out bool muted);
                    return new AudioState(level, muted, DeviceName(device));
                }
                finally
                {
                    Marshal.ReleaseComObject(volume);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        catch
        {
            return null;
        }
    }

    public static void SetMasterVolume(float level)
    {
        WithEndpoint(v =>
        {
            Guid ctx = Guid.Empty;
            v.SetMasterVolumeLevelScalar(Math.Clamp(level, 0f, 1f), ref ctx);
        });
    }

    public static void ChangeMasterVolume(float delta)
    {
        WithEndpoint(v =>
        {
            Guid ctx = Guid.Empty;
            v.GetMasterVolumeLevelScalar(out float level);
            v.SetMasterVolumeLevelScalar(Math.Clamp(level + delta, 0f, 1f), ref ctx);
        });
    }

    public static void SetMute(bool mute)
    {
        WithEndpoint(v =>
        {
            Guid ctx = Guid.Empty;
            v.SetMute(mute, ref ctx);
        });
    }

    private static void WithEndpoint(Action<CoreAudio.IAudioEndpointVolume> action)
    {
        try
        {
            var device = DefaultDevice();
            if (device == null) return;
            try
            {
                var volume = Activate<CoreAudio.IAudioEndpointVolume>(device);
                if (volume == null) return;
                try { action(volume); }
                finally { Marshal.ReleaseComObject(volume); }
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        catch { }
    }

    /// <summary>Программы, которые сейчас используют звук (объединены по процессу).</summary>
    public static List<AudioSession> GetSessions()
    {
        var result = new Dictionary<int, AudioSession>();
        try
        {
            var device = DefaultDevice();
            if (device == null) return new List<AudioSession>();
            try
            {
                var manager = Activate<CoreAudio.IAudioSessionManager2>(device);
                if (manager == null) return new List<AudioSession>();
                try
                {
                    manager.GetSessionEnumerator(out var sessions);
                    sessions.GetCount(out int count);
                    for (int i = 0; i < count; i++)
                    {
                        sessions.GetSession(i, out var control);
                        try
                        {
                            var c2 = (CoreAudio.IAudioSessionControl2)control;
                            control.GetState(out int state);
                            if (state == 2) continue;   // сеанс закрыт

                            c2.GetProcessId(out uint pid);
                            bool system = c2.IsSystemSoundsSession() == 0;
                            var simple = (CoreAudio.ISimpleAudioVolume)control;
                            simple.GetMasterVolume(out float vol);
                            simple.GetMute(out bool muted);

                            int key = system ? 0 : (int)pid;
                            if (result.ContainsKey(key)) continue;

                            if (!NameCache.TryGetValue(pid, out var cached))
                            {
                                string? p = system ? null : Native.GetProcessPath(pid);
                                cached = (system ? "Системные звуки" : AppName(pid, p), p);
                                NameCache[pid] = cached;
                            }
                            result[key] = new AudioSession(pid, system, cached.Name, cached.Path, vol, muted);
                        }
                        catch { }
                        finally
                        {
                            Marshal.ReleaseComObject(control);
                        }
                    }
                    Marshal.ReleaseComObject(sessions);
                }
                finally
                {
                    Marshal.ReleaseComObject(manager);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        catch { }

        return result.Values
            .OrderBy(s => s.IsSystem ? 0 : 1)
            .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static void SetSessionVolume(int key, float level) => ForSessions(key, s => { Guid ctx = Guid.Empty; s.SetMasterVolume(Math.Clamp(level, 0f, 1f), ref ctx); });

    public static void SetSessionMute(int key, bool mute) => ForSessions(key, s => { Guid ctx = Guid.Empty; s.SetMute(mute, ref ctx); });

    private static void ForSessions(int key, Action<CoreAudio.ISimpleAudioVolume> action)
    {
        try
        {
            var device = DefaultDevice();
            if (device == null) return;
            try
            {
                var manager = Activate<CoreAudio.IAudioSessionManager2>(device);
                if (manager == null) return;
                try
                {
                    manager.GetSessionEnumerator(out var sessions);
                    sessions.GetCount(out int count);
                    for (int i = 0; i < count; i++)
                    {
                        sessions.GetSession(i, out var control);
                        try
                        {
                            var c2 = (CoreAudio.IAudioSessionControl2)control;
                            c2.GetProcessId(out uint pid);
                            bool system = c2.IsSystemSoundsSession() == 0;
                            int k = system ? 0 : (int)pid;
                            if (k == key) action((CoreAudio.ISimpleAudioVolume)control);
                        }
                        catch { }
                        finally
                        {
                            Marshal.ReleaseComObject(control);
                        }
                    }
                    Marshal.ReleaseComObject(sessions);
                }
                finally
                {
                    Marshal.ReleaseComObject(manager);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        catch { }
    }

    private static string AppName(uint pid, string? path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path))
            {
                string? description = FileVersionInfo.GetVersionInfo(path).FileDescription;
                if (!string.IsNullOrWhiteSpace(description)) return description;
                return Path.GetFileNameWithoutExtension(path);
            }
            return Process.GetProcessById((int)pid).ProcessName;
        }
        catch
        {
            return "Программа " + pid;
        }
    }

    private static string DeviceName(CoreAudio.IMMDevice device)
    {
        try
        {
            device.OpenPropertyStore(0, out var props);
            try
            {
                var key = new CoreAudio.PropertyKey { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
                props.GetValue(ref key, out var value);
                try
                {
                    if (value.vt == 31 && value.ptr != IntPtr.Zero)
                        return Marshal.PtrToStringUni(value.ptr) ?? "Устройство вывода";
                }
                finally
                {
                    CoreAudio.PropVariantClear(ref value);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(props);
            }
        }
        catch { }
        return "Устройство вывода";
    }
}
