using TelvioIPTV.Models;
namespace TelvioIPTV.Services;
public static class Archive
{
    public static bool Available(Channel c,DateTimeOffset at,DateTimeOffset now) =>
        at < now && c.ArchiveDays != 0 && (c.ArchiveDays < 0 || at >= now.AddDays(-c.ArchiveDays))
        && (c.CatchupSource.Length > 0 || c.ArchiveDays > 0 || c.Catchup is "shift" or "flussonic");
    public static string? Link(Channel c, DateTimeOffset at, DateTimeOffset stop, DateTimeOffset now)
    {
        if (!Available(c,at,now)) return null;
        long start=at.ToUnixTimeSeconds(), current=now.ToUnixTimeSeconds(), end=Math.Min(current,stop.ToUnixTimeSeconds());
        if(end<=start) return null;
        string url=c.CatchupSource;
        if (url.Length==0 && c.Catchup is "flussonic" or "fs")
            url=System.Text.RegularExpressions.Regex.Replace(c.Url,@"/(?:index|mono)\.m3u8(?=\?|$)", "/timeshift_abs-{utc}.m3u8");
        if (url.Length==0) url=(c.Url.Contains('?')?"&":"?")+"utc={utc}&lutc={lutc}";
        if (!url.Contains("{utc}") && !url.Contains("{start}") && !url.Contains("{offset}")) return null;
        foreach(var pair in new Dictionary<string,long>{{"utc",start},{"start",start},{"utcend",end},{"end",end},{"duration",end-start},{"lutc",current},{"now",current},{"offset",current-start}})
        {
            var key="{"+pair.Key+"}";
            url=url.Replace("$"+key,pair.Value.ToString()).Replace(key,pair.Value.ToString());
        }
        if (url.StartsWith('?') || url.StartsWith('&')) url=c.Url+(c.Url.Contains('?')?"&":"?")+url[1..];
        else if(c.Catchup=="append") url=c.Url+url;
        else if(url.StartsWith('/') && Uri.TryCreate(c.Url,UriKind.Absolute,out var origin)) url=new Uri(origin,url).AbsoluteUri;
        return !url.Contains('{') && Uri.TryCreate(url,UriKind.Absolute,out var uri) && uri.Scheme is "https" or "http" ? url : null;
    }
}
