using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace TelvioIPTV.Services;

public sealed class PlaylistProfile
{
    public string Name { get; set; } = "";
    public string Source { get; set; } = "";
    public string Guide { get; set; } = "";
    public Dictionary<string,TrackChoice> AudioChoices { get; set; } = new();
    public HashSet<string> Stars { get; set; } = new();
    public List<string> Recent { get; set; } = new();
}

public sealed class PlaylistStore
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelvioIPTV");
    private static readonly string FileName = Path.Combine(Folder, "playlists.dat");
    public List<PlaylistProfile> Profiles { get; set; } = new();
    public string Language { get; set; } = "auto";
    public bool SmartBuffer { get; set; } = true;
    public bool AutoQuality { get; set; } = true;
    public bool Reconnect { get; set; } = true;
    public bool NetworkShown { get; set; }
    public bool PlaylistPromptShown { get; set; }
    public double TextSize { get; set; } = 14;
    public bool Light { get; set; }
    public double Sidebar { get; set; } = 280;
    public int Active { get; set; }

    public static PlaylistStore Read()
    {
        if (!File.Exists(FileName))
        {
            // Import only on first use. Keep the previous installation intact.
            var previous = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "BestIPTV", "playlists.dat");
            if (!File.Exists(previous)) return new();
            Directory.CreateDirectory(Folder);
            File.Copy(previous, FileName, overwrite:false);
        }
        var data = ProtectedData.Unprotect(File.ReadAllBytes(FileName), null, DataProtectionScope.CurrentUser);
        return JsonSerializer.Deserialize<PlaylistStore>(data) ?? throw new InvalidDataException();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var encrypted = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this), null, DataProtectionScope.CurrentUser);
        var temp = FileName + ".tmp";
        File.WriteAllBytes(temp, encrypted);
        File.Move(temp, FileName, true);
    }
}
