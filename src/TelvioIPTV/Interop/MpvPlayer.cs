using System.Runtime.InteropServices;
using System.IO;
namespace TelvioIPTV.Interop;
public sealed class MpvPlayer : IDisposable
{
    private IntPtr _handle;
    private bool _ready;
    public bool IsReady => _ready;
    private const string Dll = "libmpv-2.dll";
    private static readonly string RuntimeDirectory = AppContext.BaseDirectory;
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetDllDirectory(string lpPathName);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr mpv_create();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int mpv_set_option_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int mpv_initialize(IntPtr ctx);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int mpv_command_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string args);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern void mpv_terminate_destroy(IntPtr ctx);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mpv_get_property_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void mpv_free(IntPtr value);
    public string Read(string key)
    {
        if (!_ready) return "—";
        var ptr = mpv_get_property_string(_handle,key);
        if (ptr == IntPtr.Zero) return "—";
        try { return Marshal.PtrToStringUTF8(ptr) ?? "—"; }
        finally { mpv_free(ptr); }
    }
    public void Initialize(IntPtr videoHwnd)
    {
        if (_ready) return;
        // Ensure Windows can locate the bundled MPV DLLs and their MinGW dependencies.
        if (!File.Exists(Path.Combine(RuntimeDirectory, Dll)))
            throw new DllNotFoundException($"{Dll} топилмади. DLL файллар TelvioIPTVPlayer.exe ёнида бўлиши керак: {RuntimeDirectory}");
        if (!SetDllDirectory(RuntimeDirectory))
            throw new InvalidOperationException("MPV DLL папкасини Windows DLL қидирув йўлига қўшиб бўлмади.");
        _handle = mpv_create();
        if (_handle == IntPtr.Zero) throw new InvalidOperationException("libmpv-2.dll топилмади.");
        Set("wid", videoHwnd.ToInt64().ToString());
        Set("vo", "gpu"); Set("gpu-context", "d3d11"); Set("hwdec", "auto");
        Set("demuxer-max-back-bytes","96MiB"); Set("cache", "yes"); Set("cache-secs", "12"); Set("demuxer-readahead-secs", "8");
        Set("audio-pitch-correction", "yes"); Set("osd-level", "0"); Set("osd-bar", "no"); Set("keep-open", "yes");
        Set("video-sync", "audio"); Set("vd-lavc-threads", "0");
        var rc = mpv_initialize(_handle);
        if (rc < 0)
        {
            mpv_terminate_destroy(_handle);
            _handle = IntPtr.Zero;
            throw new InvalidOperationException($"libmpv ишга тушмади (код {rc}).");
        }
        _ready = true;
    }
    private void Set(string name,string value) { var rc = mpv_set_option_string(_handle,name,value); if (rc < 0) throw new InvalidOperationException($"mpv созламаси қабул қилинмади: {name} ({rc})"); }
    public void Play(string url)
    {
        Ensure();
        if (string.IsNullOrWhiteSpace(url)) throw new ArgumentException("Канал URL манзили бўш.", nameof(url));
        var rc = mpv_command_string(_handle, "loadfile " + Quote(url) + " replace");
        mpv_command_string(_handle,"set pause no");
        if (rc < 0) throw new InvalidOperationException($"MPV канални оча олмади (код {rc}).");
    }
    public void Mute(bool muted) { if(_ready) mpv_command_string(_handle,muted?"set mute yes":"set mute no"); }
    public void Seek(int seconds) { if(_ready) mpv_command_string(_handle,$"seek {seconds} relative+exact"); }
    public void Stop() { if (_ready) mpv_command_string(_handle,"stop"); }
    public void TogglePause() { if (_ready) mpv_command_string(_handle,"cycle pause"); }
    public void SetVolume(int volume) { if (_ready) mpv_command_string(_handle,$"no-osd set volume {Math.Clamp(volume,0,100)}"); }
    public void CycleAudio() { if (_ready) mpv_command_string(_handle,"cycle audio"); }
    public void CycleSubtitle() { if (_ready) mpv_command_string(_handle,"cycle sub"); }
    private static string Quote(string value) => "\"" + value.Replace("\\","\\\\").Replace("\"","\\\"").Replace("\n","\\n") + "\"";
    private void Ensure() { if (!_ready) throw new InvalidOperationException("Видео плеер ҳали тайёр эмас."); }
    public void Dispose() { if (_handle != IntPtr.Zero) { mpv_terminate_destroy(_handle); _handle=IntPtr.Zero; _ready=false; } }
}
