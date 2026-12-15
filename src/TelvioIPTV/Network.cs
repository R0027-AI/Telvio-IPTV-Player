using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using TelvioIPTV.Interop;
namespace TelvioIPTV;
public partial class MainWindow
{
    readonly DispatcherTimer _netTimer=new(){Interval=TimeSpan.FromSeconds(1)};
    Link? _mainNet,_pipNet;
    sealed class Link(MpvPlayer player,string url,bool live)
    {
        public readonly MpvPlayer Player=player;
        public readonly string Url=url;
        public readonly bool Live=live && Uri.TryCreate(url,UriKind.Absolute,out var u) && u.Scheme is "http" or "https" or "rtsp" or "rtmp";
        public readonly LinkPolicy Policy=new();
        public int Applied,Scan;
        public double Throughput;
        public (int Id,long Rate)[] Variants=[];
        public void Configure(bool smart)
        {
            int target=smart?Policy.Target:12;
            if(Applied==target && AppliedSmart==smart)return;
            AppliedSmart=smart;
            Applied=target;
            Player.SetProperty("cache-secs",target.ToString());
            Player.SetProperty("demuxer-readahead-secs",smart?target.ToString():"8");
            Player.SetProperty("cache-pause-wait",smart?Math.Clamp(target/6,1,5).ToString():"1");
        }
        bool AppliedSmart;
        public void Quality(double rate)
        {
            if(rate>0)Throughput=Throughput==0?rate:Throughput*.8+rate*.2;
            if(Scan--<=0){
                if(!int.TryParse(Player.Read("track-list/count"),out int count)||count<=0)return;
                Scan=29;
                var variants=new List<(int Id,long Rate)>();
                for(int i=0;i<Math.Min(count,128);i++){
                    var path=$"track-list/{i}/";
                    if(Player.Read(path+"type")=="video" &&
                       long.TryParse(Player.Read(path+"hls-bitrate"),out long bitrate) && bitrate>0 &&
                       int.TryParse(Player.Read(path+"id"),out int id) && id>0)variants.Add((id,bitrate));
                }
                Variants=variants.OrderBy(x=>x.Rate).ToArray();
            }
            if(Variants.Length<2 || !int.TryParse(Player.Read("vid"),out int active))return;
            int index=Array.FindIndex(Variants,v=>v.Id==active);
            int next=Policy.Choose(Variants.Select(v=>v.Rate).ToArray(),index,Throughput);
            if(next!=index && Player.SetProperty("vid",Variants[next].Id.ToString()))Policy.Switched();
        }
    }
    void InitNetwork(){
        _netTimer.Tick+=(_,_)=>{
            if(_mainNet!=null)MonitorLink(_mainNet,true);
            if(_pipNet!=null)MonitorLink(_pipNet,false);
        };
        _netTimer.Start();
        Closed+=(_,_)=>_netTimer.Stop();
    }
    void NetworkClick(object sender,RoutedEventArgs e){
        _store.SmartBuffer=SmartSwitch.IsChecked==true;
        _store.AutoQuality=QualitySwitch.IsChecked==true;
        _store.Reconnect=RetrySwitch.IsChecked==true;
        if(!_store.Reconnect)RetryTag.Visibility=Visibility.Collapsed;
        _mainNet?.Configure(_store.SmartBuffer);
        _pipNet?.Configure(_store.SmartBuffer);
        Persist();
    }
    void MonitorLink(Link link,bool main){
        var player=link.Player;
        if(!player.IsReady)return;
        double Read(string name,double fallback=-1)=>double.TryParse(player.Read(name),NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?n:fallback;
        double bytes=Read("cache-speed");
        if(bytes<0)bytes=Read("demuxer-cache-state/raw-input-rate");
        double seconds=Read("demuxer-cache-duration");
        if(main){
            RateTag.Text=bytes>=0?$"↓ {bytes*8/1000000:0.##} Mbps":"↓ — Mbps";
            BufferTag.Text=T("Буфер")+" "+(seconds>=0?$"{seconds:0.#} "+T("сон."):"—");
        }
        bool ended=player.Read("eof-reached")=="yes" || player.Read("idle-active")=="yes";
        if(!ended && player.Read("pause")=="yes"){link.Policy.Pause();return;}
        bool waiting=player.Read("paused-for-cache")=="yes";
        link.Policy.Sample(waiting,seconds,ended?double.NaN:Read("time-pos",double.NaN));
        link.Configure(_store.SmartBuffer);
        if(_store.AutoQuality && !ended)link.Quality(bytes*8);
        if(main && !ended && !waiting && link.Policy.Attempts==0)RetryTag.Visibility=Visibility.Collapsed;
        if(!link.Live || !_store.Reconnect || !link.Policy.Retry(ended))return;
        if(main){
            RetryTag.Visibility=Visibility.Visible;
            Reveal();
        }
        try{
            player.Play(link.Url);
            link.Scan=0;
            if(main)StartTracks();
            RouteAudio();
        }catch(InvalidOperationException){ /* bounded retry delay continues on next ticks */ }
    }
}
