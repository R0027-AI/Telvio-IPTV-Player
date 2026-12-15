using TelvioIPTV.Services;
using TelvioIPTV.Models;
using System.Windows;
using System.IO;
namespace TelvioIPTV;
public partial class MainWindow
{
    private DateTime _checkAt;
    private CancellationToken? _busyGuide;
    private async void RefreshGuide(object s,RoutedEventArgs e)
    {
        if(string.IsNullOrWhiteSpace(Profile?.Guide)) { AddGuide(s,e); return; }
        await FetchGuide(true);
    }
    private async Task FetchGuide(bool force=false,bool initial=false)
    {
        var token=_loading.Token;
        if(Profile is not {} p || p.Guide.Length==0 || _busyGuide==token || token.IsCancellationRequested) return;
        _busyGuide=token;
        string source=p.Guide, path=EpgService.Cache(source);
        _checkAt=DateTime.UtcNow.AddMinutes(5);
        try {
            async Task Read(bool cached)
            {
                var epg=new EpgService();
                var map=await Task.Run(async ()=>(await epg.LoadAsync(source,token,cached))
                    .GroupBy(x=>x.ChannelId,StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g=>g.Key,g=>g.OrderBy(x=>x.Start).ToList(),StringComparer.OrdinalIgnoreCase),token);
                token.ThrowIfCancellationRequested();
                foreach(var c in _allChannels)
                    if(c.Logo.Length==0 && epg.Icons.TryGetValue(c.TvgId,out var icon)) c.Logo=icon;
                if(_current!=null && Logo.Source==null) SetLogo(_current);
                _guide=map; UpdateInfo(true);
            }
            if(initial && File.Exists(path)) {
                try { await Read(true); } catch when(!token.IsCancellationRequested) { force=true; }
            }
            if(force || !EpgService.Fresh(path)) {
                if(force) StatusText.Text=T("Юкланмоқда…");
                await Read(false);
                StatusText.Text=T("EPG янгиланди");
            }
            if(!token.IsCancellationRequested) _checkAt=File.GetLastWriteTimeUtc(path).AddHours(24);
        } catch when(token.IsCancellationRequested) { }
        catch { StatusText.Text=T("EPG юкланмади"); }
        finally { if(_busyGuide==token) _busyGuide=null; }
    }
    private DateTimeOffset _origin;
    private DateTimeOffset Position()
    {
        if(_archive==null) return DateTimeOffset.Now;
        return _origin.AddSeconds(double.TryParse(_player.Read("time-pos"),System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,out var t) && double.IsFinite(t) && t>=0 && t<864000 ? t : 0);
    }
    private void Jump(int delta)
    {
        if(_current==null) return;
        var target=Position().AddSeconds(delta);
        if(target>=DateTimeOffset.Now) { Play(_current); return; }
        var entry=Schedule.FirstOrDefault(p=>p.Start<=target && p.Stop>target);
        if(Archive.Available(_current,target,DateTimeOffset.Now)) {
            entry ??= new Programme { Start=target, Stop=DateTimeOffset.Now, Title=_current.Name };
            Play(_current,entry,target);
        } else _player.Seek(delta);
        Reveal();
    }
    private void SeekFraction(double fraction)
    {
        if(_current==null || (_archive??_now) is not {} p) return;
        var target=p.Start.AddSeconds((p.Stop-p.Start).TotalSeconds*Math.Clamp(fraction,0,1));
        if(target>=DateTimeOffset.Now) Play(_current);
        else Play(_current,p,target);
    }
}
