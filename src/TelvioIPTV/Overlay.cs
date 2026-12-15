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
    private Action? _showPipControls;
    private MpvPlayer? _second;

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(D.Point point);
    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    private Action? _refreshPipLabels;
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
    private void PlacePip(Window win)
    {
        // WorkArea excludes the taskbar. Use physical coordinates on the main window's monitor.
        var area=F.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
        var scale=M.VisualTreeHelper.GetDpi(this);
        int gap=(int)Math.Round(12*scale.DpiScaleX);
        int width=Math.Min(area.Width-2*gap,(int)Math.Round(win.Width*scale.DpiScaleX));
        int height=Math.Min(area.Height-2*gap,(int)Math.Round(win.Height*scale.DpiScaleY));
        SetWindowPos(new System.Windows.Interop.WindowInteropHelper(win).Handle,IntPtr.Zero,
            area.Right-width-gap,area.Bottom-height-gap,width,height,0x0004 | 0x0010);
    }
    private void ApplyPipTheme()
    {
        if (_pip is not Window win) return;
        win.Background = Background;
        win.Foreground = Foreground;
        win.Resources["TileBrush"] = Resources["TileBrush"];
        win.Resources["Accent"]=Resources["Accent"];
        win.Resources["Ink"] = Resources["Ink"];
        win.Resources["Highlight"] = Resources["Highlight"];
        ApplyCaption(win);
    }
    private void ApplyCaption(Window win)
    {
        if (SystemParameters.HighContrast) return;
        SetTitleTheme(win, !_store.Light);
        var hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
        if (hwnd == IntPtr.Zero || !OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)) return;
        // DWM caption and text colors are COLORREF values (BGR).
        int caption = _store.Light ? 0xF6F2F0 : 0x151010;
        int ink = _store.Light ? 0x2A1C16 : 0xF8F4F4;
        DwmSetWindowAttribute(hwnd,35,ref caption,4);
        DwmSetWindowAttribute(hwnd,36,ref ink,4);
    }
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
        VideoHost.SizeChanged+=(_,_)=>{Place();CloseVolume();};
        _menuDelay.Tick+=(_,_)=>{
            if(VolumeCard.IsMouseOver || VolumeCard.IsMouseCaptureWithin ||
               VolumeMenu.PlacementTarget?.IsMouseOver==true) return;
            CloseMenu();
        };
        _displayDelay.Tick+=(_,_)=>CloseDisplay();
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
            if(EdgeMenu.IsOpen || VolumeMenu.IsOpen || TrackMenu.IsOpen)return;
            HideOverlay(); _last=F.Cursor.Position;
            if(IsActive && v.ClientRectangle.Contains(v.PointToClient(_last)) && !_invisible) {
                F.Cursor.Hide(); _invisible=true;
            }
        };
        _poll.Tick+=(_,_)=>ReadBadges();
        Deactivated+=(_,_)=>{EdgeMenu.IsOpen=false;RestoreCursor();HideOverlay();};
        Closed+=(_,_)=>{_edgeTimer.Stop();RestoreCursor(); _click.Dispose();_idle.Dispose();_poll.Dispose();};
        BottomArea.PreviewMouseWheel+=(_,e)=>{ AdjustVolume(e.Delta); e.Handled=true; };
        BottomArea.Resources["Ink"]=M.Brushes.White;
        BottomArea.Resources["Highlight"]=new M.SolidColorBrush(M.Color.FromRgb(102,20,140));
    }
    private readonly System.Windows.Threading.DispatcherTimer _edgeTimer=new(){Interval=TimeSpan.FromMilliseconds(70)};
    private D.Point _edgeLast;
    private void StartEdge()
    {
        // Reuse the existing virtualized channel list above the native MPV window.
        var content=ChannelsPane.Child;
        ChannelsPane.Child=null;
        EdgePanel.Child=content;
        var brush=((M.SolidColorBrush)Resources["PanelBrush"]).Clone();
        brush.Opacity=0.8;
        EdgePanel.Background=brush;
        _edgeLast=F.Cursor.Position;
        _edgeTimer.Tick+=CheckEdge;
        _edgeTimer.Start();
    }
    private void StopEdge()
    {
        _edgeTimer.Stop();
        _edgeTimer.Tick-=CheckEdge;
        EdgeMenu.IsOpen=false;
        var content=EdgePanel.Child;
        EdgePanel.Child=null;
        ChannelsPane.Child=content;
    }
    private void CheckEdge(object? sender,EventArgs e)
    {
        if(!_fullscreen || !IsActive || !VideoHost.IsVisible || TrackMenu.IsOpen || VolumeMenu.IsOpen)return;
        var pos=F.Cursor.Position;
        var moved=pos!=_edgeLast;
        _edgeLast=pos;
        var pt=VideoHost.PointFromScreen(new System.Windows.Point(pos.X,pos.Y));
        bool inside=pt.Y>=0 && pt.Y<VideoHost.ActualHeight && pt.X>=0;
        if(EdgeMenu.IsOpen){
            if(!EdgePanel.IsMouseCaptureWithin && (!inside || pt.X>EdgePanel.Width+3)){
                EdgeMenu.IsOpen=false;
                VideoHost.Child?.Focus();
                Reveal();
            }
            return;
        }
        if(!moved || !inside || pt.X>4 || _allChannels.Count==0)return;
        RestoreCursor();
        HideOverlay();
        EdgePanel.Width=Math.Min(ChannelsPane.Width,VideoHost.ActualWidth);
        EdgePanel.Height=VideoHost.ActualHeight;
        if(_current!=null && (Categories.Visibility==Visibility.Visible || !_view.Contains(_current)))CurrentFolder();
        EdgeMenu.IsOpen=true;
        if(ChannelList.SelectedItem!=null)ChannelList.ScrollIntoView(ChannelList.SelectedItem);
    }
    private void HideOverlay()
    {
        TrackMenu.IsOpen=false;CloseVolume();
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
        if(EdgeMenu.IsOpen)return;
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
        static void Badge(W.TextBlock label,string value)
        {
            label.Text=value;
            ((W.Border)label.Parent).Visibility=string.IsNullOrWhiteSpace(value) || value=="—"
                ? Visibility.Collapsed : Visibility.Visible;
        }
        Badge(QualityTag,quality);
        Badge(HeightTag,h>0?h+"p":"");
        Badge(CodecTag,codec);
        var layout=R("audio-params/hr-channels");
        Badge(AudioTag,string.Join(" ",new[]{R("audio-codec-name").ToUpperInvariant(),
            layout switch {"stereo"=>"Stereo","mono"=>"Mono",_=>layout}}.Where(x=>x!="" && x!="—")));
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
    private readonly System.Windows.Threading.DispatcherTimer _menuDelay=new(){Interval=TimeSpan.FromMilliseconds(350)};
    private readonly System.Windows.Threading.DispatcherTimer _displayDelay=new(){Interval=TimeSpan.FromSeconds(2)};
    private void CloseMenu(){_menuDelay.Stop();VolumeMenu.IsOpen=false;}
    private void CloseDisplay(){_displayDelay.Stop();VolumeDisplay.IsOpen=false;VolumeDisplay.PlacementTarget=null;}
    private void CloseVolume(){CloseMenu();CloseDisplay();}
    private void OpenVolume(object sender,System.Windows.Input.MouseEventArgs e)
    {
        RestoreCursor();
        CloseDisplay();
        VolumeMenu.PlacementTarget=(W.Button)sender;
        Level.Value=_volume;
        LevelText.Text=_volume+"%";
        VolumeMenu.IsOpen=true;
        _menuDelay.Start();
    }
    private void VolumeWheel(object sender,MouseWheelEventArgs e)
    {
        AdjustVolume(e.Delta);
        e.Handled=true;
    }
    private void LevelChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        int value=(int)Math.Round(e.NewValue);
        if(!IsLoaded || value==_volume)return;
        _volume=value;
        ApplyVolume();
    }
    private bool _pipWheel;
    private void ShowLevel()
    {
        Level.Value=_volume;
        LevelText.Text=PercentText.Text=_volume+"%";
        if(VolumeMenu.IsOpen)return;
        FrameworkElement target=_pip is {Content:FrameworkElement root} && (_pipWheel || _pip.IsActive) ? root : VideoHost;
        if(!target.IsVisible)return;
        LevelGlyph.Text=(string)SoundIcon.Content;
        LevelFill.Width=133.0*_volume/100;
        VolumeDisplay.PlacementTarget=target;
        VolumeDisplay.HorizontalOffset=Math.Max(0,(target.ActualWidth-232)/2);
        VolumeDisplay.VerticalOffset=Math.Max(0,target.ActualHeight-(target==VideoHost && _fullscreen?158:86));
        VolumeDisplay.IsOpen=true;
        _displayDelay.Stop();
        _displayDelay.Start();
    }
    private void ApplyVolume()
    {
        _player.SetVolume(_volume); _second?.SetVolume(_volume);
        FullSoundIcon.Content=SoundIcon.Content=_volume==0?"\uE74F":"\uE767";
        if(!_pipWheel)Reveal();
        ShowLevel();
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
            var win=new Window{Title="Telvio IPTV Player · PiP · "+channel.Name,Topmost=true,Width=500,Height=320,MinWidth=380,MinHeight=220,
                Background=Background,Foreground=Foreground,FontFamily=FontFamily,Icon=Icon};
            var root=new W.DockPanel();
            var buttons=new W.Primitives.UniformGrid{Rows=1,Margin=new Thickness(3,2,3,2),Height=26};
            W.DockPanel.SetDock(buttons,W.Dock.Bottom);
            root.Children.Add(buttons);
            var surface=new F.Panel{Dock=F.DockStyle.Fill};
            var panel=new F.Panel{BackColor=D.Color.Black,Dock=F.DockStyle.Fill,Enabled=false};
            surface.Controls.Add(panel);
            var host=new System.Windows.Forms.Integration.WindowsFormsHost{Child=surface};
            void PipWheel(int delta){
                _showPipControls?.Invoke();
                _pipWheel=true;
                try { AdjustVolume(delta); }
                finally { _pipWheel=false; }
            }
            surface.MouseWheel+=(_,e)=>{PipWheel(e.Delta);if(e is F.HandledMouseEventArgs h)h.Handled=true;};
            win.PreviewMouseWheel+=(_,e)=>{PipWheel(e.Delta);e.Handled=true;};
            root.Children.Add(host);win.Content=root;
            void RefreshLabels() {
                var captions=_lang switch {
                    "ru"=>new[]{"Основной","PiP","Оба","Без звука"},
                    "en"=>new[]{"Main","PiP","Both","Mute"},
                    _=>new[]{"Асосий","PiP","Иккаласи","Овозсиз"}};
                var tips=new[]{T("Асосий овоз"),T("PiP овози"),T("Иккала овоз"),T("Овозсиз")};
                for(int k=0;k<4;k++){
                    var b=(W.Button)buttons.Children[k];
                    b.ToolTip=tips[k];
                    b.Tag=k==_audio?"active":"";
                    b.Content=(k==_audio?"✓ ":"")+captions[k];
                }
            }
            void Select(int index) {
                _audio=index;
                RouteAudio();
                RefreshLabels();
            }
            for(int i=0;i<4;i++){
                int index=i;
                var b=new W.Button{Style=(Style)FindResource("PipRoute"),FontSize=12,Margin=new Thickness(2,1,2,1)};
                b.Click+=(_,_)=>{ Select(index); _showPipControls?.Invoke(); };
                buttons.Children.Add(b);
            }
            _refreshPipLabels=RefreshLabels;
            win.PreviewKeyDown+=(_,e)=>{
                if(e.Key==Key.Up || e.Key==Key.Down){AdjustVolume(e.Key==Key.Up?120:-120);e.Handled=true;}
            };
            _pip=win; _second=new MpvPlayer();
            win.Deactivated+=(_,_)=>CloseDisplay();
            win.LocationChanged+=(_,_)=>CloseDisplay();
            win.SourceInitialized+=(_,_)=>{ApplyPipTheme();PlacePip(win);};
            win.Activated+=(_,_)=>ApplyPipTheme();
            win.ContentRendered+=(_,_)=>ApplyPipTheme();

            // The native MPV child can consume WPF pointer messages. Check its
            // top-level HWND so movement over another window never wakes PiP.
            var timer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(75) };
            var last=F.Cursor.Position;
            var idle=new PipIdle();
            void RevealControls() {
                idle.Wake(Environment.TickCount64);
                buttons.Visibility=Visibility.Visible;
            }
            _showPipControls=RevealControls;
            timer.Tick+=(_,_)=>{
                var pos=F.Cursor.Position;
                bool moved=pos!=last;
                last=pos;
                if(win.WindowState==WindowState.Minimized) return;
                if(moved && GetAncestor(WindowFromPoint(pos),2)==new System.Windows.Interop.WindowInteropHelper(win).Handle)
                    RevealControls();
                if(idle.Hide(Environment.TickCount64) && !buttons.IsMouseCaptureWithin)
                    buttons.Visibility=Visibility.Collapsed;
            };
            win.StateChanged+=(_,_)=>RevealControls();
            win.PreviewMouseDown+=(_,_)=>RevealControls();
            win.PreviewKeyDown+=(_,_)=>RevealControls();
            win.Closed+=(_,_)=>{timer.Stop();_showPipControls=null;_refreshPipLabels=null;};
            win.Closed+=(_,_)=>{ _pipNet=null;_second?.Dispose();_second=null;_pip=null;_audio=0;RouteAudio(); };
            win.Show();RevealControls();timer.Start();
            try { _second.Initialize(panel.Handle);Select(1); }
            catch {win.Close();StatusText.Text=T("Канал очилмади");return;}
        }
        try { _showPipControls?.Invoke(); _pip.Title="Telvio IPTV Player · PiP · "+channel.Name;_pip.WindowState=WindowState.Normal;_second!.Play(channel.Url);_pipNet=new Link(_second,channel.Url,true);_pipNet.Configure(_store.SmartBuffer);RouteAudio(); }
        catch { _pip?.Close(); StatusText.Text=T("Канал очилмади"); }
    }
    private void RouteAudio(){
        _player.Mute(_audio is 1 or 3);_second?.Mute(_audio is 0 or 3);
        _second?.SetVolume(_volume);
    }
}


// Keep timing independent of wall clock changes and the main window.
internal sealed class PipIdle
{
    private long _lastActivity;
    public void Wake(long now) => _lastActivity=now;
    public bool Hide(long now) => now-_lastActivity>=3000;
}
