using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using System.Net.Http;
using System.IO;
using System.IO.Compression;
using System.Xml;
using TelvioIPTV.Models;
namespace TelvioIPTV.Services;
public sealed class EpgService
{
    public Dictionary<string,string> Icons { get; } = new(StringComparer.OrdinalIgnoreCase);
    public static string Cache(string source) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TelvioIPTV","EPG", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))+".xmltv");
    public static bool Fresh(string path) => File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromHours(24);
    public async Task<List<Programme>> LoadAsync(string source, CancellationToken ct = default, bool cached=false)
    {
        var path=Cache(source);
        if(cached) return await Parse(path,source,ct);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp=path+Guid.NewGuid().ToString("N");
        try {
            await using(var input=await OpenSourceAsync(source,ct))
            await using(var output=File.Create(tmp)) await input.CopyToAsync(output,ct);
            var result=await Parse(tmp,source,ct);
            if(result.Count==0) throw new InvalidDataException();
            ct.ThrowIfCancellationRequested();
            File.Move(tmp,path,true);
            return result;
        } finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
    private async Task<List<Programme>> Parse(string path,string source,CancellationToken ct)
    {
        await using var input=File.OpenRead(path);
        bool gzip=input.ReadByte()==31 && input.ReadByte()==139;
        input.Position=0;
        using Stream stream = gzip ? new GZipStream(input,CompressionMode.Decompress) : input;
        var settings = new XmlReaderSettings { Async = true, DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreComments = true, IgnoreWhitespace = true };
        var items = new List<Programme>();
        using var reader = XmlReader.Create(stream, settings);
        while (await reader.ReadAsync())
        {
            ct.ThrowIfCancellationRequested();
            if (reader.NodeType == XmlNodeType.Element && reader.Name == "channel")
            {
                string id = reader.GetAttribute("id") ?? "";
                using var info = reader.ReadSubtree();
                while (await info.ReadAsync())
                    if (info.NodeType == XmlNodeType.Element && info.Name == "icon" && id.Length > 0)
                    {
                        Uri.TryCreate(source,UriKind.Absolute,out var origin);
                        var logo = M3uParser.ResolveLogo(origin,info.GetAttribute("src") ?? "");
                        if (logo.Length > 0) Icons.TryAdd(id,logo);
                    }
                continue;
            }
            if (reader.NodeType != XmlNodeType.Element || reader.Name != "programme") continue;
            var channel = reader.GetAttribute("channel") ?? "";
            var start = ParseXmltvDate(reader.GetAttribute("start")); var stop = ParseXmltvDate(reader.GetAttribute("stop"));
            string title = "", desc = "";
            using var subtree = reader.ReadSubtree();
            await subtree.ReadAsync();
            while (!subtree.EOF)
            {
                if (subtree.NodeType == XmlNodeType.Element && subtree.Name == "title") title = await subtree.ReadElementContentAsStringAsync();
                else if (subtree.NodeType == XmlNodeType.Element && subtree.Name == "desc") desc = await subtree.ReadElementContentAsStringAsync();
                else if (!await subtree.ReadAsync()) break;
            }
            if (start.HasValue && stop.HasValue && stop > start) items.Add(new Programme { ChannelId = channel, Start = start.Value, Stop = stop.Value, Title = title, Description = desc });
        }
        return items;
    }
    private static async Task<Stream> OpenSourceAsync(string source, CancellationToken ct)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https"))
        { using var client = new HttpClient(); using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct); response.EnsureSuccessStatusCode(); return new MemoryStream(await response.Content.ReadAsByteArrayAsync(ct)); }
        return new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
    }
    private static DateTimeOffset? ParseXmltvDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var s = value.Trim();
        // XMLTV commonly uses offsets such as +0500; .NET expects +05:00.
        if (s.Length >= 5 && (s[^5] == '+' || s[^5] == '-') && s[^3] != ':')
            s = s.Insert(s.Length - 2, ":");
        if (DateTimeOffset.TryParseExact(s, "yyyyMMddHHmmss zzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) return dt;
        if (DateTime.TryParseExact(s, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var utc)) return new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out dt) ? dt : null;
    }
}
