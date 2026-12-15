using System.Text.RegularExpressions;
using System.IO;
using System.Net.Http;
using TelvioIPTV.Models;
namespace TelvioIPTV.Services;
public static class M3uParser
{
    private static readonly Regex Attr = new("""(?<key>[\w-]+)\s*=\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)'|(?<value>[^\s,]+))""", RegexOptions.Compiled);
    public static async Task<List<Channel>> ParseAsync(string source, CancellationToken ct = default)
    {
        string text;
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https"))
        { using var http = new HttpClient(); http.Timeout = TimeSpan.FromSeconds(30); using var response = await http.GetAsync(uri, ct);
          response.EnsureSuccessStatusCode();
          uri = response.RequestMessage?.RequestUri ?? uri;
          text = await response.Content.ReadAsStringAsync(ct); }
        else text = await File.ReadAllTextAsync(source, ct);
        var items = Parse(text);
        foreach (var c in items) c.Logo = ResolveLogo(uri,c.Logo);
        return items;
    }
    public static string ResolveLogo(Uri? source, string value)
    {
        var path = value.Trim();
        if (path.Length == 0) return "";
        if (path.StartsWith("//")) path = (source?.Scheme == "http" ? "http:" : "https:") + path;
        if (source?.Scheme is "http" or "https" && Uri.TryCreate(source,path,out var resolved))
            return resolved.Scheme is "http" or "https" ? resolved.AbsoluteUri : "";
        return Uri.TryCreate(path,UriKind.Absolute,out var url) && url.Scheme is "http" or "https" ? url.AbsoluteUri : "";
    }
    public static List<Channel> Parse(string text)
    {
        var defaults = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<Channel>(); Channel? pending = null; string group = "";
        foreach (var raw in text.Split(new[] {"\r\n", "\n"}, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim().TrimStart('\uFEFF');
            if (line.StartsWith("#EXTM3U",StringComparison.OrdinalIgnoreCase))
            {
                foreach(Match m in Attr.Matches(line)) defaults[m.Groups["key"].Value]=m.Groups["value"].Value;
                continue;
            }
            if (line.StartsWith("#EXTGRP:", StringComparison.OrdinalIgnoreCase))
            {
                group = line[8..].Trim().Trim('"');
                if (pending != null && pending.Group.Length == 0) pending.Group = group;
                continue;
            }
            if (line.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase))
            {
                var attrs = Attr.Matches(line).Cast<Match>().GroupBy(m => m.Groups["key"].Value,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.Last().Groups["value"].Value,StringComparer.OrdinalIgnoreCase);
                var comma = Attr.Replace(line,m=>new string(' ',m.Length)).IndexOf(',');
                var explicitGroup = Get(attrs,"group-title",Get(attrs,"group",Get(attrs,"tvg-group",""))).Trim();
                if (explicitGroup.Length > 0) group = "";
                string Field(string key) => Get(attrs,key,Get(defaults,key,""));
                var daysText = Get(attrs,"catchup-days",Get(attrs,"tvg-rec",Get(defaults,"catchup-days",Get(defaults,"tvg-rec",""))));
                int days = int.TryParse(daysText,out int n) ? Math.Clamp(n,0,3650) : -1;
                pending = new Channel { Name = comma >= 0 ? line[(comma + 1)..].Trim() : "Unnamed channel", Group = explicitGroup, Logo = Get(attrs,"tvg-logo",""), TvgId = Get(attrs,"tvg-id",""), TvgName = Get(attrs,"tvg-name",""), ArchiveDays = days, Catchup = Field("catchup").ToLowerInvariant(), CatchupSource = Field("catchup-source") };
            }
            else if (pending != null && !line.StartsWith('#')) { if (pending.Group.Length == 0) pending.Group = group.Length > 0 ? group : "Гуруҳсиз";
                pending.Url = line; result.Add(pending); pending = null; }
        }
        return result;
    }
    private static string Get(Dictionary<string,string> d,string k,string fallback)=>d.TryGetValue(k,out var v)?v:fallback;
}
