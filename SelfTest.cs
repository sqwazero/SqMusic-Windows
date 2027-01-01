using System.IO;
using System.Text.Json;
namespace SqMusic;
internal static class SelfTest
{
    internal static void Run(string path)
    {
        var passed=new List<string>();
        void Check(bool success,string name){if(!success)throw new Exception("Test failed: "+name);passed.Add("PASS "+name);}
        var migrated=JsonSerializer.Deserialize<LibraryState>("""{"Tracks":[{"Path":"test.mp3","Title":"Local","Favorite":true},{"Path":"https://example.org/song","Online":true},{"Path":"radio.example","Radio":true},{"Path":"https://example.org/legacy"}],"Playlists":[{"Name":"Keep","Paths":["test.mp3","https://example.org/song","radio.example"]}],"Queue":["test.mp3","https://example.org/legacy"],"CurrentPath":"https://example.org/song","CurrentPosition":21,"History":[{"Path":"test.mp3","PlayedAt":"2025-01-01T10:00:00Z"},{"Path":"https://example.org/song","PlayedAt":"2025-01-01T11:00:00Z"}]}""")!;
        Check(migrated.RemoveStreamingEntries()==3&&migrated.Tracks.Count==1&&migrated.Tracks[0].Favorite,"Offline migration removes only streaming entries");
        Check(migrated.Playlists[0].Paths.SequenceEqual(new[]{"test.mp3"})&&migrated.Queue.SequenceEqual(new[]{"test.mp3"})&&migrated.History.Count==1&&migrated.CurrentPath==null&&migrated.CurrentPosition==0,"Offline migration preserves local references and clears streaming state");
        var old=JsonSerializer.Deserialize<LibraryState>("""{"Tracks":[{"Path":"test.mp3","Title":"Demo","Favorite":true}],"Playlists":[{"Name":"Keep","Paths":["test.mp3"]}]}""")!;
        Check(old.Tracks[0].Favorite&&old.History.Count==0&&old.Playlists.Count==1,"0.2 library compatibility");
        old.History.Add(new("test.mp3",DateTime.UtcNow));old.Tracks[0].PlayCount=1;
        var copy=JsonSerializer.Deserialize<LibraryState>(JsonSerializer.Serialize(old))!;
        Check(copy.History.Count==1&&copy.Tracks[0].PlayCount==1,"History JSON roundtrip");
        var silence=SpectrumMath.Bands(new float[2048],44100);
        Check(silence.All(v=>v==0),"Spectrum silence");
        var signal=Enumerable.Range(0,2048).Select(i=>(float)(.6*Math.Sin(2*Math.PI*1000*i/44100))).ToArray();
        var bins=SpectrumMath.Bands(signal,44100);
        int strongest=Array.IndexOf(bins,bins.Max());
        Check(bins.Max()>.8&&SpectrumMath.BandEdge(strongest,44100)<1200&&SpectrumMath.BandEdge(strongest+1,44100)>800,"Spectrum detects 1 kHz test tone");
        var lyrics=Lyrics.Parse("[offset:100]\n[00:02.00][00:05.50]Demo\n[00:03.00]Second");
        Check(lyrics.Timed&&lyrics.Lines.Count==3&&Math.Abs(lyrics.Lines[0].Seconds-2.1)<.01&&Lyrics.ActiveIndex(lyrics.Lines,3.2)==1&&Lyrics.ActiveIndex(lyrics.Lines,0)==-1,"LRC timestamps, offsets, active line");
        Check(!Lyrics.Parse("First line\nSecond line").Timed,"Plain text lyrics");
        Check(old.Theme=="Аметист"&&old.Visualizer&&old.Animations,"0.3 appearance default compatibility");
        old.Theme="Океан";old.Visualizer=false;old.Tracks[0].LyricsPath="demo.lrc";
        var newer=JsonSerializer.Deserialize<LibraryState>(JsonSerializer.Serialize(old))!;
        Check(newer.Theme=="Океан"&&!newer.Visualizer&&newer.Tracks[0].LyricsPath=="demo.lrc","Appearance and lyric path roundtrip");
        var upgraded=Equalizer.UpgradeGains([2,3,4,5,6]);
        Check(upgraded.Length==10&&upgraded[0]==2&&upgraded[3]==3&&upgraded[5]==4&&upgraded[9]==6,"Five to ten band EQ migration");
        Check(Equalizer.UpgradeGains(new float[10]).All(x=>x==0),"Flat EQ defaults");
        Check(AudioLevel.GainDb(.01,.1)==6&&AudioLevel.GainDb(.5,.99)<-8&&AudioLevel.GainDb(0,0)==0,"Bounded RMS normalization");
        newer.BassBoost=3;newer.Normalize=true;newer.CrossfadeSeconds=2;newer.GlobalKeys=true;
        var release=JsonSerializer.Deserialize<LibraryState>(JsonSerializer.Serialize(newer))!;
        Check(release.BassBoost==3&&release.Normalize&&release.CrossfadeSeconds==2&&release.GlobalKeys,"1.0 sound and Windows settings roundtrip");
        File.WriteAllLines(path,passed);
    }
}
