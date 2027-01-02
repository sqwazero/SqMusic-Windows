using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;
using System.Text.RegularExpressions;
namespace SqMusic;
public sealed class Track : System.ComponentModel.INotifyPropertyChanged
{
    private bool isCurrent,favorite,cleanDisplay=true;
    private string path="",title="",artist="",album="",genre="";
    private uint year;
    private double length;
    private BitmapSource? artwork;
    private string? titleLabel,artistLabel,albumLabel,searchText;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string property)=>PropertyChanged?.Invoke(this,new(property));
    private void InvalidateSearch()=>searchText=null;
    [JsonIgnore] public bool IsCurrent {get=>isCurrent;set{if(isCurrent==value)return;isCurrent=value;Changed(nameof(IsCurrent));}}
    public string Path {get=>path;set{value??="";if(path==value)return;path=value;InvalidateSearch();Changed(nameof(Path));Changed(nameof(SourceLabel));}}
    public string Title {get=>title;set{value??="";if(title==value)return;title=value;titleLabel=null;InvalidateSearch();Changed(nameof(Title));Changed(nameof(TitleLabel));}}
    public string Artist {get=>artist;set{value??="";if(artist==value)return;artist=value;artistLabel=null;InvalidateSearch();Changed(nameof(Artist));Changed(nameof(ArtistLabel));}}
    public string Album {get=>album;set{value??="";if(album==value)return;album=value;albumLabel=null;InvalidateSearch();Changed(nameof(Album));Changed(nameof(AlbumLabel));}}
    public string Genre {get=>genre;set{value??="";if(genre==value)return;genre=value;InvalidateSearch();Changed(nameof(Genre));}}
    public uint Year {get=>year;set{if(year==value)return;year=value;InvalidateSearch();Changed(nameof(Year));}}
    public uint TrackNumber {get;set;}
    public double Length {get=>length;set{if(length==value)return;length=double.IsFinite(value)?Math.Max(value,0):0;Changed(nameof(Length));Changed(nameof(LengthLabel));}}
    public bool Favorite {get=>favorite;set{if(favorite==value)return;favorite=value;Changed(nameof(Favorite));Changed(nameof(FavoriteMark));}}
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
    [JsonIgnore] public BitmapSource? Artwork {get=>artwork;set{if(ReferenceEquals(artwork,value))return;artwork=value;Changed(nameof(Artwork));}}
    [JsonIgnore] public string SourceLabel => System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant();
    [JsonIgnore] public string FavoriteMark => Favorite ? "♥" : "";
    [JsonIgnore] public bool CleanDisplay {get=>cleanDisplay;set{if(cleanDisplay==value)return;cleanDisplay=value;titleLabel=artistLabel=albumLabel=null;Changed(nameof(TitleLabel));Changed(nameof(ArtistLabel));Changed(nameof(AlbumLabel));}}
    [JsonIgnore] public string TitleLabel =>titleLabel??=Label(Title,"Без названия");
    [JsonIgnore] public string ArtistLabel =>artistLabel??=Label(Artist,"Неизвестный исполнитель");
    [JsonIgnore] public string AlbumLabel =>albumLabel??=Label(Album,"—");
    private string Label(string raw,string fallback){var value=CleanDisplay?DisplayMetadata.Clean(raw):raw;return string.IsNullOrWhiteSpace(value)?(fallback=="Без названия"&&!string.IsNullOrWhiteSpace(raw)?raw:fallback):value;}
    [JsonIgnore] public string LengthLabel => Length > 0 ? TimeSpan.FromSeconds(Length).ToString(Length>=3600?@"h\:mm\:ss":@"m\:ss") : "—";
    internal string SearchText()=>searchText??=LibrarySearch.Normalize(Title+" "+Artist+" "+Album+" "+Genre+" "+(Year>0?Year.ToString():"")+" "+System.IO.Path.GetFileNameWithoutExtension(Path)+" "+SourceLabel);
    internal Track Snapshot(){var copy=(Track)MemberwiseClone();copy.PropertyChanged=null;copy.artwork=null;copy.ArtworkLoaded=false;copy.searchText=null;copy.titleLabel=copy.artistLabel=copy.albumLabel=null;return copy;}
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
    [JsonIgnore] public Track? FirstTrack {get;set;}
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
    public string Theme { get; set; } = "Персик";
    public bool DesignV5 {get;set;}
    public bool AutoAccent { get; set; } = false;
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
                LibraryState? result;
                using(var stream=File.OpenRead(candidate))result=JsonSerializer.Deserialize<LibraryState>(stream);
                if(result==null||result.Tracks==null||result.Playlists==null||result.Queue==null||result.History==null)continue;
                result.SmartRules=(result.SmartRules??[]).Where(r=>r!=null&&Guid.TryParse(r.Id,out _)&&!string.IsNullOrWhiteSpace(r.Name)&&r.Query!=null&&r.Filter!=null).DistinctBy(r=>r.Id).ToList();
                if(result.RemoveStreamingEntries()>0)
                {
                    string backup=path+".before-offline.bak";
                    try{if(!File.Exists(backup))File.Copy(candidate,backup);}catch{}
                }
                return result;
            }
            catch{}
        }
        return new();
    }
    internal LibraryState Snapshot()
    {
        var copy=(LibraryState)MemberwiseClone();
        copy.Tracks=Tracks.Select(t=>t.Snapshot()).ToList();
        copy.Playlists=Playlists.Select(p=>new Playlist{Name=p.Name,Paths=p.Paths.ToList()}).ToList();
        copy.SmartRules=SmartRules.ToList();copy.Queue=Queue.ToList();copy.History=History.ToList();
        copy.Gains=(float[])Gains.Clone();copy.MusicFolders=MusicFolders.ToList();
        copy.EqPresets=EqPresets.Select(p=>new EqPreset(p.Name,(float[])p.Gains.Clone())).ToList();return copy;
    }
    public void Save()=>SaveTo(StatePath);
    internal void SaveTo(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        string tmp=path+".tmp-"+Guid.NewGuid().ToString("N");
        try
        {
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(stream,this);stream.Flush(true);}
            if(File.Exists(path))File.Replace(tmp,path,path+".bak",true);else File.Move(tmp,path);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
