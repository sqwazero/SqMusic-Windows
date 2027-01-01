using System.IO;
using System.Text.Json;
namespace SqMusic;
public sealed class Track
{
    public string Path { get; set; } = "";
    public string Title { get; set; } = "";
    public bool Favorite { get; set; }
    public bool Online { get; set; }
    public string SourceLabel => Online ? "Онлайн • HTTPS" : System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant();
    public string FavoriteMark => Favorite ? "♥" : "";
}
public sealed class Playlist
{
    public string Name { get; set; } = "";
    public List<string> Paths { get; set; } = [];
    public override string ToString() => Name;
}
public sealed class LibraryState
{
    public List<Track> Tracks { get; set; } = [];
    public List<Playlist> Playlists { get; set; } = [];
    public float[] Gains { get; set; } = new float[5];
    public double Volume { get; set; } = .65;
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
