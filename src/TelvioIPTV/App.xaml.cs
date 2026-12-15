namespace TelvioIPTV;
public partial class App : System.Windows.Application
{
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        if (e.Args.Length != 2 || e.Args[0] != "--test-engine") { base.OnStartup(e); return; }
        try
        {
            if (e.Args[1] != (Environment.Is64BitProcess ? "x64" : "x86")) Environment.Exit(2);
            using var panel = new System.Windows.Forms.Panel();
            using var pip = new System.Windows.Forms.Panel();
            using var first = new Interop.MpvPlayer();
            using var second = new Interop.MpvPlayer();
            first.Initialize(panel.Handle);
            second.Initialize(pip.Handle);
            first.SetVolume(42);
            first.Mute(false);
            second.Mute(true);
            string version=first.Read("mpv-version"), main=first.Read("mute"),
                small=second.Read("mute"), volume=first.Read("volume");
            if (!version.Contains("0.42.0") || main!="no" || small!="yes" || !volume.StartsWith("42"))
                throw new InvalidOperationException($"MPV check: version={version}, main={main}, PiP={small}, volume={volume}");
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"test-error.txt"),ex.ToString());
            Environment.Exit(3);
        }
        Environment.Exit(0);
    }
}
