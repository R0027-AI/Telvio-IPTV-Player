namespace TelvioIPTV;
public record TrackChoice(int Id,string Language,string Title);
internal record StreamTrack(int Id,bool Sub,string Language,string Title,string Codec,string Layout)
{
    public static string Normalize(string lang)=>lang.Trim().ToLowerInvariant().Split('-','_')[0] switch {
        "uzb"=>"uz","rus"=>"ru","eng"=>"en","und" or "—"=>"",var code=>code };
    public string Code=>Language switch {"uz"=>"UZB","ru"=>"RUS","en"=>"ENG",_=>Language.ToUpperInvariant()};
    public string Label(string fallback,int index)
    {
        string name=Language switch {"uz"=>"Ўзбекча","ru"=>"Русский","en"=>"English",""=>fallback+" "+index,_=>Code};
        return Title.Length==0 || Title.Equals(name,StringComparison.OrdinalIgnoreCase)?name:name+" · "+Title;
    }
    public static StreamTrack? Preferred(IEnumerable<StreamTrack> list,TrackChoice? saved,string language)
    {
        var audio=list.Where(t=>!t.Sub).ToList();
        if(saved!=null){
            var matches=audio.Where(t=>t.Language==saved.Language && t.Title==saved.Title);
            var best=matches.FirstOrDefault(t=>t.Id==saved.Id);
            if(best!=null)return best;
            if(saved.Title!="" || saved.Language!=""){
                best=matches.FirstOrDefault() ?? audio.FirstOrDefault(t=>saved.Language!="" && t.Language==saved.Language);
                if(best!=null)return best;
            }
        }
        return audio.FirstOrDefault(t=>t.Language==language);
    }
    public static List<StreamTrack> Read(Func<string,string> read)
    {
        var tracks=new List<StreamTrack>();
        if(!int.TryParse(read("track-list/count"),out int count))return tracks;
        for(int i=0;i<Math.Min(count,256);i++){
            string Get(string key){
                var value=read($"track-list/{i}/{key}");
                return value=="—"?"":value.Trim();
            }
            var type=Get("type");
            if(type is not ("audio" or "sub") || !int.TryParse(Get("id"),out int id) || id<=0)continue;
            var layout=type=="audio"?Get("demux-channel-layout"):"";
            if(layout=="" && type=="audio") layout=Get("demux-channel-count") switch {"1"=>"Mono","2"=>"Stereo",""=> "",var n=>n+" ch"};
            tracks.Add(new(id,type=="sub",Normalize(Get("lang")),Get("title"),Get("codec").ToUpperInvariant(),layout));
        }
        return tracks;
    }
}
