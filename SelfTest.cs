using System.IO;
using System.Text.Json;
namespace SqMusic;
internal static class SelfTest
{
    internal static void Run(string path)
    {
        var passed=new List<string>();
        void Check(bool success,string name){if(!success)throw new Exception("Test failed: "+name);passed.Add("PASS "+name);}
        string radio="""
        [{"name":"Example public station","url_resolved":"https://example.org/radio","homepage":"https://example.org/","codec":"MP3","lastcheckok":1,"hls":0,"bitrate":128,"country":"Example"},
        {"name":"Insecure","url_resolved":"http://example.org/radio2","codec":"MP3","lastcheckok":1},
        {"name":"Broken","url_resolved":"https://example.org/radio3","codec":"MP3","lastcheckok":0},
        {"name":"Unsupported","url_resolved":"https://example.org/radio4","codec":"OGG","lastcheckok":1},
        {"name":"Duplicate","url_resolved":"https://example.org/radio","codec":"MP3","lastcheckok":1}]
        """;
        var rs=CatalogService.ParseRadio(radio);
        Check(rs.Count==1&&rs[0].IsRadio&&rs[0].CanPlay,"Radio metadata filters and deduplication");
        string commons="""
        {"query":{"pages":[
          {"title":"File:Example.mp3","imageinfo":[{"mime":"audio/mpeg","url":"https://upload.wikimedia.org/example.mp3","descriptionurl":"https://commons.wikimedia.org/wiki/File:Example.mp3","extmetadata":{"LicenseShortName":{"value":"Public domain"},"Artist":{"value":"<b>Example</b>"}}}]},
          {"title":"File:Licensed.ogg","imageinfo":[{"mime":"audio/ogg","url":"https://upload.wikimedia.org/example.ogg","descriptionurl":"https://commons.wikimedia.org/wiki/File:Licensed.ogg","extmetadata":{"LicenseShortName":{"value":"CC BY-SA 4.0"}}}]},
          {"title":"File:Unavailable.mp3","imageinfo":[{"mime":"audio/mpeg","url":"https://upload.wikimedia.org/example2.mp3","descriptionurl":"https://commons.wikimedia.org/wiki/File:Example2.mp3","extmetadata":{"LicenseShortName":{"value":"Unknown"}}}]}]}}
        """;
        var cs=CatalogService.ParseCommons(commons);
        Check(cs.Count==2&&cs[0].CanPlay&&!cs[1].CanPlay&&cs[0].Artist=="Example","Commons licenses and source-only results");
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
        File.WriteAllLines(path,passed);
    }
}
