namespace TelvioIPTV.Models;
public sealed class Channel
{
    public string Name { get; set; } = "Unknown";
    public string Url { get; set; } = "";
    public string Group { get; set; } = "Other";
    public string Logo { get; set; } = "";
    public string TvgId { get; set; } = "";
    public string TvgName { get; set; } = "";
    public int ArchiveDays { get; set; } = -1;
    public string Catchup { get; set; } = "";
    public string CatchupSource { get; set; } = "";
    public bool IsFavorite { get; set; }
    public Uri? SafeLogo => Uri.TryCreate(Logo, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? u : null;
    public string OnAir { get; set; } = "";
    public double Percent { get; set; }
    public override string ToString() => Name;
}
