using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;
using System.Text.RegularExpressions;
namespace SqMusic;
public sealed class Track : System.ComponentModel.INotifyPropertyChanged
{
    private bool isCurrent;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    [JsonIgnore] public bool IsCurrent {get=>isCurrent;set{if(isCurrent==value)return;isCurrent=value;PropertyChanged?.Invoke(this,new(nameof(IsCurrent)));}}
    public string Path { get; set; } = "";
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public string Genre {get;set;}="";
    public uint Year {get;set;}
    public uint TrackNumber {get;set;}
    public double Length { get; set; }
    public bool Favorite { get; set; }
    // These legacy flags are read only to migrate existing 0.3/0.4 libraries.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Online { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Radio { get; set; }
    public static bool IsRemotePath(string path)=>Uri.TryCreate(path,UriKind.Absolute,out var uri)&&!uri.IsFile;
    public int PlayCount { get; set; }
    public double Bpm {get;set;}
    public long BpmStamp {get;set;}
    public DateTime AddedAt {get;set;}
    public long MetadataStamp {get;set;}
    public int MetadataSchema {get;set;}
    public bool CustomMetadata {get;set;}
    public string CustomCover {get;set;}="";
    [JsonIgnore] public bool ArtworkLoaded {get;set;}
    public string LyricsPath { get; set; } = "";
    public DateTime LastPlayed { get; set; }
    [JsonIgnore] public BitmapSource? Artwork { get; set; }
    [JsonIgnore] public string SourceLabel => System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant();
    [JsonIgnore] public string FavoriteMark => Favorite ? "♥" : "";
    [JsonIgnore] public bool CleanDisplay {get;set;}=true;
    [JsonIgnore] public string TitleLabel {get{var value=CleanDisplay?DisplayMetadata.Clean(Title):Title;return string.IsNullOrWhiteSpace(value)?(string.IsNullOrWhiteSpace(Title)?"Без названия":Title):value;}}
    [JsonIgnore] public string ArtistLabel {get{var value=CleanDisplay?DisplayMetadata.Clean(Artist):Artist;return string.IsNullOrWhiteSpace(value)?"Неизвестный исполнитель":value;}}
    [JsonIgnore] public string AlbumLabel {get{var value=CleanDisplay?DisplayMetadata.Clean(Album):Album;return string.IsNullOrWhiteSpace(value)?"—":value;}}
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
public sealed record EqPreset(string Name,float[] Gains);
public sealed record HistoryEntry(string Path,DateTime PlayedAt);
public sealed class LibraryState
{
    public List<Track> Tracks { get; set; } = [];
    public List<Playlist> Playlists { get; set; } = [];
    public List<SmartRule> SmartRules {get;set;}=[];
    public List<string> Queue { get; set; } = [];
    public List<HistoryEntry> History { get; set; } = [];
    public string? CurrentPath { get; set; }
    public double CurrentPosition { get; set; }
    public bool Shuffle { get; set; }
    public bool Repeat { get; set; }
    public int RepeatMode {get;set;}=-1;
    public float[] Gains { get; set; } = new float[15];
    public float BassBoost { get; set; }
    public bool Normalize { get; set; }
    public int CrossfadeSeconds { get; set; }
    public bool GlobalKeys { get; set; }
    public double Volume { get; set; } = .65;
    public string Theme { get; set; } = "Аметист";
    public bool AutoAccent { get; set; } = true;
    public int AccentStrength {get;set;}=1;
    public bool Animations { get; set; } = true;
    public bool Visualizer { get; set; } = true;
    public bool LightTheme {get;set;}
    public string SpectrumStyle {get;set;}="Полосы";
    public List<string> MusicFolders {get;set;}=[];
    public bool AutoScan {get;set;}
    public bool IncludeSubfolders {get;set;}=true;
    public int ScanMinutes {get;set;}=5;
    public bool SystemControls {get;set;}=true;
    public bool MiniTopmost {get;set;}=true;
    public bool TrayOnClose {get;set;}
    public bool MediaKeys {get;set;}
    public string DeviceName {get;set;}="";
    public int AudioLatency {get;set;}=150;
    public bool Gapless {get;set;}
    public bool Economy {get;set;}
    public string SortMode {get;set;}="default";
    public bool UseWasapi {get;set;}
    public string WasapiDeviceId {get;set;}="";
    public double Speed {get;set;}=1;
    public float Balance {get;set;}
    public bool AnalyzeBpm {get;set;}
    public bool MiniGlass {get;set;}
    public int GlassAmount {get;set;}=35;
    public int MiniOpacity {get;set;}=88;
    public int AnimationMs {get;set;}=180;
    public bool CompactList {get;set;}=true;
    public bool CleanNames {get;set;}=true;
    public bool WaveOnHome {get;set;}
    public List<EqPreset> EqPresets {get;set;}=[];
    public static readonly string StatePath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SqMusic","library.json");
    public int RemoveStreamingEntries()
    {
        var removed=Tracks.Where(t=>t.Online||t.Radio||Track.IsRemotePath(t.Path)).Select(t=>t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Remote(string path)=>removed.Contains(path)||Track.IsRemotePath(path);
        int count=Tracks.RemoveAll(t=>Remote(t.Path));
        foreach(var list in Playlists)list.Paths.RemoveAll(Remote);
        Queue.RemoveAll(Remote);History.RemoveAll(h=>Remote(h.Path));
        if(CurrentPath!=null&&Remote(CurrentPath)){CurrentPath=null;CurrentPosition=0;}
        return count;
    }
    public static LibraryState Load()=>LoadFrom(StatePath);
    internal static LibraryState LoadFrom(string path)
    {
        foreach(string candidate in new[]{path,path+".bak"})
        {
            try
            {
                string original=File.ReadAllText(candidate);
                var result=JsonSerializer.Deserialize<LibraryState>(original);
                if(result==null||result.Tracks==null||result.Playlists==null||result.Queue==null||result.History==null)continue;
                result.SmartRules=(result.SmartRules??[]).Where(r=>r!=null&&Guid.TryParse(r.Id,out _)&&!string.IsNullOrWhiteSpace(r.Name)&&r.Query!=null&&r.Filter!=null).DistinctBy(r=>r.Id).ToList();
                if(result.RemoveStreamingEntries()>0)
                {
                    string backup=path+".before-offline.bak";
                    try{if(!File.Exists(backup))File.WriteAllText(backup,original);}catch{}
                }
                return result;
            }
            catch{}
        }
        return new();
    }
    public void Save()=>SaveTo(StatePath);
    internal void SaveTo(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        string tmp=path+".tmp-"+Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(tmp,JsonSerializer.Serialize(this));
            if(File.Exists(path))File.Replace(tmp,path,path+".bak",true);else File.Move(tmp,path);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
