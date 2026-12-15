using F=System.Windows.Forms;
using D=System.Drawing;
using System.Windows;
using System.Windows.Input;
using System.Runtime.InteropServices;
using TelvioIPTV.Interop;
using TelvioIPTV.Models;
using System.Globalization;
using W=System.Windows.Controls;
using M=System.Windows.Media;
namespace TelvioIPTV;
public partial class MainWindow
{
    private readonly F.Timer _idle=new(){Interval=3000}, _click=new(){Interval=F.SystemInformation.DoubleClickTime}, _poll=new(){Interval=450};
    private D.Point _last;
    private bool _invisible;
    private Window? _pip;
    private MpvPlayer? _second;
    private int _audio;
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr h,int key,ref int value,int size);
    private static void SetTitleTheme(Window w,bool dark)
    {
        var h=new System.Windows.Interop.WindowInteropHelper(w).Handle;
        int value=dark?1:0;
        if(h!=IntPtr.Zero && DwmSetWindowAttribute(h,20,ref value,4)!=0)
            DwmSetWindowAttribute(h,19,ref value,4);
    }
    private void Install(VideoSurface v)
    {
        VideoHost.SizeChanged+=(_,_)=>Place();
        LocationChanged+=(_,_)=>HideOverlay();
        v.MouseMove+=(_,_)=>Moved();
        v.MouseLeave+=(_,_)=>RestoreCursor();
        v.MouseEnter+=(_,_)=>{ if(IsActive && !SearchBox.IsKeyboardFocused)v.Focus(); Moved(); };
        v.MouseDown+=(_,e)=>{
            if(e.Button!=F.MouseButtons.Left)return;
            v.Focus(); Reveal(); _click.Stop();
            if(e.Clicks==2) ToggleFullscreen(); else _click.Start();
        };
        _click.Tick+=(_,_)=>{_click.Stop();_player.TogglePause(); Reveal();};
        v.MouseWheel+=(_,e)=>AdjustVolume(e.Delta);
        VideoHost.PreviewMouseWheel+=(_,e)=>{AdjustVolume(e.Delta); e.Handled=true;};
        _idle.Tick+=(_,_)=>{
            HideOverlay(); _last=F.Cursor.Position;
            if(IsActive && v.ClientRectangle.Contains(v.PointToClient(_last)) && !_invisible) {
                F.Cursor.Hide(); _invisible=true;
            }
        };
        _poll.Tick+=(_,_)=>ReadBadges();
        Deactivated+=(_,_)=>{RestoreCursor();HideOverlay();};
        Closed+=(_,_)=>{RestoreCursor(); _click.Dispose();_idle.Dispose();_poll.Dispose();};
        BottomArea.PreviewMouseWheel+=(_,e)=>{ AdjustVolume(e.Delta); e.Handled=true; };
        BottomArea.Resources["Ink"]=M.Brushes.White;
        BottomArea.Resources["Highlight"]=new M.SolidColorBrush(M.Color.FromRgb(102,20,140));
    }
    private void HideOverlay()
    {
        _idle.Stop();_poll.Stop();Badges.IsOpen=false;Bottom.IsOpen=false;
    }
    private void Place()
    {
        double w=VideoHost.ActualWidth;
        BadgeArea.Width=BottomArea.Width=w;
        Bottom.VerticalOffset=Math.Max(0,VideoHost.ActualHeight-110);
        BadgeArea.SetValue(W.TextBlock.FontSizeProperty,Math.Clamp(w/72,11,17));
    }
    private void BarMove(object sender,System.Windows.Input.MouseEventArgs e)=>Moved();
    private void Moved(){if(_last!=F.Cursor.Position)Reveal();}
    private void RestoreCursor(){if(_invisible){F.Cursor.Show();_invisible=false;}}
    private void Reveal()
    {
        RestoreCursor();_last=F.Cursor.Position;
        if(!IsLoaded || _current==null || Editor.IsVisible || !IsActive)return;
        _idle.Stop();_idle.Start();_poll.Start();
        Place();ReadBadges();
        Badges.IsOpen=true;Bottom.IsOpen=_fullscreen;
    }
    private void ReadBadges()
    {
        string R(string key)=>_player.Read(key);
        int.TryParse(R("height"),out var h);
        string quality=h>=2160?"4K":h>=1080?"FHD":h>=720?"HD":h>0?"SD":"";
        var codec=R("video-format").ToUpperInvariant().Replace("H264","H.264").Replace("HEVC","H.265");
        string fps=DisplayValue.Fps(R("container-fps"));
        if(fps=="")fps=DisplayValue.Fps(R("estimated-vf-fps"));
        VideoInfo.Text=string.Join("   ",new[]{quality,h>0?h+"p":"",codec,fps}.Where(x=>x!="" && x!="—"));
        string rate=R("audio-params/samplerate");
        AudioInfo.Text=string.Join("   ",new[]{R("audio-codec-name").ToUpperInvariant(),R("audio-params/hr-channels"),rate=="—"?"":rate+" Hz"}.Where(x=>x!="" && x!="—"));
        LiveMark.Text=_archive==null?T("● ЭФИР").TrimStart('●',' '):T("Архив");
        PlayingName.Text=_current?.Name;
        var p=_archive??_now;
        PlayingTitle.Text=p?.Title??"";
        var pos=Position();
        TimeText.Text=pos.LocalDateTime.ToString("HH:mm:ss");
        EndText.Text=p?.Stop.LocalDateTime.ToString("HH:mm")??"";
        if(p!=null && p.Stop>p.Start) FullProgress.Value=Progress.Value=Math.Clamp((pos-p.Start).TotalSeconds*100/(p.Stop-p.Start).TotalSeconds,0,100);
        FullPauseIcon.Content=PauseIcon.Content=R("pause")=="yes"?"\uE768":"\uE769";
    }
    private void ApplyVolume()
    {
        _player.SetVolume(_volume); _second?.SetVolume(_volume);
        FullSoundIcon.Content=SoundIcon.Content=_volume==0?"\uE74F":"\uE767";
        Reveal();
    }
    private void AdjustVolume(int delta)
    {
        _volume=Math.Clamp(_volume+5*Math.Sign(delta),0,100);ApplyVolume();
    }
    private void PipClick(object s,RoutedEventArgs e)
    {
        if(s is W.Button {DataContext:Channel c})OpenPip(c);
        else OpenPip(_current);
    }
    private void OpenPip(Channel? channel)
    {
        if(channel==null)return;
        if(_fullscreen) ExitFullscreen();
        if(_pip==null) {
            var win=new Window{Topmost=true,Width=500,Height=350,MinWidth=380,MinHeight=220,
                Background=Background,Foreground=Foreground,FontFamily=FontFamily,Icon=Icon};
            var root=new W.DockPanel();
            var buttons=new W.Primitives.UniformGrid{Rows=1,Margin=new Thickness(5),Height=42};
            W.DockPanel.SetDock(buttons,W.Dock.Bottom);
            root.Children.Add(buttons);
            var panel=new F.Panel{BackColor=D.Color.Black,Dock=F.DockStyle.Fill};
            var host=new System.Windows.Forms.Integration.WindowsFormsHost{Child=panel};
            root.Children.Add(host);win.Content=root;
            var captions=_lang switch {
                "ru"=>new[]{"Основной","PiP","Оба","Без звука"},
                "en"=>new[]{"Main","PiP","Both","Mute"},
                _=>new[]{"Асосий","PiP","Иккаласи","Овозсиз"}};
            var tips=new[]{T("Асосий овоз"),T("PiP овози"),T("Иккала овоз"),T("Овозсиз")};
            void Select(int index) {
                _audio=index;RouteAudio();
                for(int k=0;k<4;k++){
                    var b=(W.Button)buttons.Children[k];
                    b.Background=k==index?new M.SolidColorBrush(M.Color.FromRgb(102,20,140)):(M.Brush)Resources["TileBrush"];
                    b.Foreground=k==index?M.Brushes.White:Foreground;
                    b.Content=(k==index?"✓ ":"")+captions[k];
                }
            }
            for(int i=0;i<4;i++){
                int index=i;
                var b=new W.Button{Style=(Style)FindResource(typeof(W.Button)),FontSize=13,Padding=new Thickness(2),ToolTip=tips[i]};
                b.Click+=(_,_)=>Select(index);
                buttons.Children.Add(b);
            }
            win.PreviewKeyDown+=(_,e)=>{
                if(e.Key==Key.Up || e.Key==Key.Down){AdjustVolume(e.Key==Key.Up?120:-120);e.Handled=true;}
            };
            _pip=win; _second=new MpvPlayer();
            win.Closing+=(_,_)=>{ _second?.Dispose();_second=null;_pip=null;_audio=0;RouteAudio(); };
            win.Show();SetTitleTheme(win,!_store.Light);
            try { _second.Initialize(panel.Handle);Select(0); }
            catch {win.Close();StatusText.Text=T("Канал очилмади");return;}
        }
        try { _pip.Title="Telvio IPTV Player · PiP · "+channel.Name;_pip.WindowState=WindowState.Normal;_second!.Play(channel.Url);RouteAudio(); }
        catch {StatusText.Text=T("Канал очилмади");}
    }
    private void RouteAudio(){
        _player.Mute(_audio is 1 or 3);_second?.Mute(_audio is 0 or 3);
        _second?.SetVolume(_volume);
    }
}
