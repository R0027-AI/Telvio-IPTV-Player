using System.Windows;
using System.Windows.Threading;
using W=System.Windows.Controls;
using M=System.Windows.Media;
namespace TelvioIPTV;
public partial class MainWindow
{
    readonly DispatcherTimer _trackTimer=new(){Interval=TimeSpan.FromMilliseconds(500)};
    bool _restoreAudio;
    int _attempt;
    void InitTracks(){
        _trackTimer.Tick+=(_,_)=>{
            if(_current==null){ClearTracks();return;}
            RefreshTracks();
            if(++_attempt>=30 || !_restoreAudio)_trackTimer.Interval=TimeSpan.FromSeconds(10);
        };
        Closed+=(_,_)=>_trackTimer.Stop();
    }
    void ClearTracks(){
        _trackTimer.Stop();
        TrackMenu.IsOpen=false;
        FullAudioCount.Text=AudioCount.Text=FullSubtitleCount.Text=SubtitleCount.Text="";
    }
    void StartTracks(){
        ClearTracks();
        _attempt=0;
        _restoreAudio=true;
        _trackTimer.Interval=TimeSpan.FromMilliseconds(500);
        _trackTimer.Start();
    }
    List<StreamTrack> RefreshTracks(){
        if(_current==null)return new();
        var tracks=StreamTrack.Read(_player.Read);
        int audio=tracks.Count(t=>!t.Sub);
        FullAudioCount.Text=AudioCount.Text=audio.ToString();
        FullSubtitleCount.Text=SubtitleCount.Text=(tracks.Count-audio).ToString();
        if(audio==0)return tracks;
        var aid=_player.Read("aid");
        if(_restoreAudio && int.TryParse(aid,out _)){
            var saved=Profile?.AudioChoices.GetValueOrDefault(Id(_current));
            var pick=StreamTrack.Preferred(tracks,saved,"auto");
            if(pick==null)_restoreAudio=saved!=null;
            else if(aid==pick.Id.ToString() || _player.SetProperty("aid",pick.Id.ToString())){
                aid=pick.Id.ToString();
                _restoreAudio=false;
            }
        }
        return tracks;
    }
    void OpenTracks(object sender,bool sub){
        var items=RefreshTracks().Where(t=>t.Sub==sub).ToList();
        string key=sub?"sid":"aid", selected=_player.Read(key);
        string title=T(sub?"Субтитрлар":"Аудио");
        TrackTitle.Text=title+"  ·  "+items.Count;
        TrackRows.Children.Clear();
        void Add(string label,string details,string value,StreamTrack? track){
            bool active=selected==value || (value=="no" && !int.TryParse(selected,out _));
            var stack=new W.StackPanel{Width=252};
            stack.Children.Add(new W.TextBlock{Text=(active?"✓  ":"")+label,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
            if(details!="")stack.Children.Add(new W.TextBlock{Text=details,Opacity=.8,FontSize=12});
            var b=new W.Button{Content=stack,ToolTip=label,Style=(Style)FindResource(typeof(W.Button))};
            if(active){b.Background=new M.SolidColorBrush(M.Color.FromRgb(102,20,140));b.Foreground=M.Brushes.White;}
            b.Click+=(_,_)=>{
                TrackMenu.IsOpen=false;
                if(!_player.SetProperty(key,value)){StatusText.Text=T("Танлаб бўлмади");return;}
                if(!sub && _current!=null && Profile is {} p){
                    _restoreAudio=false;
                    if(track==null){p.AudioChoices.Remove(Id(_current));StartTracks();}
                    else {
                        p.AudioChoices[Id(_current)]=new(track.Id,track.Language,track.Title);
                    }
                    Persist();
                }
                Reveal();
            };
            TrackRows.Children.Add(b);
        }
        if(items.Count==0)TrackTitle.Text=T("Йўлакчалар топилмади");
        else {
            Add(T(sub?"Субтитрларни ўчириш":"Автоматик"),"",sub?"no":"auto",null);
            int index=0;
            foreach(var t in items)Add(t.Label(title,++index),string.Join("  ·  ",new[]{t.Codec,t.Layout}.Where(x=>x!="")),t.Id.ToString(),t);
        }
        TrackMenu.PlacementTarget=(W.Button)sender;
        TrackMenu.IsOpen=true;
    }
}
