using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;
using System.Text.RegularExpressions;
namespace SqMusic;
public sealed class Track
{
    public string Path { get; set; } = "";
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public double Length { get; set; }
    public bool Favorite { get; set; }
    public bool Online { get; set; }
    public bool Radio { get; set; }
    public string SourcePage { get; set; } = "";
    public string SourceDetail { get; set; } = "";
    public int PlayCount { get; set; }
    public string LyricsPath { get; set; } = "";
    public DateTime LastPlayed { get; set; }
    [JsonIgnore] public BitmapSource? Artwork { get; set; }
    [JsonIgnore] public string SourceLabel => Radio ? "Радио · HTTPS" : Online ? "Онлайн • HTTPS" : System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant();
    [JsonIgnore] public string FavoriteMark => Favorite ? "♥" : "";
    [JsonIgnore] public string ArtistLabel => string.IsNullOrWhiteSpace(Artist) ? (Online ? "Онлайн" : "Неизвестный исполнитель") : Artist;
    [JsonIgnore] public string AlbumLabel => string.IsNullOrWhiteSpace(Album) ? "—" : Album;
    [JsonIgnore] public string LengthLabel => Length > 0 ? TimeSpan.FromSeconds(Length).ToString(Length>=3600?@"h\:mm\:ss":@"m\:ss") : "—";
    public static (string Title,string Artist) ParseName(string path)
    {
        string clean=Regex.Replace(System.IO.Path.GetFileNameWithoutExtension(path),@"[_\s]+"," ").Trim();
        clean=Regex.Replace(clean,@"\s+\d{6,}$","").Trim();
        var parts=clean.Split(" - ",2,StringSplitOptions.TrimEntries);
        return parts.Length==2?(parts[1],parts[0]):(clean,"");
    }
}
public sealed class Playlist
{
    public string Name { get; set; } = "";
    public List<string> Paths { get; set; } = [];
    public override string ToString() => Name;
}
public sealed record HistoryEntry(string Path,DateTime PlayedAt);
public sealed class LibraryState
{
    public List<Track> Tracks { get; set; } = [];
    public List<Playlist> Playlists { get; set; } = [];
    public List<string> Queue { get; set; } = [];
    public List<HistoryEntry> History { get; set; } = [];
    public string? CurrentPath { get; set; }
    public double CurrentPosition { get; set; }
    public bool Shuffle { get; set; }
    public bool Repeat { get; set; }
    public float[] Gains { get; set; } = new float[5];
    public double Volume { get; set; } = .65;
    public string Theme { get; set; } = "Аметист";
    public bool AutoAccent { get; set; } = true;
    public bool Animations { get; set; } = true;
    public bool Visualizer { get; set; } = true;
    public static readonly string StatePath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SqMusic","library.json");
    public static LibraryState Load()
    {
        try { return JsonSerializer.Deserialize<LibraryState>(File.ReadAllText(StatePath)) ?? new(); }
        catch { return new(); }
    }
    public void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(StatePath)!);
        File.WriteAllText(StatePath+".tmp",JsonSerializer.Serialize(this));
        File.Move(StatePath+".tmp",StatePath,true);
    }
}
