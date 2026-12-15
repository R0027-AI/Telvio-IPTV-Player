namespace TelvioIPTV.Models;
public sealed class Programme
{
    public string ChannelId { get; set; } = "";
    public DateTimeOffset Start { get; set; }
    public DateTimeOffset Stop { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Replay { get; set; } = "";
    public bool IsCurrent => DateTimeOffset.Now >= Start && DateTimeOffset.Now < Stop;
}
