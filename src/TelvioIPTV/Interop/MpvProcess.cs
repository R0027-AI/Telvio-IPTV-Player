using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace TelvioIPTV.Interop;

// Official i686 builds ship mpv.exe. Each embedded view owns a separate IPC server.
public sealed class MpvPlayer : IDisposable
{
    private Process? process;
    private NamedPipeClientStream? pipe;
    private StreamReader? reader;
    private StreamWriter? writer;
    private int id;
    public bool IsReady => pipe?.IsConnected == true && process is { HasExited:false };

    public void Initialize(IntPtr videoHwnd)
    {
        if (IsReady) return;
        Dispose();
        string name = "Telvio-" + Guid.NewGuid().ToString("N");
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"mpv.exe"))
            { UseShellExecute=false, CreateNoWindow=true };
        foreach (var arg in new[] { "--no-config", "--idle=yes", "--no-terminal", "--no-osc",
            "--no-input-default-bindings","--no-input-vo-keyboard","--no-input-cursor",
            "--no-load-scripts","--osd-level=0","--no-osd-bar","--keep-open=yes",
            "--cache=yes","--demuxer-max-bytes=48MiB","--demuxer-max-back-bytes=32MiB",
            "--hwdec=auto","--vo=gpu","--gpu-context=d3d11",
            "--wid="+unchecked((uint)videoHwnd.ToInt32()), @"--input-ipc-server=\\.\pipe\"+name })
            start.ArgumentList.Add(arg);
        try
        {
            process = Process.Start(start) ?? throw new IOException("mpv.exe");
            pipe = new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous);
            pipe.Connect(6000);
            reader = new StreamReader(pipe,Encoding.UTF8,false,4096,true);
            writer = new StreamWriter(pipe,new UTF8Encoding(false),4096,true){NewLine="\n",AutoFlush=true};
        }
        catch { Dispose(); throw; }
    }

    private string Send(params object[] command)
    {
        if (!IsReady) return "—";
        using var timeout = new CancellationTokenSource(1500);
        try
        {
            var line = JsonSerializer.Serialize(new { command, request_id=++id });
            writer!.WriteLineAsync(line.AsMemory(),timeout.Token).GetAwaiter().GetResult();
            while (reader!.ReadLineAsync(timeout.Token).GetAwaiter().GetResult() is string response)
            {
                using var doc = JsonDocument.Parse(response);
                var root = doc.RootElement;
                if (!root.TryGetProperty("request_id",out var token) || token.GetInt32()!=id) continue;
                if (root.GetProperty("error").GetString()!="success") return "—";
                if (!root.TryGetProperty("data",out var data)) return "";
                return data.ValueKind switch {
                    JsonValueKind.True=>"yes", JsonValueKind.False=>"no",
                    JsonValueKind.Null=>"", _=>data.ToString() };
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException) { }
        Dispose();
        return "—";
    }

    public string Read(string key) => Send("get_property",key);
    public void Play(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || Send("loadfile",url,"replace")=="—")
            throw new IOException("MPV канални оча олмади.");
        Send("set_property","pause",false);
    }
    public void Mute(bool muted)=>Send("set_property","mute",muted);
    public void Seek(int seconds)=>Send("seek",seconds,"relative+exact");
    public void Stop()=>Send("stop");
    public void TogglePause()=>Send("cycle","pause");
    public void SetVolume(int volume)=>Send("set_property","volume",Math.Clamp(volume,0,100));
    public void CycleAudio()=>Send("cycle","audio");
    public void CycleSubtitle()=>Send("cycle","sub");
    public void Dispose()
    {
        pipe?.Dispose();
        pipe=null;
        reader=null;
        writer=null;
        if (process==null) return;
        try { if (!process.HasExited) { process.Kill(); process.WaitForExit(1000); } }
        catch (InvalidOperationException) { }
        finally { process.Dispose(); process=null; }
    }
}
