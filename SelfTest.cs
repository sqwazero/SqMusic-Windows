using System.IO;
using System.Text.Json;
using NAudio.Wave;
namespace SqMusic;
internal static class SelfTest
{
    private sealed class TestSamples(float[] data,int rate=44100,int channels=1):ISampleProvider
    {
        private int index;
        public long FramePosition{get=>index/channels;set=>index=(int)Math.Clamp(value*channels,0,data.Length);}
        public WaveFormat WaveFormat{get;}=WaveFormat.CreateIeeeFloatWaveFormat(rate,channels);
        public int Read(float[] buffer,int offset,int count){int n=Math.Min(count,data.Length-index);Array.Copy(data,index,buffer,offset,n);index+=n;return n;}
    }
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
        Check(old.Theme=="Персик"&&old.Visualizer&&old.Animations,"5.0 peach default for unthemed libraries");
        old.Theme="Океан";old.Visualizer=false;old.Tracks[0].LyricsPath="demo.lrc";
        var newer=JsonSerializer.Deserialize<LibraryState>(JsonSerializer.Serialize(old))!;
        Check(newer.Theme=="Океан"&&!newer.Visualizer&&newer.Tracks[0].LyricsPath=="demo.lrc","Appearance and lyric path roundtrip");
        var upgraded=Equalizer.UpgradeGains([2,3,4,5,6]);
        Check(upgraded.Length==15&&upgraded[0]==2&&upgraded[5]==3&&upgraded[8]==4&&upgraded[11]==5&&upgraded[14]==6,"Five to fifteen band EQ migration");
        var ten=Equalizer.UpgradeGains([1,2,3,4,5,6,7,8,7,6]);
        Check(ten.Length==15&&ten[5]==4&&ten[8]==6&&ten[11]==8&&ten[14]==6,"Ten to fifteen band EQ migration");
        Check(Equalizer.UpgradeGains(Enumerable.Repeat(float.NaN,15).ToArray()).All(x=>x==0),"EQ sanitizes invalid gains");
        var eqTest=new Equalizer(new TestSamples(Enumerable.Repeat(.5f,128).ToArray(),8000),Enumerable.Repeat(8f,15).ToArray(),8);
        var eqBuffer=new float[128];Check(eqTest.Read(eqBuffer,0,eqBuffer.Length)==128&&eqBuffer.All(float.IsFinite),"EQ handles high boost and low sample rate");
        var limiter=new PeakLimiter(new TestSamples([2f,1f,-4f,-2f,float.NaN,float.PositiveInfinity],44100,2));
        var limited=new float[6];Check(limiter.Read(limited,0,6)==6&&limited.All(x=>float.IsFinite(x)&&Math.Abs(x)<=PeakLimiter.Ceiling)&&Math.Abs(limited[1]/limited[0]-.5)<.001,"Peak limiter bounds samples and preserves stereo balance");
        Check(Math.Abs(AudioLevel.GatedRms([0,.000001,.04,.04])-.2)<.00001&&AudioLevel.GatedRms([0,0])==0,"RMS gate excludes silence");
        Check(RepeatNavigation.Migrate(-1,true)==RepeatMode.One&&RepeatNavigation.Migrate(-1,false)==RepeatMode.Off&&RepeatNavigation.Migrate(2,false)==RepeatMode.All,"Legacy repeat migration");
        Check(RepeatNavigation.Next(3,2,1,true,_=>true).Index==0&&RepeatNavigation.Next(3,0,-1,true,_=>true).Index==2,"Repeat queue wraps both directions");
        Check(RepeatNavigation.Next(3,2,1,false,_=>true).Index==-1&&RepeatNavigation.Next(3,2,1,true,_=>false)==(-1,3),"Queue repeat bounded when files missing");
        Check(RepeatNavigation.ValidRange(1,2,3)&&!RepeatNavigation.ValidRange(1,1.9,3)&&!RepeatNavigation.ValidRange(1,4,3),"Loop validates range and track length");
        var loopSource=new TestSamples(Enumerable.Range(0,16).Select(x=>(float)x).ToArray(),4);
        var loop=new SegmentLoopProvider(loopSource,()=>loopSource.FramePosition,x=>loopSource.FramePosition=x);loop.SetRange(1,2);
        var loopBuffer=new float[10];Check(loop.Read(loopBuffer,0,10)==10&&loopBuffer.SequenceEqual(new float[]{4,5,6,7,4,5,6,7,4,5}),"A-B loop fills buffer across sample boundaries");
        loop.SetRange(null,null);Check(loop.Read(loopBuffer,0,2)==2&&loopBuffer[0]==6&&loopBuffer[1]==7,"Clearing loop resumes linear playback");
        Check(Equalizer.UpgradeGains(new float[10]).All(x=>x==0),"Flat EQ defaults");
        Check(AudioLevel.GainDb(.01,.1)==6&&AudioLevel.GainDb(.5,.99)<-8&&AudioLevel.GainDb(0,0)==0,"Bounded RMS normalization");
        newer.BassBoost=3;newer.Normalize=true;newer.CrossfadeSeconds=2;newer.GlobalKeys=true;
        var release=JsonSerializer.Deserialize<LibraryState>(JsonSerializer.Serialize(newer))!;
        Check(release.BassBoost==3&&release.Normalize&&release.CrossfadeSeconds==2&&release.GlobalKeys,"1.0 sound and Windows settings roundtrip");
        Check(!release.AutoScan&&!release.LightTheme&&!release.Gapless&&release.AudioLatency==150,"2.0 defaults preserve earlier behavior");
        release.MusicFolders.Add(@"C:\Music");release.LightTheme=true;release.TrayOnClose=true;release.SpectrumStyle="Линия";
        var v2=JsonSerializer.Deserialize<LibraryState>(JsonSerializer.Serialize(release))!;
        Check(v2.LightTheme&&v2.TrayOnClose&&v2.MusicFolders.Count==1&&v2.SpectrumStyle=="Линия","2.0 settings roundtrip");
        var dirty=new Track{Title="Тени [muzmo.ru]",Artist="[drivemusic.me] Исполнитель",Album="drivemusic.me"};
        Check(dirty.TitleLabel=="Тени"&&dirty.ArtistLabel=="Исполнитель"&&dirty.AlbumLabel=="—","Known download labels cleaned only in display");
        Check(dirty.Title=="Тени [muzmo.ru]"&&dirty.Artist.StartsWith("[drivemusic.me]"),"Original metadata preserved");
        dirty.CleanDisplay=false;Check(dirty.TitleLabel==dirty.Title&&dirty.ArtistLabel==dirty.Artist,"Cleanup is reversible");
        Check(DisplayMetadata.Clean("Песня (Live) [2024]")=="Песня (Live) [2024]"&&DisplayMetadata.Clean("Song example.com")=="Song example.com","Unrecognized text and artistic qualifiers preserved");
        Check(DisplayMetadata.Clean("Song - mp3party.net")=="Song"&&DisplayMetadata.Clean("www.muzmo.ru | Song")=="Song","Exact known edge site labels");
        var sameAlbum=new[]{new Track{Artist="A",Album="Greatest Hits"},new Track{Artist="B",Album="Greatest Hits"},new Track{Artist="a",Album="Greatest Hits"}};
        Check(CollectionWindow.BuildItems(sameAlbum,false).Count==2,"Same-named albums of different artists not merged");
        Check(CollectionWindow.BuildItems(sameAlbum,true).Count==2,"Artist collection case insensitive");
        Check(new LibraryState().CompactList&&new LibraryState().CleanNames,"Compact and clean display defaults");
        var filteredTracks=new[]{new Track{Path="a.flac",Genre="Инди",Year=2024,Favorite=true},new Track{Path="b.mp3",Genre="инди",Year=2024,PlayCount=3},new Track{Path="c.mp3",Genre="",Year=0}};
        Check(new LibraryFilter().Apply(filteredTracks).SequenceEqual(filteredTracks),"No filters preserves original order");
        Check(new LibraryFilter(Genre:"ИНДИ",Year:2024).Apply(filteredTracks).Count()==2,"Genre and year intersection");
        Check(new LibraryFilter(Format:"FLAC",Favorites:true,Listening:1).Apply(filteredTracks).Single()==filteredTracks[0],"Format favorites and unplayed filters combine");
        Check(new LibraryFilter(Genre:"",Year:0).Apply(filteredTracks).Single()==filteredTracks[2],"Missing genre and year are selectable");
        Check(new LibraryFilter(Listening:2).Apply(filteredTracks).Single()==filteredTracks[1],"Previously played filter");
        Check(!new LibraryFilter().Active&&new LibraryFilter(Year:0).Active,"Filter reset and active indicator");
        var selection=new[]{new Track{Title="A",PlayCount=3},new Track{Title="B",PlayCount=0},new Track{Title="C",PlayCount=7}};
        Check(LibraryTools.Smart(selection,"popular").Select(t=>t.Title).SequenceEqual(new[]{"C","A"})&&LibraryTools.Smart(selection,"unplayed").Single().Title=="B","Smart playlists");
        var now=new DateTime(2026,12,24,0,0,0,DateTimeKind.Utc);
        var recentAdded=new Track{Title="New",Path="fresh.flac",AddedAt=now.AddDays(-2),Length=420,Genre="Инди"};
        var remembered=new Track{Title="Old",Favorite=true,PlayCount=3,LastPlayed=now.AddDays(-80),AddedAt=now.AddDays(-90),Artist="Artist",Album="Album"};
        var recentlyPlayed=new Track{Title="Recent",Favorite=true,LastPlayed=now.AddDays(-1)};
        var smartTracks=new[]{recentAdded,remembered,recentlyPlayed};
        Check(LibraryTools.SmartKinds.Length==9&&LibraryTools.Smart(smartTracks,"added",now).Single()==recentAdded,"Nine smart collections and recent additions");
        Check(LibraryTools.Smart(smartTracks,"rediscover",now).Single()==remembered,"Rediscovery excludes recently played favorites");
        Check(LibraryTools.Smart(smartTracks,"lossless",now).Single()==recentAdded&&LibraryTools.Smart(smartTracks,"long",now).Single()==recentAdded,"Format and long track collections");
        var customRule=new SmartRule(Guid.NewGuid().ToString(),"Инди","жанр:инди",new LibraryFilter(Format:"FLAC"));
        var customState=new LibraryState{SmartRules=[customRule]};
        var customCopy=JsonSerializer.Deserialize<LibraryState>(JsonSerializer.Serialize(customState))!;
        Check(customCopy.SmartRules.Single().Apply(smartTracks).Single()==recentAdded,"Dynamic rule JSON roundtrip");
        var importedRules=new LibraryState();LibraryBackup.Merge(importedRules,customCopy);LibraryBackup.Merge(importedRules,customCopy);
        Check(importedRules.SmartRules.Count==1,"Backup merges smart rules without duplication");
        string folder=Path.Combine(Path.GetTempPath(),"SqMusic-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try{
            string a=Path.Combine(folder,"a.mp3"),b=Path.Combine(folder,"b.mp3"),c=Path.Combine(folder,"c.mp3");
            File.WriteAllBytes(a,[1,2,3]);File.WriteAllBytes(b,[1,2,3]);File.WriteAllBytes(c,[1,2,4]);File.WriteAllText(Path.Combine(folder,"ignore.txt"),"test");
            Check(LibraryTools.Scan([folder,a,"https://example.org/song.mp3"]).Length==3,"Local folder scan ignores non-audio and remote paths");
            var dup=LibraryTools.Duplicates(new[]{a,b,c}.Select(p=>new Track{Path=p}));
            Check(dup.Count==1&&dup[0].Count==2,"Exact duplicate hash detection");
        }finally{Directory.Delete(folder,true);}
        var gap=new GaplessProvider(new TestSamples([1,2]));int switches=0;
        Check(gap.TryQueue(new TestSamples([3,4,5]),()=>switches++),"Gapless accepts compatible format");
        float[] buffer=new float[5];int n=gap.Read(buffer,0,5);
        Check(n==5&&switches==1&&buffer.SequenceEqual(new float[]{1,2,3,4,5}),"Gapless fills same buffer across tracks");
        Check(!gap.TryQueue(new TestSamples([1],48000),()=>{}),"Gapless rejects different rates");
        Check(gap.TryQueue(new TestSamples([8]),()=>{})&&gap.CancelQueued()&&gap.Read(buffer,0,5)==0,"Gapless cancellation");
        var mark=new Track{Title="Demo"};int markEvents=0;mark.PropertyChanged+=(_,e)=>{if(e.PropertyName==nameof(Track.IsCurrent))markEvents++;};
        mark.IsCurrent=true;mark.IsCurrent=true;mark.IsCurrent=false;
        Check(markEvents==2&&!mark.IsCurrent,"Current track indicator notifies only on change");
        mark.IsCurrent=true;Check(!JsonSerializer.Deserialize<Track>(JsonSerializer.Serialize(mark))!.IsCurrent,"Current track indicator is not persisted");
        var qa=new Track{Title="A",Path="a.mp3"};var qb=new Track{Title="B",Path="b.mp3"};var qc=new Track{Title="C",Path="c.mp3"};var qd=new Track{Title="D",Path="d.mp3"};
        var ordered=new List<Track>{qa,qb,qc};
        PlaybackTools.InsertNext(ordered,qa,new[]{qc,qd});Check(ordered.SequenceEqual(new[]{qa,qc,qd,qb}),"Play next preserves current and avoids duplicates");
        PlaybackTools.Append(ordered,qa,new[]{qb,qd});Check(ordered.Count==4,"Queue append avoids duplicates");
        Check(PlaybackTools.Move(ordered,qa,qd,-1)&&ordered[1]==qd&&!PlaybackTools.Move(ordered,qa,qd,-1),"Queue editing preserves playing track");
        PlaybackTools.ShuffleUpcoming(ordered,qa,new Random(42));Check(ordered[0]==qa&&ordered.Distinct().Count()==4,"Shuffle preserves current and visits each track once");
        PlaybackTools.ClearUpcoming(ordered,qa);Check(ordered.SequenceEqual(new[]{qa}),"Clear upcoming preserves current");
        Check(PlaybackTools.Sort(new[]{qc,qa,qb},"title").SequenceEqual(new[]{qa,qb,qc}),"Title sort");
        var copyTarget=new LibraryState{Tracks=[qa],Playlists=[new Playlist{Name="Mix",Paths=["a.mp3"]}]};
        var incoming=new LibraryState{Tracks=[new Track{Path="a.mp3",Favorite=true,PlayCount=3},qb,new Track{Path="https://example.org/song.mp3"}],Playlists=[new Playlist{Name="Mix",Paths=["a.mp3","b.mp3"]}]};
        var imported=LibraryBackup.Merge(copyTarget,incoming);
        Check(imported.Tracks==1&&imported.Playlists==1&&copyTarget.Tracks.Count==2&&qa.Favorite&&qa.PlayCount==3&&copyTarget.Playlists[1].Name=="Mix (2)","Backup merge keeps data and rejects remote tracks");
        string folder2=Path.Combine(Path.GetTempPath(),"SqMusic-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder2);
        try
        {
            string f1=Path.Combine(folder2,"a.mp3"),f2=Path.Combine(folder2,"b.mp3"),m3u=Path.Combine(folder2,"test.m3u8");
            File.WriteAllBytes(f1,[1]);File.WriteAllBytes(f2,[2]);PlaylistFiles.Write(m3u,new[]{f2,f1});
            File.AppendAllText(m3u,"https://example.org/song.mp3\nmissing.mp3\n");
            var list=PlaylistFiles.Read(m3u);Check(list.Paths.SequenceEqual(new[]{f2,f1})&&list.Skipped==2,"Local M3U roundtrip rejects streams and missing files");
            string json=Path.Combine(folder2,"library.json");copyTarget.SaveTo(json);copyTarget.SortMode="artist";copyTarget.SaveTo(json);
            Check(LibraryState.LoadFrom(json).SortMode=="artist"&&File.Exists(json+".bak"),"Atomic state save keeps a previous copy");
            File.WriteAllText(json,"invalid");Check(LibraryState.LoadFrom(json).Tracks.Count==2,"Recovery from previous valid state");
            string exported=Path.Combine(folder2,"export.json");LibraryBackup.Export(exported,copyTarget);Check(LibraryBackup.Read(exported).Playlists.Count==2,"Backup export and read");
        }finally{Directory.Delete(folder2,true);}
        Check(!v2.UseWasapi&&v2.Speed==1&&v2.Balance==0&&!v2.AnalyzeBpm,"3.0 defaults preserve previous audio behavior");
        v2.UseWasapi=true;v2.Speed=1.25;v2.Balance=.3f;v2.EqPresets.Add(new("Custom",new float[10]));
        var v3=JsonSerializer.Deserialize<LibraryState>(JsonSerializer.Serialize(v2))!;
        Check(v3.UseWasapi&&v3.Speed==1.25&&v3.Balance==.3f&&v3.EqPresets.Single().Name=="Custom","3.0 sound settings roundtrip");
        Check(TempoAnalysis.Estimate(Enumerable.Range(0,2000).Select(i=>i%25==0?1d:0d).ToArray())==120,"BPM 120 pulse train");
        Check(TempoAnalysis.Estimate(new double[1000])==0,"BPM silence");
        qa.Artist="Artist";qb.Artist="Artist";qc.Artist="Different";qa.Bpm=120;qb.Bpm=122;
        Check(Recommendations.Similar(new[]{qa,qb,qc},qa).First()==qb,"Local similar tracks");
        var moodSeed=new Track{Title="A",Artist="A",Genre="Рок",Length=180};
        var moodMatch=new Track{Title="B",Artist="B",Genre="рок",Length=200};
        var lengthOnly=new Track{Title="C",Artist="C",Genre="Поп",Length=180};
        Check(Recommendations.Similar([moodSeed,moodMatch,lengthOnly],moodSeed).SequenceEqual(new[]{moodMatch}),"Similar tracks use genre, not duration alone");
        Check(DisplayMetadata.Clean("Песня (Live) [https://www.muzmo.ru/]")=="Песня (Live)","Clean download links without stripping versions");
        Check(DisplayMetadata.Clean("Song - muzofond.fm")=="Song"&&DisplayMetadata.Clean("Song - mymuzmo.ru")=="Song - mymuzmo.ru","Strip only exact labels");
        var mixArtists=Recommendations.Wave(Enumerable.Range(0,18).Select(i=>new Track{Artist="Artist"+(i%3)}),18,new Random(7),now);
        Check(mixArtists.Take(15).Select((t,i)=>mixArtists.Skip(i).Take(3).Select(a=>a.Artist).Distinct().Count()).All(n=>n==3),"Wave spaces three artists");
        var variety=Recommendations.Wave(Enumerable.Range(0,12).Select(i=>new Track{Artist=i<6?"A":"B",Favorite=i<6}),12,new Random(3),now);
        Check(variety.Take(10).Zip(variety.Skip(1).Take(9)).All(x=>x.First.Artist!=x.Second.Artist),"Wave diversifies adjacent artists while alternatives remain");
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var large=Enumerable.Range(0,10000).Select(i=>new Track{Path=$"track{i}.mp3",Title=$"Title {i:D5}",Artist=$"Artist {i%100}",PlayCount=i%5}).ToList();
        var wave=Recommendations.Wave(large,50,new Random(42));
        Check(wave.Count==50&&wave.Distinct().Count()==50,"10,000 track wave without duplicate tracks");
        Check(PlaybackTools.Sort(large,"title").Count()==10000,"10,000 track sort");
        passed.Add($"PERF 10,000 track wave and sort: {watch.ElapsedMilliseconds} ms");
        var control=new OutputControl(new TestSamples([1,1,1,1],44100,2)){Volume=.5f,Balance=1};
        var stereo=new float[4];Check(control.Read(stereo,0,4)==4&&stereo.SequenceEqual(new float[]{0,.5f,0,.5f}),"Stereo balance and volume");
        Check(OutputAudio.Speed(new TestSamples([1,2]),1.25).WaveFormat.SampleRate==44100,"Speed conversion preserves output rate");
        string folder3=Path.Combine(Path.GetTempPath(),"SqMusic-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder3);
        try{
            watch.Restart();var db=new ListeningStore(Path.Combine(folder3,"listening.db"));var today=DateTime.Today;
            db.Add(large.Select(t=>new ListeningSlice(ListeningStore.Day(today),t.Path,t.Title,t.Artist,1)));
            db.Add([new(ListeningStore.Day(today),large[0].Path,large[0].Title,large[0].Artist,2)]);
            var report=db.Report(today.AddDays(-6),today,false);
            Check(report.Seconds==10002&&report.Periods.Count==7&&report.Tracks[0].Seconds==3,"SQLite 10,000 rows, duration totals and aggregation");
            db.SaveTempo("demo",1,120);Check(db.ReadTempo("demo",1)==120&&db.ReadTempo("demo",2)==null,"SQLite tempo cache invalidation");
            db.MovePath(large[0].Path,"moved.mp3");Check(db.Report(today,today,false).Seconds==10002&&db.Report(today,today,false).Tracks[0].Seconds==3,"SQLite relink preserves listening totals");
            db.Clear();Check(db.Report(today,today,false).Seconds==0,"SQLite clear listening statistics");
            passed.Add($"PERF SQLite 10,000 rows and queries: {watch.ElapsedMilliseconds} ms");
        }finally{Directory.Delete(folder3,true);}
        var searchTrack=new Track{Title="Ёлки — огни",Artist="Полярный свет",Album="Моменты",Path="night_city.mp3"};
        Check(LibrarySearch.Filter([searchTrack],"СВЕТ елки").Single()==searchTrack&&LibrarySearch.Filter([searchTrack],"city полярный").Single()==searchTrack,"Multiword search across fields and ё/е");
        Check(!LibrarySearch.Filter([searchTrack],"нет елки").Any(),"Search requires every word");
        searchTrack.Genre="Инди";searchTrack.Year=2024;
        Check(LibrarySearch.Filter([searchTrack],"исполнитель:\"Полярный свет\" жанр:инди год:2024 формат:mp3").Single()==searchTrack,"Scoped search with quoted phrase and multiple fields");
        Check(!LibrarySearch.Filter([searchTrack],"альбом:полярный").Any()&&!LibrarySearch.Filter([searchTrack],"год:202").Any(),"Search scopes fields and exact year");
        Check(LibrarySearch.Filter([searchTrack],"gjkzhysq cdtn").Single()==searchTrack,"Wrong keyboard layout fallback");
        Check(LibrarySearch.Filter([searchTrack],"artist:\"полярный свет\"").Single()==searchTrack,"English search aliases");
        watch.Restart();Check(LibrarySearch.Filter(large,"artist 42").Count()>0,"10,000 track multiword search");passed.Add($"PERF 10,000 track search: {watch.ElapsedMilliseconds} ms");
        string folder4=Path.Combine(Path.GetTempPath(),"SqMusic-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder4);
        try{
            string oldPath=Path.Combine(folder4,"old.mp3"),newPath=Path.Combine(folder4,"new.mp3");
            File.WriteAllBytes(newPath,[1]);
            var moved=new Track{Path=oldPath,Favorite=true,PlayCount=3,Bpm=123,BpmStamp=17};
            var repair=new LibraryState{Tracks=[moved],Playlists=[new Playlist{Name="Mix",Paths=[oldPath]}],CurrentPath=oldPath,Queue=[oldPath],History=[new(oldPath,DateTime.UtcNow)]};
            Check(LibraryRepair.Relink(repair,moved,newPath)&&repair.Playlists[0].Paths[0]==newPath&&repair.CurrentPath==newPath&&repair.Queue[0]==newPath&&repair.History[0].Path==newPath&&moved.Favorite&&moved.PlayCount==3&&moved.Bpm==0,"Relink preserves references and clears stale tempo");
            var dupTrack=new Track{Path=oldPath};repair.Tracks.Add(dupTrack);
            Check(!LibraryRepair.Relink(repair,dupTrack,newPath)&&!LibraryRepair.Relink(repair,dupTrack,"https://example.org/song.mp3"),"Relink rejects duplicate and remote files");
        }finally{Directory.Delete(folder4,true);}
        var tap=new SpectrumTap(new TestSamples(signal));
        var testAudio=new float[signal.Length];tap.Read(testAudio,0,testAudio.Length);var frame1=tap.Snapshot();float[] frameCopy=frame1.ToArray();var frame2=tap.Snapshot();
        Check(ReferenceEquals(frame1,frame2)&&frameCopy.SequenceEqual(frame2)&&frame2.Max()>.8,"Reusable FFT buffers preserve signal");
        var tagged=new Track{Genre="Инди",Year=2026,TrackNumber=7};var taggedCopy=JsonSerializer.Deserialize<Track>(JsonSerializer.Serialize(tagged))!;
        Check(taggedCopy.Genre=="Инди"&&taggedCopy.Year==2026&&taggedCopy.TrackNumber==7&&LibrarySearch.Filter([taggedCopy],"инди 2026").Single()==taggedCopy,"Extended tags persist and are searchable");
        string folder5=Path.Combine(Path.GetTempPath(),"SqMusic-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder5);
        try{
            string wav=Path.Combine(folder5,"test.wav");
            using(var writer=new WaveFileWriter(wav,new WaveFormat(44100,16,1))){var bytes=new byte[88200];writer.Write(bytes,0,bytes.Length);}
            string segmentPath=Path.Combine(folder5,"segment.wav");
            using(var writer=new WaveFileWriter(segmentPath,new WaveFormat(8000,16,1)))
            {
                var pcm=new byte[48000];for(int i=0;i<24000;i++){short value=(short)(1000*(i/8000+1));pcm[i*2]=(byte)value;pcm[i*2+1]=(byte)(value>>8);}writer.Write(pcm,0,pcm.Length);
            }
            using(var audio=new AudioFileReader(segmentPath))
            {
                var segment=new SegmentLoopProvider(audio);segment.SetRange(1,2);var data=new float[9000];
                Check(segment.Read(data,0,data.Length)==data.Length&&data.All(x=>Math.Abs(x-2000f/32768)<.0001),"A-B repeat through real PCM WAV decoder");
            }
            var original=File.ReadAllBytes(wav);
            var backup=TagWriter.Write(wav,new("Demo","Artist","Album","Genre",2026,3));
            var info=Metadata.Read(wav,false);Check(File.ReadAllBytes(backup).SequenceEqual(original)&&info.Title=="Demo"&&info.Artist=="Artist"&&info.Album=="Album"&&info.Year==2026&&info.TrackNumber==3,"WAV tag edit keeps exact backup and reads tags");
            using(var audio=new WaveFileReader(wav))Check(audio.Length==88200,"Tag edit preserves audio sample data length");
            Check(!TagWriter.Supported("https://example.org/song.mp3")&&!TagWriter.Supported("test.aac"),"Tag writer rejects remote and unsupported format");
            string picture=Path.Combine(folder5,"cover.png");
            var bitmap=System.Windows.Media.Imaging.BitmapSource.Create(2,2,96,96,System.Windows.Media.PixelFormats.Bgra32,null,new byte[16],8);
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using(var fs=File.Create(picture))encoder.Save(fs);
            Check(Metadata.Read(wav).Artwork!=null,"Local folder cover fallback");
        }finally{Directory.Delete(folder5,true);}
        var settings=JsonSerializer.Deserialize<LibraryState>("{}")!;
        Check(settings.IncludeSubfolders&&settings.ScanMinutes==5&&settings.MiniTopmost&&settings.SystemControls,"3.3 defaults preserve old scanning and mini behavior");
        settings.IncludeSubfolders=false;settings.ScanMinutes=15;settings.MiniTopmost=false;settings.SystemControls=false;var settingsCopy=JsonSerializer.Deserialize<LibraryState>(JsonSerializer.Serialize(settings))!;
        Check(!settingsCopy.IncludeSubfolders&&settingsCopy.ScanMinutes==15&&!settingsCopy.MiniTopmost&&!settingsCopy.SystemControls,"3.3 settings roundtrip");
        string folder6=Path.Combine(Path.GetTempPath(),"SqMusic-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder6);
        try{
            string sub=Path.Combine(folder6,"sub");Directory.CreateDirectory(sub);File.WriteAllBytes(Path.Combine(folder6,"one.mp3"),[1]);File.WriteAllBytes(Path.Combine(sub,"two.mp3"),[1]);File.WriteAllBytes(Path.Combine(sub,".sqmusic-temp.mp3"),[1]);
            Check(LibraryTools.Scan([folder6],false).Length==1&&LibraryTools.Scan([folder6],true).Length==2,"Recursive and top-level scans skip editor temporary files");
        }finally{Directory.Delete(folder6,true);}
        var fit=WindowBounds.Fit(new System.Windows.Rect(30,0,1220,760),new System.Windows.Rect(0,0,1280,690),880,540);
        Check(fit.Width==1220&&fit.Height==690&&fit.Bottom==690,"1280x720 work area keeps controls above taskbar");
        var secondary=WindowBounds.ApplyWorkArea(default,new WindowBounds.RectI{Left=-1920,Top=0,Right=0,Bottom=1080},new WindowBounds.RectI{Left=-1880,Top=0,Right=0,Bottom=1040});
        Check(secondary.MaxPosition.X==40&&secondary.MaxPosition.Y==0&&secondary.MaxSize.X==1880&&secondary.MaxSize.Y==1040,"Maximized bounds respect secondary monitor and taskbar");
        var small=WindowBounds.Fit(new System.Windows.Rect(200,20,1220,760),new System.Windows.Rect(0,0,800,540),880,540);
        Check(small.Width==800&&small.Height==540&&small.Left==0&&small.Top==0,"Work area fits screens smaller than default minimum");
        Check(ThemeService.Preset("#0cA2ff")==System.Windows.Media.Color.FromRgb(12,162,255),"Custom RGB palette");
        Check(ThemeService.Preset("#xyz123")==ThemeService.Preset("Аметист"),"Invalid palette fallback");
        Check(ThemeService.Names.Length==10&&ThemeService.Names.Select(ThemeService.Preset).Distinct().Count()==10,"Ten distinct themes");
        Check(ThemeService.GlassOpacity(0)==1&&Math.Abs(ThemeService.GlassOpacity(100)-.8)<.001&&ThemeService.GlassOpacity(-1)==1,"Glass opacity is bounded");
        var defaults=new LibraryState();Check(defaults.GlassAmount==35&&defaults.MiniOpacity==88&&defaults.AnimationMs==180,"Appearance defaults");
        var cache=new ArtworkCache();var ca=new Track{Title="A"};var cb=new Track{Title="B"};var cc=new Track{Title="C"};
        cache.Remember(ca,null,2);cache.Remember(cb,null,2);cache.Touch(ca);cache.Remember(cc,null,2);
        Check(cache.Count==2&&ca.ArtworkLoaded&&cc.ArtworkLoaded&&!cb.ArtworkLoaded,"LRU cache bounds and negative entries");
        cache.Trim(1);Check(cache.Count==1&&!ca.ArtworkLoaded,"LRU economizes when budget changes");
        var notifications=new List<string?>();ca.PropertyChanged+=(_,e)=>notifications.Add(e.PropertyName);
        ca.Title="Новый";ca.Favorite=true;Check(ca.TitleLabel=="Новый"&&notifications.Contains("TitleLabel")&&notifications.Contains("FavoriteMark"),"Live row property notifications");
        Check(LibrarySearch.Filter([ca],"новый").Single()==ca,"Search cache populated");ca.Title="Другой";
        Check(!LibrarySearch.Filter([ca],"новый").Any()&&LibrarySearch.Filter([ca],"другой").Single()==ca,"Search cache invalidates when metadata changes");
        var snapshotSource=new LibraryState{Tracks=[ca],Playlists=[new Playlist{Name="A",Paths=["a.mp3"]}],Gains=[1,2],EqPresets=[new EqPreset("Preset",[1])]};
        var snapshot=snapshotSource.Snapshot();ca.Title="Заменён";snapshotSource.Playlists[0].Paths.Clear();snapshotSource.Gains[0]=9;snapshotSource.EqPresets[0].Gains[0]=9;
        Check(snapshot.Tracks[0].Title=="Другой"&&snapshot.Playlists[0].Paths.Count==1&&snapshot.Gains[0]==1&&snapshot.EqPresets[0].Gains[0]==1,"Persistence snapshot isolates mutable state");
        string writerFolder=Path.Combine(Path.GetTempPath(),"SqMusic-writer-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(writerFolder);
        try
        {
            string writerPath=Path.Combine(writerFolder,"state.json");var writer=new StateWriter(writerPath);
            for(int i=0;i<20;i++){snapshotSource.Volume=i/20d;writer.Enqueue(snapshotSource.Snapshot());}
            Check(writer.Flush()==null&&Math.Abs(LibraryState.LoadFrom(writerPath).Volume-.95)<.0001,"Single writer flush preserves newest state");
        }finally{Directory.Delete(writerFolder,true);}
        watch.Restart();LibrarySearch.Filter(large,"artist 42").Count();long cold=watch.ElapsedMilliseconds;
        watch.Restart();for(int i=0;i<10;i++)LibrarySearch.Filter(large,"artist 42").Count();
        passed.Add($"PERF 10,000 track cached search x10: {watch.ElapsedMilliseconds} ms (first query: {cold} ms)");
        var warm=System.Windows.Media.Color.FromRgb(170,70,20);var neutral=ThemeService.SurfaceSeed(warm,0);var vivid=ThemeService.SurfaceSeed(warm,2);
        Check(neutral.R-neutral.B<vivid.R-vivid.B,"Neutral background reduces warm artwork tint");
        Check(ThemeService.Contrast(ThemeService.Accent(warm),ThemeService.AccentInk(ThemeService.Accent(warm)))>=4.5,"Accent label has sufficient contrast");
        File.WriteAllLines(path,passed);
    }
}
