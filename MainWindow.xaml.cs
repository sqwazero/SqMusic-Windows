using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using NAudio.Wave.SampleProviders;
namespace SqMusic;
public partial class MainWindow : Window
{
    private LibraryState state = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private AudioFileReader? reader;
    private IWavePlayer? output;
    private OutputControl? outputControl;
    private MMDevice? endpoint;
    private Equalizer? eq;
    private GainProvider? gainProvider;
    private SegmentLoopProvider? loopProvider;
    private double? loopA,loopB;
    private RepeatMode repeatMode;
    private CancellationTokenSource? loudnessCancel;
    private readonly Dictionary<string,(long Stamp,float Db)> loudnessCache=new(StringComparer.OrdinalIgnoreCase);
    private IWavePlayer? fadingOutput;
    private OutputControl? fadingControl;
    private MMDevice? fadingEndpoint;
    private AudioFileReader? fadingReader;
    private readonly Stopwatch fadeWatch=new();
    private double fadeDuration;
    private readonly DispatcherTimer fadeTimer=new(){Interval=TimeSpan.FromMilliseconds(40)};
    private HwndSource? hotkeySource;
    private readonly List<int> hotkeys=[];
    [DllImport("user32.dll")]private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    private Track? current;
    private Playlist? activePlaylist;
    private List<Track> queue = [];
    private List<Track> visible = [];
    private LibraryFilter libraryFilter=new();
    private bool ready, favoritesOnly, shuffle, playing, seeking, updating, mini;
    private int generation;
    private double oldWidth, oldHeight,oldLeft,oldTop;
    private WindowState oldWindowState;
    private SystemMedia? systemMedia;
    private bool homeView=false, focusMode, historyView;
    private bool rightHidden;
    private Track? spotlightTrack;
    private string? groupArtist,groupAlbum;
    private int recordedGeneration=-1;
    private readonly string? previewDir=Environment.GetCommandLineArgs().SkipWhile(a=>a!="--preview").Skip(1).FirstOrDefault();
    private double resumePosition;
    private EqualizerWindow? equalizerWindow;
    private SettingsWindow? settingsWindow;
    private TrayService? tray;
    private bool exitRequested,closing,scanning,duplicateScan,repairScan;
    private readonly DispatcherTimer scanTimer=new(){Interval=TimeSpan.FromMinutes(5)};
    private readonly DispatcherTimer searchTimer=new(){Interval=TimeSpan.FromMilliseconds(180)};
    private readonly DispatcherTimer saveTimer=new(){Interval=TimeSpan.FromMilliseconds(550)};
    private readonly SemaphoreSlim metadataGate=new(1,1);
    private readonly ArtworkCache artCache=new();
    private readonly DispatcherTimer artTimer=new(){Interval=TimeSpan.FromMilliseconds(120)};
    private readonly DispatcherTimer persistenceTimer=new(){Interval=TimeSpan.FromMilliseconds(300)};
    private StateWriter? stateWriter;
    private bool artBusy,artPending;
    private int artEpoch;
    private int ArtworkLimit=>state.Economy?40:180;
    private int ArtworkPixels=>state.Economy?112:160;
    private string? smartView;
    private GaplessProvider? gaplessProvider;
    private sealed record PendingAudio(Track Track,AudioFileReader Reader,SegmentLoopProvider Loop,Equalizer Eq,GainProvider Gain,SpectrumTap Tap);
    private PendingAudio? pendingAudio;
    private int gaplessAttempt=-1;
    private QueueWindow? queueWindow;
    private DateTimeOffset? sleepUntil;
    private bool changingPlaylists;
    private ListeningStore? listeningStore;
    private readonly Dictionary<(string Day,string Path,string Title,string Artist),double> listeningPending=new();
    private readonly Stopwatch listeningClock=Stopwatch.StartNew();
    private double lastListenTick,lastListenFlush;
    private CancellationTokenSource? tempoCancel;
    private List<Track>? waveTracks;
    private string? recommendationTitle;
    private LyricDocument focusDocument=new(false,[]);
    private Track? focusLyricTrack;
    private string? focusLyricPath;
    private int focusLyricIndex=-1;
    private bool focusLyrics,fullFocus;
    private WindowState beforeFocus;
    private double lastSpeed=1;
    private LyricsWindow? lyricsWindow;
    private VisualizerWindow? visualizerWindow;
    private bool tagWriteLock;
    private Track? detailedArtTrack;
    private BitmapSource? detailedArt;
    private int detailRequest;
    private readonly DispatcherTimer spectrumTimer = new(){Interval=TimeSpan.FromMilliseconds(50)};
    private SpectrumTap? spectrumTap;
    private readonly float[] emptySpectrum=new float[SpectrumMath.BandCount];
    private BitmapSource? lastArtwork;
    private Track? lastShownTrack;
    private readonly HashSet<string> extensions = new(StringComparer.OrdinalIgnoreCase) { ".mp3",".wav",".aiff",".aif",".wma",".m4a",".aac",".flac" };
    public MainWindow()
    {
        InitializeComponent();
        state = previewDir==null?LibraryState.Load():new LibraryState();
        if(!state.DesignV5){state.DesignV5=true;state.Theme="Персик";state.AutoAccent=false;state.LightTheme=false;}
        if(previewDir==null)stateWriter=new StateWriter(LibraryState.StatePath,ex=>{if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(()=>{if(!closing)StatusText.Text="Ошибка сохранения: "+ex.Message;}));});
        artTimer.Tick+=async (_,_)=>{artTimer.Stop();await LoadVisibleArtwork();};
        persistenceTimer.Tick+=(_,_)=>{persistenceTimer.Stop();PersistSnapshot();};
        TrackList.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((_,_)=>ScheduleArtwork()));
        QueueList.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((_,_)=>ScheduleArtwork()));
        TrackList.ItemContainerGenerator.StatusChanged+=(_,_)=>ScheduleArtwork();
        if(state.History.Count==0)
            state.History=state.Tracks.Where(t=>t.LastPlayed!=default).OrderByDescending(t=>t.LastPlayed).Select(t=>new HistoryEntry(t.Path,t.LastPlayed)).Take(500).ToList();
        state.ScanMinutes=state.ScanMinutes is 1 or 5 or 15 or 30?state.ScanMinutes:5;scanTimer.Interval=TimeSpan.FromMinutes(state.ScanMinutes);
        state.Speed=state.Speed is .75 or 1 or 1.25 or 1.5 or 2?state.Speed:1;state.Balance=Math.Clamp(state.Balance,-1,1);state.Gains=Equalizer.UpgradeGains(state.Gains);state.BassBoost=float.IsFinite(state.BassBoost)?Math.Clamp(state.BassBoost,0,8):0;state.CrossfadeSeconds=Math.Clamp(state.CrossfadeSeconds,0,5);
        Volume.Value=Math.Clamp(state.Volume,0,1);
        ThemeService.Apply(state.Theme,null,false,state.LightTheme,state.AccentStrength,state.Economy?0:state.GlassAmount);ApplyDensity();
        ready=true;
        shuffle=state.Shuffle;repeatMode=RepeatNavigation.Migrate(state.RepeatMode,state.Repeat);
        ShuffleButton.Foreground=shuffle?(Brush)FindResource("Accent"):(Brush)FindResource("Ink");
        UpdateRepeatButton();
        var index=state.Tracks.GroupBy(t=>t.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
        queue=state.Queue.Where(index.ContainsKey).Select(p=>index[p]).Distinct().ToList();
        current=state.Tracks.FirstOrDefault(t=>Same(t.Path,state.CurrentPath??""));
        resumePosition=state.CurrentPosition;
        RefreshPlaylists(); Refresh(); UpdateNowPlaying(); UpdateQueue();
        Loaded+=async (_,_)=>{
            if(previewDir!=null){await RunPreview(previewDir);return;}
            var args=Environment.GetCommandLineArgs().Skip(1).Where(p=>!Track.IsRemotePath(p)&&File.Exists(p)&&extensions.Contains(Path.GetExtension(p))).Select(Path.GetFullPath).ToArray();
            if(args.Length>0){Import(args);var track=state.Tracks.FirstOrDefault(t=>Same(t.Path,args[0]));if(track!=null){queue=state.Tracks.Where(t=>args.Any(p=>Same(t.Path,p))).ToList();Start(track);}}
            ConfigureTray();ConfigureSystemMedia();ApplyHotkeys();
            try{listeningStore=new ListeningStore(ListeningStore.DefaultPath);}catch(Exception ex){StatusText.Text="Статистика недоступна: "+ex.Message;}
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);ScheduleArtwork();
            await LoadMetadata(state.Tracks.ToList());
            if(state.AutoScan)await ScanFolders();
        };
        timer.Tick += (_,_)=>{AccountListening();UpdateTime();if(playing||MainVisualVisible){lyricsWindow?.UpdatePosition(PositionSeconds());UpdateFocusLyricsPosition();}if(playing){MaybeCrossfade();MaybeGapless();}UpdateSleep();}; timer.Start();
        scanTimer.Tick+=async (_,_)=>{if(state.AutoScan)await ScanFolders();};scanTimer.Start();
        searchTimer.Tick+=(_,_)=>{searchTimer.Stop();Refresh();};
        saveTimer.Tick+=(_,_)=>{saveTimer.Stop();Save();};
        spectrumTimer.Tick+=(_,_)=>RenderSpectrum();
        fadeTimer.Tick+=(_,_)=>UpdateFade();
        SourceInitialized+=(_,_)=>{hotkeySource=(HwndSource?)PresentationSource.FromVisual(this);hotkeySource?.AddHook(HotkeyMessage);hotkeySource?.AddHook(WindowBounds.Handle);ApplyHotkeys();};
        AddHandler(Mouse.MouseMoveEvent,new MouseEventHandler(HoverButton),true);
        IsVisibleChanged+=(_,_)=>{if(ready)UpdateSpectrumActivity();};
        StateChanged+=(_,_)=>{UpdateSpectrumActivity();if(previewDir==null&&WindowState==WindowState.Normal&&!mini)Dispatcher.BeginInvoke(new Action(()=>WindowBounds.FitNormal(this)),DispatcherPriority.Loaded);};
        SizeChanged+=(_,_)=>{UpdateResponsiveLayout();if(ready)ScheduleArtwork();};
        Loaded+=(_,_)=>{if(previewDir==null)WindowBounds.FitNormal(this);UpdateResponsiveLayout();};
        Closing += (_,e)=> { if(previewDir==null&&state.TrayOnClose&&!exitRequested&&tray!=null){e.Cancel=true;Hide();UpdateSpectrumActivity();return;}closing=true;timer.Stop();scanTimer.Stop();searchTimer.Stop();saveTimer.Stop();artTimer.Stop();persistenceTimer.Stop();spectrumTimer.Stop();RemoveHotkeys();SavePlayback();StopPlayback();tempoCancel?.Cancel();FlushListening();if(stateWriter?.Flush() is Exception writeError)MessageBox.Show("Не удалось сохранить медиатеку: "+writeError.Message,"Sq Music");systemMedia?.Dispose();systemMedia=null;tray?.Dispose(); };
    }
    private async Task RunPreview(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var titles=new[]{"Ночной город","Тихие улицы","Северное сияние","Первый луч","До рассвета","Голубая даль","Океан света"};
            var colors=new[]{"#6A4D9C","#3A7892","#C35F89","#AF814A","#426968","#5C6EBA","#A47BBD"};
            for(int i=0;i<titles.Length;i++)
            {
                var art=new System.Windows.Media.DrawingGroup();
                using(var dc=art.Open())
                {
                    var color=(Color)ColorConverter.ConvertFromString(colors[i]);
                    dc.DrawRectangle(new LinearGradientBrush(color,Color.FromRgb(24,18,40),45),null,new Rect(0,0,240,240));
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(110,240,218,255)),null,new Point(172-i*8,65+i*10),52,52);
                    for(int j=0;j<4;j++)dc.DrawEllipse(null,new Pen(new SolidColorBrush(Color.FromArgb(80,240,230,255)),2),new Point(108,150),35+j*18,29+j*18);
                }
                var bitmap=new System.Windows.Media.DrawingImage(art);bitmap.Freeze();
                var visual=new DrawingVisual();using(var dc=visual.RenderOpen())dc.DrawImage(bitmap,new Rect(0,0,240,240));
                var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(240,240,96,96,PixelFormats.Pbgra32);bmp.Render(visual);bmp.Freeze();
                state.Tracks.Add(new Track{Path="preview-"+i+(i%3==0?".flac":".mp3"),Genre=i%2==0?"Инди":"Поп",Year=(uint)(2022+i%3),PlayCount=i%2,AddedAt=DateTime.UtcNow.AddDays(-i*8),Bpm=90+i*7,Title=titles[i]+(i==1?" [muzmo.ru]":""),Artist=new[]{"Полярный свет","Линия горизонта","Север","Полярный свет","Тихий океан","Север","Линия горизонта"}[i]+(i==1?" [drivemusic.me]":""),Album=i%2==0?"Свет и тень":"Моменты",Length=180+i*17,Artwork=bmp,LastPlayed=DateTime.UtcNow.AddMinutes(-i)});
            }
            state.Playlists.Add(new Playlist{Name="В дороге",Paths=state.Tracks.Take(3).Select(t=>t.Path).ToList()});state.Playlists.Add(new Playlist{Name="Вечер",Paths=state.Tracks.Skip(3).Select(t=>t.Path).ToList()});state.Tracks[0].Favorite=true;state.Tracks[1].Favorite=true;state.Tracks[4].Favorite=true;state.Tracks[4].LastPlayed=DateTime.UtcNow.AddDays(-60);RefreshPlaylists();
            current=state.Tracks[0];queue=state.Tracks.ToList();Refresh();UpdateQueue();UpdateNowPlaying();StatusText.Text="Демонстрационные данные";
            var example=Enumerable.Range(0,SpectrumMath.BandCount).Select(i=>(float)(.15+.75*Math.Abs(Math.Sin(i*.55))*Math.Exp(-i*.025))).ToArray();
            MiniSpectrum.SetFrame(example,false,(Brush)FindResource("Accent"));FocusSpectrum.SetFrame(example,false,(Brush)FindResource("Accent"));SpectrumLabel.Text="Спектр · демонстрация";
            Seek.Maximum=240;Seek.Value=84;Elapsed.Text="1:24";Duration.Text="4:00";timer.Stop();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            var originalWave=Banner.Background;
            SetWaveMotion(true);
            if(Banner.Background is not ImageBrush {RelativeTransform: ScaleTransform animatedScale}||!animatedScale.HasAnimatedProperties)
                throw new InvalidOperationException("Wave did not start");
            SetWaveMotion(false);
            if(animatedScale.HasAnimatedProperties||Banner.Background!=originalWave)
                throw new InvalidOperationException("Wave did not reset");
            File.WriteAllText(Path.Combine(dir,"motion.txt"),"Wave started and stopped");
            Capture(Path.Combine(dir,"SqMusic-5.2-main.png"));
            await CaptureLayout(Path.Combine(dir,"SqMusic-5.2-wide.png"),1672,941);
            Width=1220;Height=760;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            var stress=Enumerable.Range(0,10000).Select(i=>new Track{Title="Трек "+i,Path="demo-"+i+".mp3"}).ToList();
            TrackList.ItemsSource=stress;TrackList.ScrollIntoView(stress[8000]);
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);TrackList.UpdateLayout();
            int rows=RealizedTracks(TrackList).Count();
            if(rows<1||rows>300||TrackList.ItemContainerGenerator.ContainerFromIndex(8000)==null)throw new InvalidOperationException($"Virtualization failed: {rows}");
            File.WriteAllText(Path.Combine(dir,"performance.txt"),$"WPF rows realized: {rows} / 10000 after scroll");
            TrackList.ItemsSource=visible;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            var oldTheme=state.Theme;var oldAuto=state.AutoAccent;var oldGlass=state.GlassAmount;
            state.AutoAccent=false;state.GlassAmount=80;state.Theme="Мята";ApplyTheme();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-mint.png"));
            state.Theme="Закат";ApplyTheme();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-sunset.png"));
            state.Theme=oldTheme;state.AutoAccent=oldAuto;state.GlassAmount=oldGlass;ApplyTheme();
            loopA=24;loopB=48;UpdateRepeatButton();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-loop.png"));ClearSegment();
            state.CompactList=false;ApplyDensity();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-comfortable.png"));state.CompactList=true;ApplyDensity();
            state.CleanNames=false;Refresh();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-raw-tags.png"));state.CleanNames=true;Refresh();
            await CaptureLayout(Path.Combine(dir,"SqMusic-5.2-desktop-720.png"),1280,690);Width=1220;Height=760;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            try{using var probe=new SystemMedia(new WindowInteropHelper(this).Handle,Dispatcher,(_,_)=>{});probe.Update(current,true,true,true,false);probe.Timeline(84,240,true);await Task.Delay(150);File.WriteAllText(Path.Combine(dir,"system-media-probe.txt"),"SMTC interop initialized on Windows runner.");}catch(Exception ex){File.WriteAllText(Path.Combine(dir,"system-media-probe.txt"),"SMTC unavailable in runner session: "+ex.Message);}
            var visualDemo=new VisualizerWindow(()=>{},()=>{},()=>{},false){Owner=this};visualDemo.Show();visualDemo.Update(current,true,true);visualDemo.Frame(example,false,(Brush)FindResource("Accent"));await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(visualDemo,Path.Combine(dir,"SqMusic-5.2-ring.png"));visualDemo.SelectMode(1);visualDemo.Frame(example,false,(Brush)FindResource("Accent"));await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(visualDemo,Path.Combine(dir,"SqMusic-5.2-mirror.png"));visualDemo.Close();
            current.Genre="Инди";current.Year=2026;current.TrackNumber=1;var editDemo=new TrackEditWindow(current,false){Owner=this};editDemo.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(editDemo,Path.Combine(dir,"SqMusic-5.2-tags.png"));editDemo.Close();
            SearchBox.Text="север сияние";Refresh();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-search.png"));SearchBox.Clear();Refresh();
            SearchBox.Text="жанр:инди формат:flac";Refresh();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-field-search.png"));SearchBox.Clear();Refresh();
            var demoRule=new SmartRule(Guid.NewGuid().ToString(),"Инди в FLAC","жанр:инди",new LibraryFilter(Format:"FLAC"));state.SmartRules.Add(demoRule);
            var smartDemo=new LibraryWindow("Умные подборки","Автоматически обновляются по локальным тегам и истории.",SmartItems()){Owner=this};smartDemo.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(smartDemo,Path.Combine(dir,"SqMusic-5.2-smart.png"));smartDemo.Close();
            OpenSmart(demoRule.Id,demoRule.Name);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-smart-rule.png"));Home_Click(this,new RoutedEventArgs());
            var filterDemo=new FilterWindow(state.Tracks,new LibraryFilter(Genre:"Инди")){Owner=this};filterDemo.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(filterDemo,Path.Combine(dir,"SqMusic-5.2-filters.png"));filterDemo.Close();
            libraryFilter=new(Genre:"Инди");Refresh();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-filtered.png"));libraryFilter=new();Refresh();
            var missingDemo=new LibraryWindow("Пропавшие файлы","Не найдено: 2. Выберите трек, чтобы указать новое расположение. Демонстрационные данные.",state.Tracks.Take(2).Select(t=>new CollectionItem(t.Path,t.Title,@"D:\Музыка\"+t.Title+".mp3",t.Artwork)),true,"Найти файл"){Owner=this};
            missingDemo.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(missingDemo,Path.Combine(dir,"SqMusic-5.2-repair.png"));missingDemo.Close();
            state.WaveOnHome=true;Refresh();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-wave.png"));state.WaveOnHome=false;Refresh();
            Wave_Click(this,new RoutedEventArgs());await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-wave-list.png"));Home_Click(this,new RoutedEventArgs());
            var statsDemo=new StatsWindow((start,end,months)=>new ListeningReport(5400,Enumerable.Range(0,7).Select(i=>new ListeningTotal(ListeningStore.Day(DateTime.Today.AddDays(i-6)),300+i*180)).ToList(),[new("Ночной город",1200),new("Тихие улицы",900)],[new("Полярный свет",2100),new("Север",800)])){Owner=this};statsDemo.Title="Sq Music · статистика (демо)";statsDemo.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(statsDemo,Path.Combine(dir,"SqMusic-5.2-stats.png"));statsDemo.Close();
            var queueDemo=new QueueWindow((_,_)=>{}){Owner=this};queueDemo.Update(queue,current);queueDemo.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(queueDemo,Path.Combine(dir,"SqMusic-5.2-queue.png"));queueDemo.Close();
            All_Click(this,new RoutedEventArgs());await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-library.png"));
            Width=980;Height=620;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-compact.png"));
            Width=1220;Height=760;Home_Click(this,new RoutedEventArgs());await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            Focus_Click(this,new RoutedEventArgs());FocusSpectrum.SetFrame(example,false,(Brush)FindResource("Accent"));SpectrumLabel.Text="Спектр · демонстрация";
            await Task.Delay(250);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            Capture(Path.Combine(dir,"SqMusic-5.2-focus.png"));
            FullFocus_Click(this,new RoutedEventArgs());await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(250);Capture(Path.Combine(dir,"SqMusic-5.2-cinema.png"));FullFocus_Click(this,new RoutedEventArgs());Focus_Click(this,new RoutedEventArgs());
            Width=1280;Height=690;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-focus-720.png"));
            state.Theme="Янтарь";state.AutoAccent=false;state.AccentStrength=1;ApplyTheme();Width=980;Height=620;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-focus-small.png"));
            var work=WindowBounds.WorkArea(this);WindowState=WindowState.Maximized;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(150);
            Capture(Path.Combine(dir,"SqMusic-5.2-maximized.png"));File.WriteAllText(Path.Combine(dir,"window-bounds.txt"),$"Maximum WPF window {ActualWidth:0}x{ActualHeight:0}; monitor usable area {work.Width:0}x{work.Height:0}.");
            WindowState=WindowState.Normal;Width=1220;Height=760;state.Theme="Персик";state.AutoAccent=false;ApplyTheme();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            FocusLyrics_Click(this,new RoutedEventArgs());focusDocument=Lyrics.Parse("[00:00]Демонстрационная строка\n[00:04]Локальный текст песни\n[00:08]Синхронизируется с треком");FocusLyricsList.ItemsSource=focusDocument.Lines;FocusLyricsStatus.Text="Синхронный текст · демонстрация";FocusLyricsList.SelectedIndex=1;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-lyrics.png"));FocusLyrics_Click(this,new RoutedEventArgs());
            var appearance=new SettingsWindow(state,()=>{}){Owner=this};appearance.Show();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(appearance,Path.Combine(dir,"SqMusic-5.2-themes.png"));appearance.Tabs.SelectedIndex=1;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(appearance,Path.Combine(dir,"SqMusic-5.2-folders.png"));appearance.Tabs.SelectedIndex=3;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(appearance,Path.Combine(dir,"SqMusic-5.2-system.png"));appearance.Tabs.SelectedIndex=2;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(appearance,Path.Combine(dir,"SqMusic-5.2-devices.png"));appearance.Close();
            var audioDemo=new EqualizerWindow(Equalizer.UpgradeGains([4,3,2,0,-2,-1,1,3,4,3]),3,true,2,(_,_,_,_)=>{}){Owner=this};audioDemo.Show();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(audioDemo,Path.Combine(dir,"SqMusic-5.2-audio.png"));audioDemo.Close();
            Focus_Click(this,new RoutedEventArgs());state.LightTheme=true;ApplyTheme();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-light.png"));
            ResetViews();groupArtist=current.ArtistLabel;SectionTitle.Text=groupArtist;Refresh();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-artist-page.png"));
            All_Click(this,new RoutedEventArgs());
            var cards=new CollectionWindow("Альбомы",CollectionWindow.BuildItems(state.Tracks,false)){Owner=this};cards.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(cards,Path.Combine(dir,"SqMusic-5.2-albums.png"));cards.Close();var artists=new CollectionWindow("Исполнители",CollectionWindow.BuildItems(state.Tracks,true)){Owner=this};artists.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(artists,Path.Combine(dir,"SqMusic-5.2-artists.png"));artists.Close();
            Mini_Click(this,new RoutedEventArgs());await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-mini.png"));state.LightTheme=false;ApplyTheme();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-5.2-mini-dark.png"));
            Close();
        }
        catch(Exception e){File.WriteAllText(Path.Combine(dir,"preview-error.txt"),e.ToString());Close();}
    }
    private void UpdateResponsiveLayout(double? layoutWidth=null,double? layoutHeight=null)
    {
        if(!ready)return;
        double width=layoutWidth??ActualWidth,height=layoutHeight??ActualHeight;
        bool wide=width>=1450&&height>=800;
        Resources["RowFont"]=wide?18d:15d;Resources["RowSubFont"]=wide?16d:13d;
        Resources["TrackCover"]=state.CompactList?(wide?50d:40d):(wide?58d:50d);
        BrandLabel.FontSize=wide?26:21;NowPlaying.FontSize=wide?20:15;BarArtist.FontSize=wide?15:12;
        HeroTitle.FontSize=wide?23:18;HeroArtist.FontSize=wide?17:14;
        ListCaption.FontSize=wide?26:20;CountText.FontSize=wide?18:14;
        SearchBox.FontSize=SearchHint.FontSize=wide?17:14;
        bool show=!rightHidden&&width>=1030&&height>=650;
        var previous=RightPanel.Visibility;
        RightPanel.Visibility=show?(focusMode?Visibility.Hidden:Visibility.Visible):Visibility.Collapsed;
        double left=Math.Clamp(width*.16,175,275),right=Math.Clamp(width*.234,247,400);
        BrandWidth.Width=LeftColumn.Width=new GridLength(left);RailTint.Width=left+2;
        RightColumn.Width=new GridLength(show?right:0);
        Banner.Height=Math.Clamp(Math.Min(height*.234,(width-left-(show?right:0)-40)*.238),118,244);
        Banner.Padding=new Thickness(width<1100?16:30,4,12,4);
        SectionTitle.FontSize=Math.Clamp(Banner.Height*.218,25,48);
        HeroBox.Height=Math.Clamp(Math.Min(right-36,height-425),160,364);
        MainPlayerBar.Padding=new Thickness(16,height>825?18:8,16,height>825?18:8);
        PlayButton.Height=PlayButton.Width=height>825?62:46;
        foreach(var item in new[]{HomeNav,AllNav,FavNav,ArtistNav,AlbumNav,HistoryNav,WaveNav,SmartNav})item.FontSize=width>1450?16:14;
        bool shortWindow=height<650;
        FocusTitle.FontSize=shortWindow?28:36;FocusTitle.MaxHeight=shortWindow?72:94;
        FocusSpectrum.Height=shortWindow?60:83;FocusLyricsList.Height=shortWindow?84:height>=800?176:114;
        if(previous!=RightPanel.Visibility)UpdateSpectrumActivity();
    }
    private void ToggleRight_Click(object s,RoutedEventArgs e)
    {
        if(ActualWidth<1030||ActualHeight<650){if(!focusMode)Focus_Click(s,e);return;}
        rightHidden=!rightHidden;UpdateResponsiveLayout();UpdateSpectrumActivity();
    }
    private void Spotlight_Click(object s,RoutedEventArgs e)
    {
        if(state.WaveOnHome){Wave_Click(s,e);return;}
        if(spotlightTrack==null){Add_Click(s,e);return;}
        PrepareQueue(visible,spotlightTrack);Start(spotlightTrack);
    }
    private void PlaylistName_KeyDown(object s,KeyEventArgs e)
    {
        if(e.Key==Key.Enter){CreatePlaylist_Click(s,e);e.Handled=true;}
        else if(e.Key==Key.Escape){PlaylistName.Clear();PlaylistName.Visibility=Visibility.Collapsed;e.Handled=true;}
    }
    private async Task CaptureLayout(string path,int width,int height)
    {
        // Render at the requested logical size even on a small Windows runner.
        var frame=new Grid{Width=width,Height=height,Background=Background};
        var host=new Viewbox{Stretch=Stretch.Uniform,Child=frame};
        Content=null;frame.Children.Add(RootLayout);Content=host;
        try
        {
            UpdateResponsiveLayout(width,height);
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);UpdateLayout();
            var target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            target.Render(frame);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(target));
            using var stream=File.Create(path);encoder.Save(stream);
        }
        finally
        {
            frame.Children.Remove(RootLayout);Content=RootLayout;UpdateResponsiveLayout();UpdateLayout();
        }
    }
    private void Capture(string path)
    {
        CaptureWindow(this,path);
    }
    private static void CaptureWindow(Window window,string path)
    {
        window.UpdateLayout();var target=new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
        target.Render(window);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(target));using var fs=File.Create(path);encoder.Save(fs);
    }
    private async Task LoadMetadata(List<Track> tracks)
    {
        await metadataGate.WaitAsync();
        try
        {
            if(closing)return;
            bool dirty=false;int changedSinceRefresh=0;
            foreach(var chunk in tracks.Chunk(48))
            {
                if(closing)break;
                // Capture mutable fields on the UI thread; all filesystem probes run on a worker.
                var batch=chunk.Select(t=>(Track:t,Path:t.Path,Stamp:t.MetadataStamp,Length:t.Length,Schema:t.MetadataSchema)).ToArray();
                var results=await Task.Run(()=>batch.Select(entry=>
                {
                    long stamp=0L;TrackMetadata? info=null;
                    try
                    {
                        if(LibraryTools.IsLocal(entry.Path)&&File.Exists(entry.Path))
                        {
                            stamp=File.GetLastWriteTimeUtc(entry.Path).Ticks;
                            if(stamp!=entry.Stamp||entry.Length<=0||entry.Schema<1)info=Metadata.Read(entry.Path,false);
                        }
                    }catch{}
                    return (entry.Track,entry.Path,OldStamp:entry.Stamp,Stamp:stamp,Info:info);
                }).ToArray());
                if(closing)break;
                bool currentChanged=false;
                foreach(var result in results)
                {
                    var t=result.Track;if(result.Info==null||t.Path!=result.Path||t.MetadataStamp!=result.OldStamp)continue;
                    if(!t.CustomMetadata){t.Title=result.Info.Title;t.Artist=result.Info.Artist;t.Album=result.Info.Album;t.Genre=result.Info.Genre;t.Year=result.Info.Year;t.TrackNumber=result.Info.TrackNumber;}
                    else if(t.MetadataSchema<1){t.Genre=result.Info.Genre;t.Year=result.Info.Year;t.TrackNumber=result.Info.TrackNumber;}
                    t.Length=result.Info.Length;t.MetadataStamp=result.Stamp;t.MetadataSchema=1;
                    if(result.Stamp!=result.OldStamp&&t.ArtworkLoaded){artCache.Forget(t);if(t==current){detailRequest++;detailedArtTrack=null;detailedArt=null;}}
                    dirty=true;changedSinceRefresh++;currentChanged|=t==current;
                }
                if(currentChanged)UpdateNowPlaying();
                if(changedSinceRefresh>=192){Refresh();changedSinceRefresh=0;ScheduleArtwork();}
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Background);
            }
            if(!closing&&dirty){if(changedSinceRefresh>0)Refresh();UpdateQueue();ScheduleArtwork();Save();}
        }
        catch(Exception ex){if(!closing)StatusText.Text="Чтение медиатеки: "+ex.Message;}
        finally{metadataGate.Release();}
    }
    private bool MainVisualVisible=>IsVisible&&WindowState!=WindowState.Minimized;
    private void ScheduleArtwork()
    {
        if(!ready||closing||previewDir!=null||!MainVisualVisible)return;
        if(artBusy){artPending=true;return;}
        if(!artTimer.IsEnabled)artTimer.Start();
    }
    private static IEnumerable<Track> RealizedTracks(DependencyObject root)
    {
        if(root is ListBoxItem row&&row.Content is Track t){yield return t;yield break;}
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var item in RealizedTracks(VisualTreeHelper.GetChild(root,i)))yield return item;
    }
    private async Task LoadVisibleArtwork()
    {
        if(closing||previewDir!=null||!MainVisualVisible||artBusy)return;
        artBusy=true;artPending=false;
        try
        {
            var candidates=new List<Track>();
            if(current!=null)candidates.Add(current);
            if(!mini&&!focusMode)
            {
                if(Spotlight.Visibility==Visibility.Visible&&spotlightTrack!=null)candidates.Add(spotlightTrack);
                candidates.AddRange(RealizedTracks(TrackList));
                candidates.AddRange(state.Playlists.Take(4).Select(p=>p.FirstTrack).OfType<Track>());
                if(RightPanel.Visibility==Visibility.Visible)candidates.AddRange(RealizedTracks(QueueList));
            }
            var prioritized=candidates.Distinct().Take(ArtworkLimit).ToArray();
            foreach(var t in prioritized)if(t.ArtworkLoaded)artCache.Touch(t);
            var missing=prioritized.Where(t=>!t.ArtworkLoaded).ToArray();
            int epoch=artEpoch,pixels=ArtworkPixels;
            var batch=missing.Take(8).Select(t=>(Track:t,Path:t.Path,Cover:t.CustomCover,Stamp:t.MetadataStamp)).ToArray();
            if(batch.Length==0)return;
            var results=await Task.Run(()=>batch.Select(entry=>
            {
                BitmapSource? art=null;
                try{if(LibraryTools.IsLocal(entry.Path))art=string.IsNullOrWhiteSpace(entry.Cover)?Metadata.Read(entry.Path,true,pixels).Artwork:Metadata.ReadCover(entry.Cover,pixels);}catch{}
                return (entry.Track,entry.Path,entry.Cover,entry.Stamp,Art:art);
            }).ToArray());
            if(closing)return;
            if(!MainVisualVisible)return;
            if(epoch!=artEpoch||pixels!=ArtworkPixels){artPending=true;return;}
            bool nowChanged=false;
            foreach(var r in results)
            {
                if(r.Track.Path!=r.Path||r.Track.CustomCover!=r.Cover||r.Track.MetadataStamp!=r.Stamp){artPending=true;continue;}
                artCache.Remember(r.Track,r.Art,ArtworkLimit);nowChanged|=r.Track==current;
                if(r.Track==spotlightTrack)SpotlightArt.Source=r.Art;
            }
            if(nowChanged)UpdateNowPlaying();
            if(missing.Length>batch.Length)artPending=true;
        }
        finally
        {
            artBusy=false;if(artPending)ScheduleArtwork();
        }
    }
    private async Task LoadDetailedArt(Track t)
    {
        if(previewDir!=null||state.Economy||current!=t||!MainVisualVisible||mini||(!focusMode&&RightPanel.Visibility!=Visibility.Visible)||!LibraryTools.IsLocal(t.Path))return;
        int request=++detailRequest;detailedArtTrack=t;detailedArt=null;
        try
        {
            string path=t.Path,cover=t.CustomCover;var art=await Task.Run(()=>string.IsNullOrWhiteSpace(cover)?Metadata.Read(path,true,640).Artwork:Metadata.ReadCover(cover,640));
            if(closing||request!=detailRequest||t!=current||t.Path!=path||state.Economy)return;
            detailedArt=art;HeroArt.Source=FocusArt.Source=art??t.Artwork;
        }catch{}
    }
    private Task EnsureCurrentArtwork(Track t)
    {
        ScheduleArtwork();return Task.CompletedTask;
    }
    private async Task ScanFolders()
    {
        if(scanning||closing||state.MusicFolders.Count==0)return;
        scanning=true;
        try{var roots=state.MusicFolders.ToArray();bool recursive=state.IncludeSubfolders;var files=await Task.Run(()=>LibraryTools.Scan(roots,recursive));if(!closing)await ImportAsync(files);}
        finally{scanning=false;}
    }
    private void ConfigureTray()
    {
        if(previewDir!=null)return;
        if(state.TrayOnClose&&tray==null)
            tray=new TrayService(()=>{Show();WindowState=WindowState.Normal;Activate();},()=>Navigate(-1),()=>PlayPause_Click(this,new RoutedEventArgs()),()=>Navigate(1),()=>{exitRequested=true;Close();});
        else if(!state.TrayOnClose&&tray!=null){tray.Dispose();tray=null;}
        tray?.Update(current?.TitleLabel,playing);
    }
    private void ConfigureSystemMedia()
    {
        if(previewDir!=null)return;
        if(!state.SystemControls){systemMedia?.Dispose();systemMedia=null;return;}
        if(systemMedia==null&&hotkeySource!=null)
        {
            try{systemMedia=new SystemMedia(hotkeySource.Handle,Dispatcher,SystemCommand);}
            catch(Exception){StatusText.Text="Системная панель Windows недоступна · плеер работает локально";}
        }
        UpdateSystemMedia();
    }
    private void SystemCommand(string command,double position)
    {
        if(closing||tagWriteLock)return;
        switch(command){case "play":if(!playing)PlayPause_Click(this,new RoutedEventArgs());break;case "pause":if(playing)PlayPause_Click(this,new RoutedEventArgs());break;case "stop":StopAndRelease();break;case "next":Navigate(1);break;case "previous":Navigate(-1);break;case "seek":ApplySeek(position);break;}
    }
    private void UpdateSystemMedia()
    {
        if(systemMedia==null)return;int i=current==null?-1:queue.IndexOf(current);
        systemMedia.Update(current,playing,output!=null,i+1<queue.Count,i>0);
        systemMedia.Timeline(PositionSeconds(),TotalSeconds(),true);
    }
    private void StopAndRelease()
    {
        resumePosition=PositionSeconds();StopPlayback();UpdateTime();SavePlayback();StatusText.Text="Воспроизведение остановлено";
    }
    private void Stop_Click(object s,RoutedEventArgs e)=>StopAndRelease();
    private static int OutputDevice(string name)
    {
        if(string.IsNullOrEmpty(name))return -1;
        try{for(int i=0;i<WaveOut.DeviceCount;i++)if(WaveOut.GetCapabilities(i).ProductName==name)return i;}catch{}return -1;
    }
    private void SavePlayback()
    {
        state.CurrentPath=current?.Path;state.Queue=queue.Select(t=>t.Path).ToList();
        state.CurrentPosition=reader!=null?PositionSeconds():resumePosition;
        state.Shuffle=shuffle;state.Repeat=repeatMode==RepeatMode.One;state.RepeatMode=(int)repeatMode;Save();
    }
    private void ApplyTheme()
    {
        ThemeService.Apply(state.Theme,current?.Artwork,state.AutoAccent,state.LightTheme,state.AccentStrength,state.Economy?0:state.GlassAmount);
        MiniSpectrum.Mode=FocusSpectrum.Mode=state.SpectrumStyle;
        ShuffleButton.Foreground=shuffle?(Brush)FindResource("Accent"):(Brush)FindResource("Ink");
        UpdateRepeatButton();
        if(ready){UpdateNavColors();FilterButton.Foreground=(Brush)FindResource(libraryFilter.Active?"Accent":"Ink");UpdateMiniFavorite();}
    }
    private async void Appearance_Click(object s,RoutedEventArgs e)
    {
        if(settingsWindow!=null){settingsWindow.Activate();return;}
        string oldDevice=state.DeviceName,oldWasapi=state.WasapiDeviceId;int oldLatency=state.AudioLatency;bool oldEngine=state.UseWasapi;double oldSpeed=state.Speed;
        var dialog=new SettingsWindow(state,()=>OpenEq_Click(this,new RoutedEventArgs()),current?.Artwork){Owner=this};settingsWindow=dialog;
        bool accepted=dialog.ShowDialog()==true;settingsWindow=null;
        if(!accepted)return;
        if(state.Tracks.Any(t=>t.CleanDisplay!=state.CleanNames)&&(groupAlbum!=null||groupArtist!=null))All_Click(this,new RoutedEventArgs());
        ApplyDensity();CancelPending();ApplyTheme();UpdateNowPlaying();UpdateQueue();ConfigureSystemMedia();ApplyHotkeys();ConfigureTray();scanTimer.Interval=TimeSpan.FromMinutes(state.ScanMinutes);UpdateSpectrumActivity();if(mini){Topmost=state.MiniTopmost;Opacity=state.MiniGlass&&!state.Economy?Math.Clamp(state.MiniOpacity,80,100)/100d:1;UpdateMiniPin();}if(outputControl!=null)outputControl.Balance=state.Balance;if(fadingControl!=null)fadingControl.Balance=state.Balance;Save();
        if(state.AnalyzeBpm&&current!=null&&!state.Economy)_=AnalyzeTempo(current,false);
        artEpoch++;
        if(state.Economy)
        {
            detailRequest++;detailedArt=null;detailedArtTrack=null;HeroArt.Source=FocusArt.Source=current?.Artwork;
            if(current!=null)artCache.Touch(current);artCache.Trim(ArtworkLimit);
        }
        Refresh();UpdateQueue();ScheduleArtwork();
        if((oldDevice!=state.DeviceName||oldWasapi!=state.WasapiDeviceId||oldEngine!=state.UseWasapi||oldSpeed!=state.Speed||oldLatency!=state.AudioLatency)&&output!=null&&current!=null)
        {
            var t=current;var position=PositionSeconds();bool wasPlaying=playing;Start(t,record:false,startAt:position);if(!wasPlaying&&playing)PlayPause_Click(this,new RoutedEventArgs());
        }
        if(state.AutoScan)await ScanFolders();
    }
    private void Lyrics_Click(object s,RoutedEventArgs e)
    {
        if(lyricsWindow!=null){lyricsWindow.Activate();return;}
        lyricsWindow=new LyricsWindow((track,path)=>{track.LyricsPath=path;Save();LoadFocusLyrics();},ApplySeek){Owner=this};
        lyricsWindow.ShowTrack(current);lyricsWindow.UpdatePosition(PositionSeconds());
        lyricsWindow.Closed+=(_,_)=>lyricsWindow=null;lyricsWindow.Show();
    }
    private bool MotionAllowed=>ready&&MainVisualVisible&&!closing&&previewDir==null&&state.Animations&&!state.Economy&&SystemParameters.ClientAreaAnimation;
    private object? lastHover;
    private void HoverButton(object sender,MouseEventArgs e)
    {
        if(ReferenceEquals(lastHover,e.OriginalSource))return;
        lastHover=e.OriginalSource;
        if(!MotionAllowed||lastHover is not Visual v)return;
        for(DependencyObject? node=v;node!=null;node=VisualTreeHelper.GetParent(node))
        {
            if(node is not Button button)continue;
            if(button.IsEnabled&&!button.HasAnimatedProperties)
                button.BeginAnimation(OpacityProperty,new DoubleAnimation(.68,1,TimeSpan.FromMilliseconds(155)){FillBehavior=FillBehavior.Stop});
            break;
        }
    }
    private Brush? stillWave;
    private void UpdateBannerMotion()
    {
        CoverHalo.Visibility=state.Economy||current==null?Visibility.Hidden:Visibility.Visible;
        SetWaveMotion(MotionAllowed&&playing&&!mini&&!focusMode&&Banner.IsVisible);
    }
    private void SetWaveMotion(bool run)
    {
        if(!run)
        {
            if(stillWave!=null)
            {
                if(Banner.Background is ImageBrush {RelativeTransform: ScaleTransform scale})
                {
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                }
                Banner.Background=stillWave;stillWave=null;
            }
            return;
        }
        if(stillWave!=null||Banner.Background is not ImageBrush image)return;
        stillWave=image;
        var wave=image.Clone();
        var zoom=new ScaleTransform(1,1,.75,.5);
        var drift=new DoubleAnimation(1,1.065,TimeSpan.FromSeconds(7)){
            AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
        Timeline.SetDesiredFrameRate(drift,20);
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty,drift);
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty,drift);
        wave.RelativeTransform=zoom;
        Banner.Background=wave;
    }
    private ImageSource? backdropSource;
    private Brush? backdropBrush;
    private void UpdateBackdrop()
    {
        var source=(mini||focusMode)&&MainVisualVisible&&!state.Economy?BarArt.Source:null;
        if(source!=backdropSource)
        {
            backdropSource=source;
            backdropBrush=null;
            if(source!=null)
            {
                // A tiny blurred palette is reused across resizes and lyric changes.
                const int size=24;
                var visual=new DrawingVisual();
                using(var dc=visual.RenderOpen())dc.DrawImage(source,new Rect(0,0,size,size));
                var small=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
                small.Render(visual);
                var pixels=new byte[size*size*4];
                small.CopyPixels(pixels,size*4,0);
                var result=new byte[pixels.Length];
                for(int y=0;y<size;y++)
                for(int x=0;x<size;x++)
                for(int c=0;c<4;c++)
                {
                    int sum=0;
                    for(int j=-3;j<=3;j++)
                    for(int i=-3;i<=3;i++)
                        sum+=pixels[(Math.Clamp(y+j,0,size-1)*size+Math.Clamp(x+i,0,size-1))*4+c];
                    result[(y*size+x)*4+c]=(byte)(sum/49);
                }
                var blurred=BitmapSource.Create(size,size,96,96,PixelFormats.Pbgra32,null,result,size*4);
                backdropBrush=new ImageBrush(blurred){Stretch=Stretch.Fill};
                backdropBrush.Freeze();
            }
        }
        FocusBackdrop.Background=focusMode&&!mini?backdropBrush:null;
        MiniBackdrop.Background=mini?backdropBrush:null;
        FocusBackdrop.Opacity=state.LightTheme ? .20 : .39;
    }
    private void UpdateSpectrumActivity()
    {
        UpdateBannerMotion();
        UpdateBackdrop();
        if(ready&&!MainVisualVisible&&previewDir==null)
        {
            if(current!=null)artCache.Touch(current);
            artCache.Trim(state.Economy?12:48);
            detailRequest++;detailedArt=null;detailedArtTrack=null;
            HeroArt.Source=FocusArt.Source=current?.Artwork;
        }
        bool onScreen=MainVisualVisible&&!mini&&(focusMode?!focusLyrics:RightPanel.Visibility==Visibility.Visible);
        bool active=ready&&state.Visualizer&&playing&&spectrumTap!=null&&(onScreen||visualizerWindow?.IsVisible==true);
        var interval=TimeSpan.FromMilliseconds(playing?350:1000);if(timer.Interval!=interval)timer.Interval=interval;
        if(MainVisualVisible){ScheduleArtwork();if(current!=null&&current!=detailedArtTrack&&!state.Economy)_=LoadDetailedArt(current);}
        visualizerWindow?.Update(current,playing,state.Visualizer);UpdateSystemMedia();
        spectrumTimer.Interval=TimeSpan.FromMilliseconds(state.Economy?100:50);
        if(spectrumTap!=null)spectrumTap.Enabled=active;
        if(active){if(!spectrumTimer.IsEnabled)spectrumTimer.Start();}
        else
        {
            spectrumTimer.Stop();
            if(previewDir==null){var brush=(Brush)FindResource("Accent");MiniSpectrum.SetFrame(emptySpectrum,false,brush);FocusSpectrum.SetFrame(emptySpectrum,false,brush);}
        }
        MiniSpectrum.Mode=FocusSpectrum.Mode=state.SpectrumStyle;
        MiniSpectrum.Visibility=state.Visualizer?Visibility.Visible:Visibility.Collapsed;
        FocusSpectrum.Visibility=state.Visualizer?Visibility.Visible:Visibility.Collapsed;
        SpectrumLabel.Text=!state.Visualizer?"Визуализатор отключён":playing?"Спектр звука · локальные файлы":"Пауза · спектр звука";
    }
    private void RenderSpectrum()
    {
        if(spectrumTap==null||!playing||!state.Visualizer){UpdateSpectrumActivity();return;}
        var values=spectrumTap.Snapshot();var brush=(Brush)FindResource("Accent");
        if(visualizerWindow?.IsVisible==true)visualizerWindow.Frame(values,state.Animations,brush);
        else if(focusMode)FocusSpectrum.SetFrame(values,state.Animations,brush);
        else MiniSpectrum.SetFrame(values,state.Animations,brush);
    }
    private void UpdateNowPlaying()
    {
        bool changed=!ReferenceEquals(current,lastShownTrack)||!ReferenceEquals(current?.Artwork,lastArtwork);
        if(lastShownTrack!=null&&lastShownTrack!=current)lastShownTrack.IsCurrent=false;
        if(current!=null)current.IsCurrent=true;
        BarArtist.Text=current?.ArtistLabel??"Твоя медиатека";
        FocusMeta.Text=current==null?"":string.Join("  ·  ",new[]{current.AlbumLabel,current.SourceLabel,current.Year>0?current.Year.ToString():"",current.LengthLabel}.Where(x=>!string.IsNullOrWhiteSpace(x)&&x!="—"));
        NowPlaying.Text=current?.TitleLabel??"Ничего не играет";MiniArtist.Text=current?.ArtistLabel??"Добавьте музыку";UpdateMiniFavorite();
        HeroTitle.Text=FocusTitle.Text=current?.TitleLabel??"Выбери музыку";
        HeroArtist.Text=FocusArtist.Text=current==null?"Твоя медиатека":current.ArtistLabel+(current.Bpm>0?$" · ≈ {current.Bpm:0} BPM":"");
        BarArt.Source=current?.Artwork;HeroArt.Source=FocusArt.Source=!state.Economy&&current==detailedArtTrack?detailedArt??current?.Artwork:current?.Artwork;
        if(current!=null&&current!=detailedArtTrack&&!state.Economy)_=LoadDetailedArt(current);
        if(changed)
        {
            lastShownTrack=current;lastArtwork=current?.Artwork;
            if(state.AutoAccent)ApplyTheme();
            if(MotionAllowed)
            {
                foreach(var image in new[]{HeroArt,FocusArt,BarArt})image.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(Math.Clamp(state.AnimationMs,100,320)+40)));
            }
        }
        lyricsWindow?.ShowTrack(current);if(focusLyrics)LoadFocusLyrics();
        tray?.Update(current?.TitleLabel,playing);

        UpdateSpectrumActivity();
    }
    private void UpdateQueue()
    {
        int idx=current==null?-1:queue.IndexOf(current);
        var upcoming=queue.Skip(idx+1).Take(100).ToList();QueueList.ItemsSource=upcoming;QueueCaption.Text=$"Далее · {Math.Max(0,queue.Count-idx-1)}";QueueList.ToolTip=queue.Count-idx-1>100?"Первые 100 треков; полная очередь доступна через «Открыть»":null;
        queueWindow?.Update(queue,current);UpdateSystemMedia();ScheduleArtwork();
    }
    private void PrepareQueue(IEnumerable<Track> tracks,Track selected)
    {
        CancelPending();queue=tracks.Distinct().ToList();if(!queue.Contains(selected))queue.Add(selected);
        if(shuffle){queue.Remove(selected);queue.Insert(0,selected);PlaybackTools.ShuffleUpcoming(queue,selected);}
    }
    private void Queue_Click(object s,RoutedEventArgs e)
    {
        if(queueWindow!=null){queueWindow.Activate();return;}
        queueWindow=new QueueWindow(QueueAction){Owner=this};queueWindow.Update(queue,current);queueWindow.Closed+=(_,_)=>queueWindow=null;queueWindow.Show();
    }
    private void QueueAction(Track? selected,string action)
    {
        if(action=="play"&&selected!=null){Start(selected);return;}
        if(action=="save"){if(queue.Count>0)SavePlaylistFrom("Очередь",queue.Select(t=>t.Path));return;}
        CancelPending();
        switch(action)
        {
            case "up":if(selected!=null)PlaybackTools.Move(queue,current,selected,-1);break;
            case "down":if(selected!=null)PlaybackTools.Move(queue,current,selected,1);break;
            case "remove":if(selected!=null&&selected!=current)queue.Remove(selected);break;
            case "clear":if(MessageBox.Show("Убрать следующие треки из очереди?","Sq Music",MessageBoxButton.YesNo)==MessageBoxResult.Yes)PlaybackTools.ClearUpcoming(queue,current);break;
        }
        UpdateQueue();SavePlayback();
    }
    private List<Track> SelectedTracks()=>TrackList.SelectedItems.Cast<Track>().ToList();
    private void PlayNext_Click(object s,RoutedEventArgs e)
    {
        var selected=SelectedTracks();if(selected.Count==0)return;CancelPending();PlaybackTools.InsertNext(queue,current,selected);UpdateQueue();SavePlayback();StatusText.Text="Добавлено следующим";
    }
    private void AddQueue_Click(object s,RoutedEventArgs e)
    {
        var selected=SelectedTracks();if(selected.Count==0)return;CancelPending();PlaybackTools.Append(queue,current,selected);UpdateQueue();SavePlayback();StatusText.Text="Добавлено в очередь";
    }
    private void Sleep_Click(object s,RoutedEventArgs e)
    {
        var menu=new ContextMenu();
        foreach(int minutes in new[]{15,30,45,60,90})
        {
            var item=new MenuItem{Header=$"{minutes} мин."};item.Click+=(_,_)=>{sleepUntil=DateTimeOffset.UtcNow.AddMinutes(minutes);UpdateSleep();StatusText.Text=$"Пауза через {minutes} мин.";};menu.Items.Add(item);
        }
        var cancel=new MenuItem{Header="Отключить",IsEnabled=sleepUntil!=null};cancel.Click+=(_,_)=>{sleepUntil=null;UpdateSleep();};menu.Items.Add(cancel);menu.IsOpen=true;
    }
    private void UpdateSleep()
    {
        if(sleepUntil is { } time)
        {
            var left=time-DateTimeOffset.UtcNow;
            if(left<=TimeSpan.Zero){sleepUntil=null;if(playing)PlayPause_Click(this,new RoutedEventArgs());StatusText.Text="Таймер сна завершён";}
            else {SleepButton.ToolTip=$"Таймер сна: {Math.Ceiling(left.TotalMinutes)} мин.";SleepButton.Foreground=(Brush)FindResource("Accent");return;}
        }
        SleepButton.ToolTip="Таймер сна";SleepButton.Foreground=(Brush)FindResource("Ink");
    }
    private sealed record PageState(bool Home,bool Fav,bool History,string? Smart,string? Artist,string? Album,Playlist? List,List<Track>? Wave,string? WaveName,string Title,string Query,LibraryFilter Filter);
    private readonly Stack<PageState> previousPages=new(),nextPages=new();
    private PageState Page()=>new(homeView,favoritesOnly,historyView,smartView,groupArtist,groupAlbum,activePlaylist,waveTracks,recommendationTitle,SectionTitle.Text,SearchBox.Text,libraryFilter);
    private void NavigatePage(Stack<PageState> from,Stack<PageState> to)
    {
        if(from.Count==0)return;
        if(focusMode)Focus_Click(this,new RoutedEventArgs());
        to.Push(Page());var page=from.Pop();
        homeView=page.Home;favoritesOnly=page.Fav;historyView=page.History;smartView=page.Smart;groupArtist=page.Artist;groupAlbum=page.Album;
        activePlaylist=page.List!=null&&state.Playlists.Contains(page.List)?page.List:null;
        waveTracks=page.Wave;recommendationTitle=page.WaveName;SectionTitle.Text=page.Title;SearchBox.Text=page.Query;libraryFilter=page.Filter;
        changingPlaylists=true;PlaylistList.SelectedItem=activePlaylist;changingPlaylists=false;Refresh();
    }
    private void Back_Click(object s,RoutedEventArgs e)=>NavigatePage(previousPages,nextPages);
    private void Forward_Click(object s,RoutedEventArgs e)=>NavigatePage(nextPages,previousPages);
    private void AddMenu_Click(object s,RoutedEventArgs e)
    {
        var menu=new ContextMenu{PlacementTarget=(Button)s};
        void Add(string name,RoutedEventHandler handler){var item=new MenuItem{Header=name};item.Click+=handler;menu.Items.Add(item);}
        Add("Добавить файлы",Add_Click);Add("Добавить папку",Folder_Click);Add("Импорт плейлиста",ImportPlaylist_Click);menu.IsOpen=true;
    }
    private void RandomPlay_Click(object s,RoutedEventArgs e)
    {
        if(visible.Count==0)return;
        if(!shuffle)Shuffle_Click(s,e);
        var t=visible[Random.Shared.Next(visible.Count)];PrepareQueue(visible,t);Start(t);
    }
    private void RowFavorite_Click(object s,RoutedEventArgs e)
    {
        if(((Button)s).DataContext is Track t){t.Favorite=!t.Favorite;Save();UpdateMiniFavorite();Refresh();}e.Handled=true;
    }
    private void RowMenu_Click(object s,RoutedEventArgs e)
    {
        var button=(Button)s;if(button.DataContext is not Track track)return;
        if(!TrackList.SelectedItems.Contains(track)){TrackList.UnselectAll();TrackList.SelectedItem=track;}
        var menu=TrackList.ContextMenu;menu.PlacementTarget=button;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;e.Handled=true;
    }
    private void ResetViews()
    {if(previousPages.Count>=64){var recent=previousPages.Take(48).Reverse().ToArray();previousPages.Clear();foreach(var page in recent)previousPages.Push(page);}previousPages.Push(Page());nextPages.Clear();changingPlaylists=true;PlaylistList.SelectedItem=null;changingPlaylists=false;homeView=false;historyView=false;smartView=null;waveTracks=null;recommendationTitle=null;groupArtist=null;groupAlbum=null;activePlaylist=null;favoritesOnly=false;libraryFilter=new();if(MotionAllowed)MainSurface.BeginAnimation(OpacityProperty,new DoubleAnimation(.78,1,TimeSpan.FromMilliseconds(Math.Max(80,Math.Clamp(state.AnimationMs,100,320)-40))));}
    private void Home_Click(object s,RoutedEventArgs e){ResetViews();homeView=true;SectionTitle.Text="Главная";Refresh();}
    private void Artists_Click(object s,RoutedEventArgs e)=>OpenCollection(true);
    private void Albums_Click(object s,RoutedEventArgs e)=>OpenCollection(false);
    private void OpenCollection(bool byArtist)
    {
        var groups=CollectionWindow.BuildItems(state.Tracks,byArtist);
        if(groups.Count==0){StatusText.Text="Сначала добавь музыку.";return;}
        var picker=new CollectionWindow(byArtist?"Исполнители":"Альбомы",groups){Owner=this};
        if(picker.ShowDialog()==true&&picker.Selected is CollectionItem item)
        {
            ResetViews();if(byArtist)groupArtist=item.Key;else groupAlbum=item.Key;
            SearchBox.Clear();SectionTitle.Text=item.Name;Refresh();
        }
    }
    private void History_Click(object s,RoutedEventArgs e){ResetViews();historyView=true;SearchBox.Clear();SectionTitle.Text="История";Refresh();}
    private void HistoryLog_Click(object s,RoutedEventArgs e)
    {
        var tracks=state.Tracks.GroupBy(t=>t.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
        var items=state.History.Where(h=>tracks.ContainsKey(h.Path)).Select(h=>new CollectionItem(h.Path,tracks[h.Path].TitleLabel,h.PlayedAt.ToLocalTime().ToString("dd.MM.yyyy  HH:mm")+" · "+tracks[h.Path].ArtistLabel,tracks[h.Path].Artwork)).ToList();
        var picker=new CollectionWindow("Журнал прослушиваний",items){Owner=this};
        if(picker.ShowDialog()==true&&picker.Selected is CollectionItem item&&tracks.TryGetValue(item.Key,out var track)){queue=[track];Start(track);}
    }
    private void HistoryClear_Click(object s,RoutedEventArgs e)
    {
        if(MessageBox.Show("Очистить историю запусков? Музыка, плейлисты и статистика времени останутся.","Sq Music",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
        {
            state.History.Clear();foreach(var track in state.Tracks){track.LastPlayed=default;track.PlayCount=0;}Save();Refresh();
        }
    }
    private void RecordPlayback(Track track)
    {
        if(recordedGeneration==generation)return;
        recordedGeneration=generation;track.LastPlayed=DateTime.UtcNow;track.PlayCount++;
        state.History.Insert(0,new HistoryEntry(track.Path,track.LastPlayed));
        if(state.History.Count>500)state.History.RemoveRange(500,state.History.Count-500);
        Save();if(homeView||historyView||smartView!=null||libraryFilter.Active)Refresh();
    }
    private void Minimize_Click(object s,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    private void Maximize_Click(object s,RoutedEventArgs e){if(!mini)WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
    private void Close_Click(object s,RoutedEventArgs e)=>Close();
    private void CoverFocus_Click(object s,MouseButtonEventArgs e)=>Focus_Click(s,e);
    private void ClearSearch_Click(object s,RoutedEventArgs e){SearchBox.Clear();SearchBox.Focus();Refresh();}
    private void Focus_Click(object s,RoutedEventArgs e)
    {
        focusMode=!focusMode;FocusPanel.Visibility=focusMode?Visibility.Visible:Visibility.Collapsed;SearchHost.Visibility=focusMode?Visibility.Hidden:Visibility.Visible;
        Sidebar.Visibility=MainSurface.Visibility=focusMode?Visibility.Hidden:Visibility.Visible;UpdateResponsiveLayout();
        if(!focusMode&&fullFocus)ExitCinema();
        if(focusMode&&MotionAllowed)FocusPanel.BeginAnimation(OpacityProperty,new DoubleAnimation(.2,1,TimeSpan.FromMilliseconds(Math.Clamp(state.AnimationMs,100,320))));
        UpdateSpectrumActivity();
    }
    private void FullFocus_Click(object s,RoutedEventArgs e)
    {
        if(mini)return;
        if(fullFocus){if(focusMode)Focus_Click(s,e);else ExitCinema();}
        else
        {
            beforeFocus=WindowState;if(!focusMode)Focus_Click(s,e);fullFocus=true;
            MainHeader.Visibility=Visibility.Collapsed;ChromeRow.Height=new GridLength(0);RootLayout.Margin=new Thickness(14,12,14,12);
            SetCaptionHeight(0);FullFocusButton.Content="Выйти из киноэкрана";WindowState=WindowState.Maximized;
        }
    }
    private void SetCaptionHeight(double height)
    {
        var chrome=System.Windows.Shell.WindowChrome.GetWindowChrome(this);if(chrome==null)return;
        if(chrome.IsFrozen){chrome=(System.Windows.Shell.WindowChrome)chrome.Clone();System.Windows.Shell.WindowChrome.SetWindowChrome(this,chrome);}chrome.CaptionHeight=height;
    }
    private void ExitCinema()
    {
        fullFocus=false;MainHeader.Visibility=Visibility.Visible;ChromeRow.Height=new GridLength(62);RootLayout.Margin=new Thickness(14,0,14,12);
        SetCaptionHeight(62);FullFocusButton.Content="Киноэкран";WindowState=beforeFocus;
    }
    private void Visualizer_Click(object s,RoutedEventArgs e)
    {
        if(visualizerWindow!=null){visualizerWindow.Activate();return;}
        visualizerWindow=new VisualizerWindow(()=>Navigate(-1),()=>PlayPause_Click(this,new RoutedEventArgs()),()=>Navigate(1)){Owner=this};
        visualizerWindow.Closed+=(_,_)=>{visualizerWindow=null;UpdateSpectrumActivity();};
        visualizerWindow.Show();UpdateSpectrumActivity();
    }
    private void FocusLyrics_Click(object s,RoutedEventArgs e)
    {
        focusLyrics=!focusLyrics;FocusLyricsPanel.Visibility=focusLyrics?Visibility.Visible:Visibility.Collapsed;FocusSpectrumPanel.Visibility=focusLyrics?Visibility.Collapsed:Visibility.Visible;
        if(focusLyrics)LoadFocusLyrics();UpdateSpectrumActivity();
    }
    private void LoadFocusLyrics()
    {
        var track=current;string? path=track?.LyricsPath;
        if(track!=null&&string.IsNullOrWhiteSpace(path)&&LibraryTools.IsLocal(track.Path))foreach(var ext in new[]{".lrc",".txt"}){var candidate=Path.ChangeExtension(track.Path,ext);if(File.Exists(candidate)){path=candidate;break;}}
        if(track==focusLyricTrack&&path==focusLyricPath)return;focusLyricTrack=track;focusLyricPath=path;focusLyricIndex=-1;focusDocument=new(false,[]);
        try{if(path!=null&&LibraryTools.IsLocal(path)&&File.Exists(path)&&new FileInfo(path).Length<=1024*1024)focusDocument=Lyrics.Parse(File.ReadAllText(path));}catch{}
        FocusLyricsList.ItemsSource=focusDocument.Lines;FocusLyricsStatus.Text=focusDocument.Lines.Count==0?"Нет локального текста. Откройте LRC или TXT.":focusDocument.Timed?"Синхронный текст · LRC":"Локальный текст";
    }
    private void UpdateFocusLyricsPosition()
    {
        if(!MainVisualVisible||mini||!focusMode||!focusLyrics||!focusDocument.Timed)return;int n=Lyrics.ActiveIndex(focusDocument.Lines,PositionSeconds());if(n==focusLyricIndex)return;focusLyricIndex=n;FocusLyricsList.SelectedIndex=n;if(n<0)return;
        FocusLyricsList.ScrollIntoView(focusDocument.Lines[n]);
        if(!MotionAllowed)return;
        Dispatcher.BeginInvoke(new Action(()=>
        {
            if(!MotionAllowed||!focusMode||!focusLyrics||FocusLyricsList.SelectedIndex!=n)return;
            if(FocusLyricsList.ItemContainerGenerator.ContainerFromIndex(n) is ListBoxItem row)
            {
                var shift=new TranslateTransform();
                row.RenderTransform=shift;
                var rise=new DoubleAnimation(6,0,TimeSpan.FromMilliseconds(205)){FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
                shift.BeginAnimation(TranslateTransform.YProperty,rise);
                row.BeginAnimation(OpacityProperty,new DoubleAnimation(.55,1,rise.Duration){FillBehavior=FillBehavior.Stop});
            }
        }),DispatcherPriority.Loaded);
    }
    private void FocusLyricsSeek_Click(object s,MouseButtonEventArgs e){if(focusDocument.Timed&&FocusLyricsList.SelectedItem is LyricLine line)ApplySeek(line.Seconds);}
    private void OpenEq_Click(object s,RoutedEventArgs e)
    {
        if(equalizerWindow!=null){equalizerWindow.Activate();return;}
        equalizerWindow=new EqualizerWindow(state.Gains,state.BassBoost,state.Normalize,state.CrossfadeSeconds,(gains,bass,normalize,fade)=>
        {
            bool changed=state.Normalize!=normalize;
            state.Gains=gains;state.BassBoost=bass;state.Normalize=normalize;state.CrossfadeSeconds=fade;CancelPending();
            eq?.SetGains(gains,bass);pendingAudio?.Eq.SetGains(gains,bass);if(changed)UpdateNormalization();saveTimer.Stop();saveTimer.Start();
        },state.EqPresets,Save){Owner=this};
        equalizerWindow.Closed+=(_,_)=>equalizerWindow=null;equalizerWindow.Show();
    }
    private void Queue_DoubleClick(object s,MouseButtonEventArgs e){if(QueueList.SelectedItem is Track t)Start(t);}
    private void Save()
    {
        if(!ready||previewDir!=null)return;
        if(closing){PersistSnapshot();return;}
        persistenceTimer.Stop();persistenceTimer.Start();
    }
    private void PersistSnapshot()
    {
        if(stateWriter==null)return;
        try{stateWriter.Enqueue(state.Snapshot());}catch(Exception e){StatusText.Text="Ошибка сохранения: "+e.Message;}
    }
    private void RefreshPlaylists()
    {
        var selected=activePlaylist;changingPlaylists=true;
        var index=new Dictionary<string,Track>(StringComparer.OrdinalIgnoreCase);
        foreach(var t in state.Tracks)index.TryAdd(t.Path,t);
        foreach(var p in state.Playlists)p.FirstTrack=p.Paths.Count>0?index.GetValueOrDefault(p.Paths[0]):null;
        PlaylistList.ItemsSource=null; PlaylistList.ItemsSource=state.Playlists;
        if(selected!=null&&state.Playlists.Contains(selected))PlaylistList.SelectedItem=selected;changingPlaylists=false;
    }
    private IEnumerable<Track> CurrentViewTracks()
    {
        IEnumerable<Track> tracks=state.Tracks;
        if(homeView && SearchBox.Text.Trim().Length==0)
            tracks=tracks.OrderByDescending(t=>t.LastPlayed).ThenBy(t=>t.TitleLabel);
        if(favoritesOnly) tracks=tracks.Where(t=>t.Favorite);
        if(groupArtist!=null)tracks=tracks.Where(t=>Same(t.ArtistLabel,groupArtist));
        if(groupAlbum!=null)tracks=tracks.Where(t=>Same(DisplayMetadata.AlbumKey(t),groupAlbum));
        if(smartView!=null)
        {
            var rule=state.SmartRules.FirstOrDefault(r=>r.Id==smartView);
            tracks=rule!=null?rule.Apply(tracks):LibraryTools.Smart(tracks,smartView);
        }
        if(waveTracks!=null)tracks=waveTracks.Where(state.Tracks.Contains);
        if(historyView)tracks=tracks.Where(t=>t.LastPlayed!=default).OrderByDescending(t=>t.LastPlayed);
        if(activePlaylist!=null){var map=state.Tracks.GroupBy(t=>t.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);tracks=activePlaylist.Paths.Where(map.ContainsKey).Select(p=>map[p]);}
        string query=SearchBox.Text.Trim();
        if(query.Length>0) tracks=LibrarySearch.Filter(tracks,query);
        return tracks;
    }
    private void Refresh()
    {
        if(!ready)return;
        BackNav.IsEnabled=previousPages.Count>0;ForwardNav.IsEnabled=nextPages.Count>0;
        foreach(var track in state.Tracks)track.CleanDisplay=state.CleanNames;
        var selected=TrackList.SelectedItems.Cast<Track>().ToHashSet();
        string query=SearchBox.Text.Trim();
        SearchHint.Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
        ClearSearchButton.Visibility=query.Length==0?Visibility.Collapsed:Visibility.Visible;
        var next=PlaybackTools.Sort(libraryFilter.Apply(CurrentViewTracks()),waveTracks!=null?"default":state.SortMode);
        bool listChanged=!visible.SequenceEqual(next);if(listChanged)visible=next;
        FilterButton.Foreground=(Brush)FindResource(libraryFilter.Active?"Accent":"Ink");
        FilterButton.ToolTip=libraryFilter.Active?"Фильтры активны":"Фильтры медиатеки";
        if(listChanged||TrackList.ItemsSource==null)
        {
            TrackList.ItemsSource=visible;
            foreach(var track in visible.Where(selected.Contains))TrackList.SelectedItems.Add(track);
        }
        var minutes=(long)(visible.Sum(t=>Math.Max(0,t.Length))/60);
        string unit=(visible.Count%100 is >=11 and <=14)?"треков":(visible.Count%10) switch{1=>"трек",2 or 3 or 4=>"трека",_=>"треков"};
        CountText.Text=$"{visible.Count} {unit}   •   "+(minutes>=60?$"{minutes/60} ч {minutes%60} мин":$"{minutes} мин")+(libraryFilter.Active?"  ·  Фильтры":"");
        ArtistMedallion.Visibility=groupArtist!=null&&!homeView?Visibility.Visible:Visibility.Collapsed;
        ArtistCover.DataContext=null;
        if(groupArtist!=null)
        {
            ArtistInitial.Text=string.IsNullOrWhiteSpace(groupArtist)?"♪":System.Globalization.StringInfo.GetNextTextElement(groupArtist);
            ArtistCover.DataContext=visible.FirstOrDefault(t=>t.Artwork!=null)??visible.FirstOrDefault();
            int albums=visible.Select(t=>t.AlbumLabel).Where(a=>a!="—").Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if(albums>0)CountText.Text+=$"   •   Альбомов: {albums}";
        }
        Spotlight.Visibility=homeView&&query.Length==0&&!libraryFilter.Active?Visibility.Visible:Visibility.Collapsed;
        spotlightTrack=Spotlight.Visibility==Visibility.Visible?(state.SortMode=="default"?visible.FirstOrDefault():state.Tracks.MaxBy(t=>t.LastPlayed)):null;
        SpotlightArt.Source=spotlightTrack?.Artwork;
        SpotlightLabel.Text=spotlightTrack!=null&&spotlightTrack.LastPlayed!=default?"Продолжить слушать":"Твоя коллекция";
        SpotlightTitle.Text=spotlightTrack?.TitleLabel??"Вся музыка рядом";
        SpotlightArtist.Text=spotlightTrack?.ArtistLabel??"Добавь любимые треки";
        if(state.WaveOnHome){SpotlightLabel.Text="Персональная подборка";SpotlightTitle.Text="Моя волна";SpotlightArtist.Text="Из твоей локальной коллекции";}
        EmptyPanel.Visibility=visible.Count==0?Visibility.Visible:Visibility.Collapsed;
        ListCaption.Text=historyView?$"История: {state.History.Count}":homeView&&query.Length==0?"Твоя музыка":"Треки";
        SortButton.ToolTip="Сортировка: "+SortName(state.SortMode);
        SaveViewButton.Visibility=smartView!=null||waveTracks!=null?Visibility.Visible:Visibility.Collapsed;
        SaveViewButton.IsEnabled=visible.Count>0;
        RefreshWaveButton.Visibility=waveTracks!=null&&recommendationTitle=="Моя волна"?Visibility.Visible:Visibility.Collapsed;
        HistoryLogButton.Visibility=HistoryClearButton.Visibility=historyView?Visibility.Visible:Visibility.Collapsed;
        UpdateNavColors();
        EmptyText.Text=query.Length>0||libraryFilter.Active?"Ничего не найдено.":activePlaylist!=null?"В этом плейлисте пока нет треков.":historyView?"Здесь появятся прослушанные треки.":smartView!=null||waveTracks!=null?"Пока нет подходящих треков.":"Добавь музыку с компьютера или перетащи файлы сюда.";
        ScheduleArtwork();
    }
    private void UpdateNavColors()
    {
        HomeNav.Background=homeView?(Brush)FindResource("Selection"):Brushes.Transparent;
        AllNav.Background=!homeView&&!favoritesOnly&&!historyView&&smartView==null&&waveTracks==null&&groupArtist==null&&groupAlbum==null&&activePlaylist==null?(Brush)FindResource("Selection"):Brushes.Transparent;
        HistoryNav.Background=historyView?(Brush)FindResource("Selection"):Brushes.Transparent;
        ArtistNav.Background=groupArtist!=null?(Brush)FindResource("Selection"):Brushes.Transparent;
        AlbumNav.Background=groupAlbum!=null?(Brush)FindResource("Selection"):Brushes.Transparent;
        WaveNav.Background=waveTracks!=null?(Brush)FindResource("Selection"):Brushes.Transparent;
        SmartNav.Background=smartView!=null?(Brush)FindResource("Selection"):Brushes.Transparent;
        FavNav.Background=favoritesOnly?(Brush)FindResource("Selection"):Brushes.Transparent;
        foreach(var nav in new[]{HomeNav,AllNav,FavNav,ArtistNav,AlbumNav,HistoryNav,WaveNav,SmartNav})nav.Foreground=(Brush)FindResource(nav.Background==Brushes.Transparent?"Ink":"Accent");
    }
    private static bool Same(string a,string b) => string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    private void All_Click(object s,RoutedEventArgs e) { ResetViews(); SectionTitle.Text="Моя музыка"; Refresh(); }
    private void Favorites_Click(object s,RoutedEventArgs e) { ResetViews(); favoritesOnly=true; SectionTitle.Text="Избранное"; Refresh(); }
    private void Playlist_Changed(object s,SelectionChangedEventArgs e)
    {
        if(!ready||changingPlaylists||PlaylistList.SelectedItem is not Playlist p)return;
        ResetViews();changingPlaylists=true;PlaylistList.SelectedItem=p;changingPlaylists=false;activePlaylist=p; SectionTitle.Text=p.Name; Refresh();
    }
    private void Search_Changed(object s,TextChangedEventArgs e){if(!ready)return;searchTimer.Stop();searchTimer.Start();}
    private void Add_Click(object s,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog {Multiselect=true,Filter="Музыка|*.mp3;*.wav;*.aiff;*.aif;*.wma;*.m4a;*.aac;*.flac|Все файлы|*.*"};
        if(dialog.ShowDialog()==true) Import(dialog.FileNames);
    }
    private async void Folder_Click(object s,RoutedEventArgs e)
    {
        var dialog=new OpenFolderDialog {Title="Выбери папку с музыкой"};
        if(dialog.ShowDialog()==true) await ImportLocations([dialog.FolderName]);
    }
    private async void Window_Drop(object s,DragEventArgs e)
    {
        if(e.Data.GetData(DataFormats.FileDrop) is string[] paths) await ImportLocations(paths);
    }
    private async Task ImportLocations(string[] paths)
    {
        StatusText.Text="Поиск музыки…";
        try{bool recursive=state.IncludeSubfolders;var files=await Task.Run(()=>LibraryTools.Scan(paths,recursive));if(!closing)await ImportAsync(files);}
        catch(Exception ex){StatusText.Text=ex.Message;}
    }
    private async void Import(IEnumerable<string> paths)=>await ImportAsync(paths);
    private async Task ImportAsync(IEnumerable<string> paths)
    {
        int added=0;var newTracks=new List<Track>();
        var known=new HashSet<string>(state.Tracks.Select(t=>t.Path),StringComparer.OrdinalIgnoreCase);
        foreach(var p in paths)
        {
            if(!LibraryTools.IsLocal(p)||!extensions.Contains(Path.GetExtension(p))||!known.Add(p)||!File.Exists(p))continue;
            var name=Track.ParseName(p);var t=new Track{Path=p,Title=name.Title,Artist=name.Artist,AddedAt=DateTime.UtcNow};state.Tracks.Add(t);newTracks.Add(t);added++;
        }
        if(added>0){Save();Refresh();StatusText.Text=$"Добавлено: {added}";await LoadMetadata(newTracks);}
        else if(!playing)StatusText.Text="Новых файлов нет";
    }
    private List<CollectionItem> SmartItems()
    {
        var items=LibraryTools.SmartKinds.Select(k=>
        {
            var list=LibraryTools.Smart(state.Tracks,k.Key);
            return new CollectionItem(k.Key,k.Name,$"{list.Count} треков · {k.Detail}",list.FirstOrDefault(t=>t.Artwork!=null)?.Artwork);
        }).ToList();
        items.AddRange(state.SmartRules.Select(r=>
        {
            var list=r.Apply(state.Tracks).ToList();
            return new CollectionItem(r.Id,r.Name,$"{list.Count} треков · Свои правила",list.FirstOrDefault(t=>t.Artwork!=null)?.Artwork);
        }));
        return items;
    }
    private void OpenSmart(string key,string name)
    {
        ResetViews();smartView=key;SectionTitle.Text=name;SearchBox.Clear();Refresh();
    }
    private void Smart_Click(object s,RoutedEventArgs e)
    {
        var dialog=new LibraryWindow("Умные подборки","Автоматически обновляются по локальным тегам и истории. Свои правила можно сохранить в меню «Фильтры».",SmartItems()){Owner=this};
        if(dialog.ShowDialog()==true&&dialog.Selected is { } selected)OpenSmart(selected.Key,selected.Name);
    }
    private bool CanSaveSmart()=>!favoritesOnly&&!historyView&&smartView==null&&waveTracks==null&&groupArtist==null&&groupAlbum==null&&activePlaylist==null&&(libraryFilter.Active||SearchBox.Text.Trim().Length>0);
    private void SaveSmartRule()
    {
        if(!CanSaveSmart())return;
        var dialog=new NameWindow("Создать умную подборку","Моя подборка"){Owner=this};
        if(dialog.ShowDialog()!=true)return;
        if(state.SmartRules.Any(r=>Same(r.Name,dialog.Result))||LibraryTools.SmartKinds.Any(k=>Same(k.Name,dialog.Result)))
        {MessageBox.Show("Подборка с таким названием уже есть.");return;}
        var rule=new SmartRule(Guid.NewGuid().ToString(),dialog.Result,SearchBox.Text.Trim(),libraryFilter);
        state.SmartRules.Add(rule);Save();OpenSmart(rule.Id,rule.Name);
    }
    private void SaveView_Click(object s,RoutedEventArgs e)
    {if(visible.Count>0)SavePlaylistFrom(SectionTitle.Text,visible.Select(t=>t.Path));}
    private void RefreshWave_Click(object s,RoutedEventArgs e)
    {
        if(waveTracks==null||recommendationTitle!="Моя волна")return;
        waveTracks=Recommendations.Wave(state.Tracks.Where(t=>previewDir!=null||LibraryTools.IsLocal(t.Path)&&File.Exists(t.Path)));
        Refresh();StatusText.Text="Подборка обновлена; текущий трек не изменён";
    }
    private void SearchHelp()
    {
        MessageBox.Show("Поиск по всем тегам: несколько слов через пробел. Фраза в кавычках — в указанном порядке.\n\n"+
            "исполнитель:имя  ·  название:слово  ·  альбом:название\nжанр:рок  ·  год:2024  ·  формат:flac  ·  файл:имя\n\n"+
            "Пример: исполнитель:\"Полярный свет\" жанр:инди\nЕсли ничего не найдено, проверяется другая раскладка клавиатуры.","Поиск · Sq Music");
    }
    private void Tools_Click(object s,RoutedEventArgs e)
    {
        var menu=new ContextMenu();
        void Add(string name,RoutedEventHandler handler){var item=new MenuItem{Header=name};item.Click+=handler;menu.Items.Add(item);}
        Add("Показать или скрыть боковую панель",ToggleRight_Click);Add("Текст песни",Lyrics_Click);Add("Глобальные клавиши",Hotkeys_Click);Add("Статистика",Statistics_Click);Add("Нагрузка и кэш",Performance_Click);Add("Остановить и освободить аудиофайл",Stop_Click);Add("Визуализатор на весь экран",Visualizer_Click);Add("Очистить статистику времени",ClearListening_Click);Add("Моя волна",Wave_Click);Add("Похожие треки",Similar_Click);Add("Анализ BPM",Bpm_Click);Add("Очередь",Queue_Click);Add("Таймер сна",Sleep_Click);Add("Экспорт копии медиатеки",Backup_Click);Add("Объединить с копией медиатеки",Restore_Click);Add("Импорт M3U/M3U8",ImportPlaylist_Click);Add("Найти точные дубликаты",Duplicates_Click);Add("Найти пропавшие файлы",Missing_Click);Add("Сканировать отслеживаемые папки",async (_,_)=>await ScanFolders());Add("Настройки",Appearance_Click);
        menu.IsOpen=true;
    }
    private void Performance_Click(object s,RoutedEventArgs e)
    {
        using var process=Process.GetCurrentProcess();
        string text=$"Треков в медиатеке: {state.Tracks.Count:N0}\nОбложек и пустых записей в кэше: {artCache.Count} / {ArtworkLimit}\nРазмер миниатюры: до {ArtworkPixels} px\nРабочий набор процесса: {process.WorkingSet64/1048576d:0} МБ\nПамять управляемой кучи: {GC.GetTotalMemory(false)/1048576d:0} МБ\nЭкономный режим: {(state.Economy?"включён":"выключен")}\n\nРабочий набор включает .NET и аудиодвижок. Значения меняются во время работы.";
        MessageBox.Show(text,"Нагрузка · Sq Music");
    }
    private void Statistics_Click(object s,RoutedEventArgs e)
    {
        AccountListening();FlushListening();
        if(listeningStore==null){MessageBox.Show("Локальная база статистики недоступна.");return;}
        var dialog=new StatsWindow((start,end,months)=>listeningStore.Report(start,end,months)){Owner=this};dialog.ShowDialog();
    }
    private void ClearListening_Click(object s,RoutedEventArgs e)
    {
        if(listeningStore==null)return;
        if(MessageBox.Show("Удалить накопленное время прослушивания? Музыка и история запусков останутся.","Sq Music",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
        {try{listeningStore.Clear();listeningPending.Clear();lastListenTick=listeningClock.Elapsed.TotalSeconds;StatusText.Text="Статистика времени очищена";}catch(Exception ex){MessageBox.Show(ex.Message);}}
    }
    private void Wave_Click(object s,RoutedEventArgs e)
    {
        var list=Recommendations.Wave(state.Tracks.Where(t=>previewDir!=null||LibraryTools.IsLocal(t.Path)&&File.Exists(t.Path)));
        ResetViews();waveTracks=list;recommendationTitle="Моя волна";SectionTitle.Text=recommendationTitle;SearchBox.Clear();Refresh();
        if(list.Count>0&&previewDir==null){PrepareQueue(list,list[0]);Start(list[0]);}
    }
    private void Similar_Click(object s,RoutedEventArgs e)
    {
        var seed=TrackList.SelectedItem as Track??current;if(seed==null){StatusText.Text="Выбери трек.";return;}
        var list=Recommendations.Similar(state.Tracks.Where(t=>previewDir!=null||LibraryTools.IsLocal(t.Path)&&File.Exists(t.Path)),seed);
        ResetViews();waveTracks=list;recommendationTitle="Похожие треки";SectionTitle.Text=recommendationTitle;SearchBox.Clear();Refresh();
    }
    private async void Bpm_Click(object s,RoutedEventArgs e)
    {
        var track=TrackList.SelectedItem as Track??current;if(track==null){StatusText.Text="Выбери трек.";return;}
        await AnalyzeTempo(track,true);
    }
    private async Task AnalyzeTempo(Track t,bool explicitRequest)
    {
        if(previewDir!=null||!LibraryTools.IsLocal(t.Path)||!File.Exists(t.Path))return;
        if(!explicitRequest&&state.Economy)return;
        var stamp=File.GetLastWriteTimeUtc(t.Path).Ticks;
        if(t.BpmStamp==stamp){if(explicitRequest)StatusText.Text=t.Bpm>0?$"≈ {t.Bpm:0} BPM":"Чёткий темп не определён";return;}
        tempoCancel?.Cancel();var token=new CancellationTokenSource();tempoCancel=token;
        try
        {
            if(explicitRequest)StatusText.Text="Анализ темпа…";
            var bpm=await Task.Run(()=>{double? cached=null;try{cached=listeningStore?.ReadTempo(t.Path,stamp);}catch{}if(cached!=null)return cached.Value;var value=TempoAnalysis.Scan(t.Path,token.Token);try{listeningStore?.SaveTempo(t.Path,stamp,value);}catch{}return value;});
            if(token.IsCancellationRequested||closing)return;t.Bpm=bpm;t.BpmStamp=stamp;Save();if(current==t)UpdateNowPlaying();
            if(explicitRequest)StatusText.Text=bpm>0?$"≈ {bpm:0} BPM (оценка)":"Чёткий темп не определён";
        }
        catch(OperationCanceledException){}catch(Exception ex){if(explicitRequest)StatusText.Text="Анализ: "+ex.Message;}
        finally{if(tempoCancel==token)tempoCancel=null;token.Dispose();}
    }
    private void AccountListening()
    {
        double now=listeningClock.Elapsed.TotalSeconds,delta=now-lastListenTick;lastListenTick=now;
        if(previewDir==null&&playing&&output?.PlaybackState==PlaybackState.Playing&&current!=null&&delta>0&&delta<=2)
        {
            var key=(ListeningStore.Day(DateTime.Now),current.Path,current.Title,string.IsNullOrWhiteSpace(current.Artist)?"Неизвестный исполнитель":current.Artist);
            listeningPending[key]=listeningPending.GetValueOrDefault(key)+delta;
        }
        if(now-lastListenFlush>=20){lastListenFlush=now;FlushListening();}
    }
    private void FlushListening()
    {
        if(listeningStore==null||listeningPending.Count==0)return;
        try{listeningStore.Add(listeningPending.Select(x=>new ListeningSlice(x.Key.Day,x.Key.Path,x.Key.Title,x.Key.Artist,x.Value)));listeningPending.Clear();}catch{}
    }
    private async void Missing_Click(object s,RoutedEventArgs e)
    {
        if(repairScan)return;repairScan=true;StatusText.Text="Проверка локальных файлов…";
        try
        {
            var snapshot=state.Tracks.ToList();var missing=await Task.Run(()=>snapshot.Where(t=>!LibraryTools.IsLocal(t.Path)||!File.Exists(t.Path)).ToList());
            if(closing)return;
            var dialog=new LibraryWindow("Пропавшие файлы",$"Не найдено: {missing.Count}. Выберите трек, чтобы указать его новое расположение. Исходные файлы и плейлисты не удаляются.",missing.Select(t=>new CollectionItem(t.Path,t.Title,t.Path,t.Artwork)),true,"Найти файл"){Owner=this};
            if(dialog.ShowDialog()==true&&dialog.Selected is { } item&&state.Tracks.FirstOrDefault(t=>Same(t.Path,item.Key)) is { } track)await RelinkTrack(track);
            else StatusText.Text=$"Пропавшие файлы: {missing.Count}";
        }
        catch(Exception ex){StatusText.Text="Проверка: "+ex.Message;}
        finally{repairScan=false;}
    }
    private async void Relink_Click(object s,RoutedEventArgs e)
    {
        if(TrackList.SelectedItem is Track t)await RelinkTrack(t);
    }
    private async Task RelinkTrack(Track t)
    {
        var dialog=new OpenFileDialog{Title="Укажите файл для "+t.Title,Filter="Музыка|*.mp3;*.wav;*.aiff;*.aif;*.wma;*.m4a;*.aac;*.flac"};
        if(dialog.ShowDialog()!=true)return;
        if(MessageBox.Show($"Заменить ссылку для «{t.Title}» на выбранный файл? Избранное, история и плейлисты сохранятся. Файлы не изменяются.","Sq Music",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        string old=t.Path;CancelPending();if(current==t){StopPlayback();resumePosition=0;}
        if(!LibraryRepair.Relink(state,t,dialog.FileName)){StatusText.Text="Файл недоступен или уже есть в медиатеке.";return;}
        artEpoch++;artCache.Forget(t);
        try{listeningStore?.MovePath(old,t.Path);}catch{StatusText.Text="Статистика старого пути сохранена отдельно";}
        Refresh();UpdateQueue();UpdateNowPlaying();SavePlayback();await LoadMetadata([t]);StatusText.Text="Путь обновлён";
    }
    private async void Duplicates_Click(object s,RoutedEventArgs e)
    {
        if(duplicateScan)return;duplicateScan=true;StatusText.Text="Поиск точных копий…";
        try
        {
            var tracks=state.Tracks.ToList();var groups=await Task.Run(()=>LibraryTools.Duplicates(tracks));if(closing)return;
            var items=groups.SelectMany((g,i)=>g.Select(t=>new CollectionItem(t.Path,$"Группа {i+1} · {t.Title}",t.Path,t.Artwork))).ToList();
            var dialog=new LibraryWindow("Точные дубликаты",$"Групп: {groups.Count}. Сравнение SHA-256; файлы не удаляются. Выберите запись, чтобы найти её в медиатеке.",items){Owner=this};
            if(dialog.ShowDialog()==true&&dialog.Selected is { } item){All_Click(s,e);SearchBox.Clear();Refresh();TrackList.SelectedItem=state.Tracks.FirstOrDefault(t=>Same(t.Path,item.Key));if(TrackList.SelectedItem!=null)TrackList.ScrollIntoView(TrackList.SelectedItem);}
        }
        finally{duplicateScan=false;StatusText.Text="Готово";}
    }
    private void Track_RightClick(object s,MouseButtonEventArgs e)
    {
        if(e.OriginalSource is DependencyObject obj&&ItemsControl.ContainerFromElement(TrackList,obj) is ListBoxItem row){if(!row.IsSelected){TrackList.UnselectAll();row.IsSelected=true;}}
    }
    private void EditTrack_Click(object s,RoutedEventArgs e)
    {
        if(TrackList.SelectedItem is Track t)
        {
            tagWriteLock=output==null;
            try
            {
                var dialog=new TrackEditWindow(t,tagWriteLock){Owner=this};
                if(dialog.ShowDialog()==true){artEpoch++;artCache.Forget(t);if(current==t){detailRequest++;detailedArtTrack=null;detailedArt=null;}Save();Refresh();UpdateNowPlaying();UpdateQueue();}
            }
            finally{tagWriteLock=false;}
        }
    }
    private static string SortName(string mode)=>mode switch{"title"=>"По названию","artist"=>"По исполнителю","album"=>"По альбому","length"=>"По длительности","added"=>"Недавно добавленные","popular"=>"По популярности","year"=>"По году выпуска","lastPlayed"=>"Недавно прослушанные",_=>"Исходный порядок"};
    private void ApplyDensity()
    {
        var res=Application.Current.Resources;bool compact=state.CompactList;
        Resources["TrackCover"]=compact?(ActualWidth>=1450?50d:40d):(ActualWidth>=1450?58d:50d);res["TrackPadding"]=new Thickness(7,compact?3:5,7,compact?3:5);
        res["SpotlightCover"]=compact?84d:112d;res["SpotlightFont"]=compact?22d:25d;
        res["SpotlightPadding"]=new Thickness(14,compact?8:12,14,compact?8:12);
        DensityButton.Foreground=(Brush)FindResource(compact?"Accent":"Ink");
        DensityButton.ToolTip=compact?"Компактный список · переключить":"Обычный список · переключить";
    }
    private void Density_Click(object s,RoutedEventArgs e){state.CompactList=!state.CompactList;ApplyDensity();Save();}
    private void Filter_Click(object s,RoutedEventArgs e)
    {
        var menu=new ContextMenu();
        var edit=new MenuItem{Header="Настроить фильтры…"};edit.Click+=(_,_)=>{
            var dialog=new FilterWindow(CurrentViewTracks(),libraryFilter){Owner=this};
            if(dialog.ShowDialog()==true){libraryFilter=dialog.Result;Refresh();}
        };menu.Items.Add(edit);
        var clear=new MenuItem{Header="Сбросить фильтры",IsEnabled=libraryFilter.Active};clear.Click+=(_,_)=>{libraryFilter=new();Refresh();};menu.Items.Add(clear);
        var save=new MenuItem{Header="Сохранить показанные треки в плейлист",IsEnabled=visible.Count>0};save.Click+=(_,_)=>SavePlaylistFrom("Подборка",visible.Select(t=>t.Path));menu.Items.Add(save);
        var dynamicSave=new MenuItem{Header="Сохранить поиск и фильтры как умную подборку",IsEnabled=CanSaveSmart()};dynamicSave.Click+=(_,_)=>SaveSmartRule();menu.Items.Add(dynamicSave);
        if(state.SmartRules.FirstOrDefault(r=>r.Id==smartView) is SmartRule custom)
        {
            var remove=new MenuItem{Header="Удалить правило этой подборки"};remove.Click+=(_,_)=>{if(MessageBox.Show("Удалить правило? Музыка и обычные плейлисты останутся.","Sq Music",MessageBoxButton.YesNo)==MessageBoxResult.Yes){state.SmartRules.Remove(custom);All_Click(this,new RoutedEventArgs());Save();}};menu.Items.Add(remove);
        }
        var help=new MenuItem{Header="Подсказка по поиску"};help.Click+=(_,_)=>SearchHelp();menu.Items.Add(help);
        menu.PlacementTarget=FilterButton;menu.IsOpen=true;
    }
    private void Sort_Click(object s,RoutedEventArgs e)
    {
        var menu=new ContextMenu();
        foreach(var mode in new[]{"default","title","artist","album","length","added","popular","year","lastPlayed"})
        {
            var item=new MenuItem{Header=SortName(mode),IsCheckable=true,IsChecked=state.SortMode==mode};item.Click+=(_,_)=>{state.SortMode=mode;Save();Refresh();};menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }
    private void Playlist_RightClick(object s,MouseButtonEventArgs e)
    {
        if(e.OriginalSource is DependencyObject obj&&ItemsControl.ContainerFromElement(PlaylistList,obj) is ListBoxItem row)row.IsSelected=true;
    }
    private void SavePlaylistFrom(string defaultName,IEnumerable<string> paths)
    {
        var copy=paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();var dialog=new NameWindow("Создать плейлист",PlaylistFiles.UniqueName(defaultName,state.Playlists)){Owner=(Window?)queueWindow??this};
        if(dialog.ShowDialog()!=true)return;
        var p=new Playlist{Name=PlaylistFiles.UniqueName(dialog.Result,state.Playlists),Paths=copy};state.Playlists.Add(p);RefreshPlaylists();PlaylistList.SelectedItem=p;Save();
    }
    private void RenamePlaylist_Click(object s,RoutedEventArgs e)
    {
        if(PlaylistList.SelectedItem is not Playlist p)return;
        var dialog=new NameWindow("Переименовать",p.Name){Owner=this};
        if(dialog.ShowDialog()!=true)return;
        if(state.Playlists.Any(other=>other!=p&&Same(other.Name,dialog.Result))){MessageBox.Show("Плейлист с таким названием уже есть.");return;}
        p.Name=dialog.Result;RefreshPlaylists();if(activePlaylist==p)SectionTitle.Text=p.Name;Save();
    }
    private void DuplicatePlaylist_Click(object s,RoutedEventArgs e)
    {
        if(PlaylistList.SelectedItem is Playlist p)SavePlaylistFrom(p.Name,p.Paths);
    }
    private void PlaylistUp_Click(object s,RoutedEventArgs e)=>MovePlaylistTrack(-1);
    private void PlaylistDown_Click(object s,RoutedEventArgs e)=>MovePlaylistTrack(1);
    private void MovePlaylistTrack(int step)
    {
        if(activePlaylist==null||TrackList.SelectedItems.Count!=1||TrackList.SelectedItem is not Track t)return;
        if(state.SortMode!="default"){state.SortMode="default";Refresh();}
        int i=activePlaylist.Paths.FindIndex(p=>Same(p,t.Path)),j=i+step;
        if(i<0||j<0||j>=activePlaylist.Paths.Count)return;
        (activePlaylist.Paths[i],activePlaylist.Paths[j])=(activePlaylist.Paths[j],activePlaylist.Paths[i]);Save();Refresh();
    }
    private async void ImportPlaylist_Click(object s,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Filter="Плейлисты M3U/M3U8|*.m3u;*.m3u8",Multiselect=false};
        if(dialog.ShowDialog()!=true)return;
        try
        {
            var result=await Task.Run(()=>PlaylistFiles.Read(dialog.FileName));if(closing)return;
            if(result.Paths.Count==0){MessageBox.Show($"Нет доступных локальных треков. Пропущено: {result.Skipped}.");return;}
            await ImportAsync(result.Paths);if(closing)return;
            var p=new Playlist{Name=PlaylistFiles.UniqueName(Path.GetFileNameWithoutExtension(dialog.FileName),state.Playlists),Paths=result.Paths};
            state.Playlists.Add(p);RefreshPlaylists();PlaylistList.SelectedItem=p;Save();StatusText.Text=$"Импортировано {p.Paths.Count} · пропущено {result.Skipped}";
        }
        catch(Exception ex){MessageBox.Show("Ошибка импорта: "+ex.Message);}
    }
    private void ExportPlaylist_Click(object s,RoutedEventArgs e)
    {
        if(PlaylistList.SelectedItem is not Playlist p)return;
        var dialog=new SaveFileDialog{Filter="Плейлист M3U8|*.m3u8",DefaultExt=".m3u8",FileName="SqMusic-playlist.m3u8"};
        if(dialog.ShowDialog()!=true)return;
        try{PlaylistFiles.Write(dialog.FileName,p.Paths);StatusText.Text="Плейлист сохранён";}catch(Exception ex){MessageBox.Show(ex.Message);}
    }
    private void Backup_Click(object s,RoutedEventArgs e)
    {
        var dialog=new SaveFileDialog{Filter="Копия медиатеки JSON|*.json",DefaultExt=".json",FileName="SqMusic-library-"+DateTime.Now.ToString("yyyy-MM-dd")+".json"};
        if(dialog.ShowDialog()!=true)return;
        try{SavePlayback();LibraryBackup.Export(dialog.FileName,state);StatusText.Text="Копия медиатеки сохранена";}catch(Exception ex){MessageBox.Show(ex.Message);}
    }
    private async void Restore_Click(object s,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Filter="Копия медиатеки JSON|*.json"};if(dialog.ShowDialog()!=true)return;
        try
        {
            var incoming=await Task.Run(()=>LibraryBackup.Read(dialog.FileName));if(closing)return;
            if(MessageBox.Show("Объединить треки, избранное, плейлисты и историю с текущей медиатекой? Текущие настройки и музыка не удаляются. Копия содержит ссылки на файлы, а не аудио.","Sq Music",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            var existing=state.Tracks.ToHashSet();var result=LibraryBackup.Merge(state,incoming);Save();RefreshPlaylists();Refresh();StatusText.Text=$"Добавлено: {result.Tracks} треков, {result.Playlists} плейлистов";
            await LoadMetadata(state.Tracks.Where(t=>!existing.Contains(t)).ToList());
        }
        catch(Exception ex){MessageBox.Show("Ошибка копии: "+ex.Message);}
    }
    private void CreatePlaylist_Click(object s,RoutedEventArgs e)
    {
        if(PlaylistName.Visibility!=Visibility.Visible){PlaylistName.Visibility=Visibility.Visible;PlaylistName.Focus();return;}
        string name=PlaylistName.Text.Trim();
        if(name.Length==0){StatusText.Text="Введи название плейлиста.";return;}
        if(state.Playlists.Any(p=>Same(p.Name,name))){StatusText.Text="Такой плейлист уже есть.";return;}
        var p=new Playlist{Name=name};state.Playlists.Add(p);PlaylistName.Clear();PlaylistName.Visibility=Visibility.Collapsed;RefreshPlaylists();PlaylistList.SelectedItem=p;Save();
    }
    private void DeletePlaylist_Click(object s,RoutedEventArgs e)
    {
        if(PlaylistList.SelectedItem is not Playlist p)return;
        if(MessageBox.Show($"Удалить плейлист «{p.Name}»? Файлы останутся на компьютере.","Sq Music",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
        {state.Playlists.Remove(p);ResetViews();SectionTitle.Text="Моя музыка";RefreshPlaylists();Refresh();Save();}
    }
    private void AddToPlaylist_Click(object s,RoutedEventArgs e)
    {
        var selected=SelectedTracks();if(selected.Count==0){StatusText.Text="Выбери треки.";return;}
        if(state.Playlists.Count==0){StatusText.Text="Сначала создай плейлист.";return;}
        var menu=new ContextMenu();
        foreach(var p in state.Playlists)
        {
            var item=new MenuItem{Header=p.Name};
            item.Click+=(_,_)=>{foreach(var t in selected)if(!p.Paths.Any(x=>Same(x,t.Path)))p.Paths.Add(t.Path);Save();RefreshPlaylists();Refresh();StatusText.Text="Добавлено в «"+p.Name+"»";};
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }
    private void ToggleFavorite_Click(object s,RoutedEventArgs e)
    {
        var selected=SelectedTracks();if(selected.Count==0)return;bool favorite=selected.Any(t=>!t.Favorite);foreach(var t in selected)t.Favorite=favorite;Save();Refresh();UpdateMiniFavorite();
    }
    private void Remove_Click(object s,RoutedEventArgs e)
    {
        var selected=SelectedTracks();if(selected.Count==0)return;
        var paths=selected.Select(t=>t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        CancelPending();
        if(activePlaylist!=null)activePlaylist.Paths.RemoveAll(paths.Contains);
        else if(favoritesOnly)foreach(var t in selected)t.Favorite=false;
        else if(historyView){state.History.RemoveAll(h=>paths.Contains(h.Path));foreach(var t in selected){t.LastPlayed=default;t.PlayCount=0;}}
        else
        {
            if(MessageBox.Show($"Убрать {selected.Count} трек(ов) из медиатеки? Файлы останутся на компьютере.","Sq Music",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            artEpoch++;foreach(var t in selected)artCache.Forget(t);state.Tracks.RemoveAll(t=>paths.Contains(t.Path));state.History.RemoveAll(h=>paths.Contains(h.Path));foreach(var p in state.Playlists)p.Paths.RemoveAll(paths.Contains);queue.RemoveAll(t=>paths.Contains(t.Path));RefreshPlaylists();
            if(current!=null&&paths.Contains(current.Path)){StopPlayback();ClearSegment();current=null;resumePosition=0;UpdateTime();UpdateNowPlaying();}UpdateQueue();SavePlayback();
        }
        Save();Refresh();
    }
    private void Track_DoubleClick(object s,MouseButtonEventArgs e){if(e.OriginalSource is DependencyObject obj&&ItemsControl.ContainerFromElement(TrackList,obj) is ListBoxItem)PlaySelection();}
    private void PlaySelected_Click(object s,RoutedEventArgs e)=>PlaySelection();
    private void PlaySelection()
    {
        var t=TrackList.SelectedItem as Track ?? visible.FirstOrDefault();
        if(t==null)return;
        PrepareQueue(TrackList.SelectedItems.Count>1?SelectedTracks():visible,t);Start(t);
    }
    private void Start(Track t,bool crossfade=false,bool record=true,double startAt=0)
    {
        if(tagWriteLock)return;
        if(current!=t)ClearSegment();
        AccountListening();FlushListening();CancelPending();
        if(crossfade&&output!=null&&reader!=null)
        {
            FinishFade();
            loudnessCancel?.Cancel();loudnessCancel=null;
            fadingOutput=output;fadingReader=reader;fadingControl=outputControl;fadingEndpoint=endpoint;outputControl=null;endpoint=null;
            if(spectrumTap!=null)spectrumTap.Enabled=false;
            output=null;reader=null;eq=null;spectrumTap=null;gainProvider=null;loopProvider=null;generation++;
        }
        else {crossfade=false;StopPlayback();}
        current=t;UpdateNowPlaying();UpdateQueue();resumePosition=0;
        _=EnsureCurrentArtwork(t);
        try
        {
            if(!LibraryTools.IsLocal(t.Path)||!File.Exists(t.Path))throw new FileNotFoundException("Файл перемещён или удалён.");
            reader=new AudioFileReader(t.Path);if(loopA is double a&&loopB is double b&&!RepeatNavigation.ValidRange(a,b,reader.TotalTime.TotalSeconds))ClearSegment();if(startAt>0)reader.CurrentTime=TimeSpan.FromSeconds(Math.Clamp(startAt,0,reader.TotalTime.TotalSeconds));
            loopProvider=new SegmentLoopProvider(reader);loopProvider.SetRange(loopA,loopB);eq=new Equalizer(loopProvider,state.Gains,state.BassBoost);
            gainProvider=new GainProvider(eq);
            lastSpeed=state.Speed;
            bool fallback=false;
            try{InitializeOutput(false,crossfade);}
            catch when(state.UseWasapi)
            {
                var failed=output;output=null;try{failed?.Stop();}catch{}try{failed?.Dispose();}catch{}endpoint?.Dispose();endpoint=null;
                reader.CurrentTime=TimeSpan.FromSeconds(Math.Clamp(startAt,0,reader.TotalTime.TotalSeconds));loopProvider=new SegmentLoopProvider(reader);loopProvider.SetRange(loopA,loopB);eq=new Equalizer(loopProvider,state.Gains,state.BassBoost);gainProvider=new GainProvider(eq);
                InitializeOutput(true,crossfade);fallback=true;
            }
            StatusText.Text=fallback?"WASAPI недоступен · WaveOut":state.UseWasapi?"WASAPI · локальный файл":"Локальный файл";if(record)RecordPlayback(t);
            playing=true;lastListenTick=listeningClock.Elapsed.TotalSeconds;if(state.AnalyzeBpm&&!state.Economy)_=AnalyzeTempo(t,false);tray?.Update(t.TitleLabel,true);PlayButton.Content="\uE769";UpdateNormalization();UpdateSpectrumActivity();UpdateTime();SavePlayback();
            if(crossfade){fadeWatch.Restart();fadeTimer.Start();}
        }
        catch(Exception ex){PlaybackError(ex.Message);}
    }
    private void InitializeOutput(bool fallback,bool crossfade)
    {
        var device=OutputAudio.Create(state,out endpoint,fallback);output=device;
        device.PlaybackStopped+=(_,e)=>Dispatcher.BeginInvoke(new Action(()=>
        {
            if(output!=device)return;
            if(e.Exception!=null)PlaybackError(e.Exception.Message);else EndTrack();
        }));
        spectrumTap=new SpectrumTap(gainProvider!){Enabled=state.Visualizer};gaplessProvider=new GaplessProvider(spectrumTap);
        outputControl=new OutputControl(new PeakLimiter(OutputAudio.Speed(gaplessProvider,lastSpeed))){Volume=crossfade?0:(float)Volume.Value,Balance=state.Balance};
        device.Init(outputControl.ToWaveProvider());device.Play();
    }
    private void CancelPending()
    {
        if(pendingAudio!=null&&gaplessProvider?.CancelQueued()==true){pendingAudio.Reader.Dispose();pendingAudio=null;gaplessAttempt=-1;}
    }
    private void MaybeGapless()
    {
        if(lastSpeed!=1||gaplessAttempt==generation||!state.Gapless||state.CrossfadeSeconds>0||shuffle||repeatMode==RepeatMode.One||loopA!=null||!playing||reader==null||gaplessProvider==null||pendingAudio!=null||seeking||fadingOutput!=null)return;
        double remaining=TotalSeconds()-PositionSeconds();if(remaining>3||remaining<.15)return;
        int idx=queue.IndexOf(current!);if(idx<0||idx+1>=queue.Count)return;
        var t=queue[idx+1];if(!LibraryTools.IsLocal(t.Path)||!File.Exists(t.Path))return;
        gaplessAttempt=generation;AudioFileReader? next=null;
        try
        {
            next=new AudioFileReader(t.Path);
            if(!reader.WaveFormat.Equals(next.WaveFormat)){next.Dispose();return;}
            var nextLoop=new SegmentLoopProvider(next);var nextEq=new Equalizer(nextLoop,state.Gains,state.BassBoost);var nextGain=new GainProvider(nextEq);var tap=new SpectrumTap(nextGain){Enabled=false};
            var pending=new PendingAudio(t,next,nextLoop,nextEq,nextGain,tap);int token=generation;pendingAudio=pending;
            if(!gaplessProvider.TryQueue(tap,()=>Dispatcher.BeginInvoke(new Action(()=>AcceptGapless(pending,token))))){pendingAudio=null;next.Dispose();}
        }
        catch{next?.Dispose();pendingAudio=null;}
    }
    private void AcceptGapless(PendingAudio audio,int token)
    {
        if(closing||token!=generation||pendingAudio!=audio)return;
        AccountListening();FlushListening();
        if(spectrumTap!=null)spectrumTap.Enabled=false;
        reader?.Dispose();reader=audio.Reader;loopProvider=audio.Loop;eq=audio.Eq;gainProvider=audio.Gain;spectrumTap=audio.Tap;pendingAudio=null;
        ClearSegment();current=audio.Track;generation++; // retain device's stop listener with its original token via output identity
        resumePosition=0;UpdateNowPlaying();UpdateQueue();_=EnsureCurrentArtwork(current);RecordPlayback(current);if(state.AnalyzeBpm&&!state.Economy)_=AnalyzeTempo(current,false);UpdateNormalization();UpdateSpectrumActivity();SavePlayback();
    }
    private void MaybeCrossfade()
    {
        if(lastSpeed!=1||!playing||reader==null||output==null||fadingOutput!=null||seeking||repeatMode==RepeatMode.One||loopA!=null||state.CrossfadeSeconds<=0||queue.Count<2||pendingAudio!=null)return;
        double total=TotalSeconds(),remaining=total-PositionSeconds();
        if(total<2*state.CrossfadeSeconds+1||remaining<=.15||remaining>state.CrossfadeSeconds)return;
        int index=queue.IndexOf(current!);if(index<0)return;
        Track? next=null;
        if(index+1<queue.Count&&File.Exists(queue[index+1].Path))next=queue[index+1];
        if(next==null||next.Length>0&&next.Length<2*state.CrossfadeSeconds+1)return;
        fadeDuration=Math.Max(.15,remaining);Start(next,true);
    }
    private void UpdateFade()
    {
        if(fadingOutput==null||output==null){FinishFade();return;}
        double mix=Math.Clamp(fadeWatch.Elapsed.TotalSeconds/fadeDuration,0,1);
        try{if(fadingControl!=null)fadingControl.Volume=(float)(Volume.Value*(1-mix*mix*(3-2*mix)));if(outputControl!=null)outputControl.Volume=(float)(Volume.Value*mix*mix*(3-2*mix));}
        catch{FinishFade();return;}
        if(mix>=1)FinishFade();
    }
    private void FinishFade()
    {
        fadeTimer.Stop();fadeWatch.Reset();
        var old=fadingOutput;fadingOutput=null;
        if(old!=null){try{old.Stop();}catch{}try{old.Dispose();}catch{}}
        fadingReader?.Dispose();fadingReader=null;fadingEndpoint?.Dispose();fadingEndpoint=null;fadingControl=null;
        if(outputControl!=null)outputControl.Volume=(float)Volume.Value;
    }
    private async void UpdateNormalization()
    {
        loudnessCancel?.Cancel();loudnessCancel=null;
        var provider=gainProvider;var track=current;
        if(provider==null||track==null)return;
        if(!state.Normalize){provider.SetDb(0);return;}
        var token=new CancellationTokenSource();loudnessCancel=token;
        try
        {
            var stamp=File.GetLastWriteTimeUtc(track.Path).Ticks;
            if(!loudnessCache.TryGetValue(track.Path,out var saved)||saved.Stamp!=stamp)
            {
                var db=await Task.Run(()=>AudioLevel.Scan(track.Path,token.Token));
                if(token.IsCancellationRequested)return;
                saved=(stamp,db);loudnessCache[track.Path]=saved;
            }
            if(!token.IsCancellationRequested&&provider==gainProvider&&state.Normalize)provider.SetDb(saved.Db);
        }
        catch(OperationCanceledException){}
        catch{if(provider==gainProvider)provider.SetDb(0);}
        finally{if(loudnessCancel==token)loudnessCancel=null;token.Dispose();}
    }
    private void PlaybackError(string message)
    {
        resumePosition=PositionSeconds();StopPlayback();StatusText.Text="Ошибка: "+message;UpdateTime();SavePlayback();
    }
    private void StopPlayback()
    {
        AccountListening();FlushListening();generation++;playing=false;tray?.Update(current?.TitleLabel,false);loudnessCancel?.Cancel();loudnessCancel=null;FinishFade();
        var old=output;output=null;
        if(old!=null){try{old.Stop();}catch{}try{old.Dispose();}catch{}}
        endpoint?.Dispose();endpoint=null;outputControl=null;reader?.Dispose();pendingAudio?.Reader.Dispose();pendingAudio=null;gaplessProvider=null;reader=null;eq=null;spectrumTap=null;gainProvider=null;loopProvider=null;UpdateSpectrumActivity();
        PlayButton.Content="\uE768";
    }
    private void PlayPause_Click(object s,RoutedEventArgs e)
    {
        if(tagWriteLock)return;
        if(current==null){if(queue.Count>0)Start(queue[0]);else PlaySelection();return;}
        if(output==null){Start(current,startAt:resumePosition);return;}
        AccountListening();FlushListening();try{if(playing){FinishFade();output?.Pause();}else output?.Play();}catch(Exception ex){PlaybackError(ex.Message);return;}
        playing=!playing;tray?.Update(current?.TitleLabel,playing);PlayButton.Content=playing?"\uE769":"\uE768";UpdateSpectrumActivity();SavePlayback();
    }
    private void EndTrack()
    {
        if(loopA!=null&&loopB!=null){ClearSegment();StopPlayback();StatusText.Text="Не удалось продолжить отрезок A–B";UpdateTime();SavePlayback();return;}
        if(repeatMode==RepeatMode.One&&current!=null){Start(current);return;}
        Navigate(1);
    }
    private void Navigate(int step)
    {
        if(queue.Count==0){StopPlayback();UpdateTime();return;}
        int index=queue.IndexOf(current!);
        var result=RepeatNavigation.Next(queue.Count,index,step,repeatMode==RepeatMode.All,i=>LibraryTools.IsLocal(queue[i].Path)&&File.Exists(queue[i].Path));
        if(result.Index<0){StopPlayback();StatusText.Text=result.Skipped>0?$"Очередь завершена · нет файлов: {result.Skipped}":"Очередь завершена";UpdateTime();return;}
        ClearSegment();Start(queue[result.Index]);if(result.Skipped>0&&playing)StatusText.Text=$"Пропущено отсутствующих файлов: {result.Skipped}";
    }
    private void Prev_Click(object s,RoutedEventArgs e)=>Navigate(-1);
    private void Next_Click(object s,RoutedEventArgs e)=>Navigate(1);
    private void Shuffle_Click(object s,RoutedEventArgs e){CancelPending();shuffle=!shuffle;if(shuffle)PlaybackTools.ShuffleUpcoming(queue,current);UpdateQueue();ShuffleButton.Foreground=shuffle?(Brush)FindResource("Accent"):(Brush)FindResource("Ink");SavePlayback();StatusText.Text=shuffle?"Случайный порядок включён":"Случайный порядок выключен";}
    private string RepeatDescription()=>loopA is double a?(loopB is double b?$"A–B: {Format(a)} — {Format(b)}":$"A: {Format(a)} · установите B"):repeatMode switch{RepeatMode.One=>"Повтор трека",RepeatMode.All=>"Повтор очереди",_=>"Без повтора"};
    private void UpdateRepeatButton()
    {
        RepeatButton.Foreground=(Brush)FindResource(repeatMode!=RepeatMode.Off||loopA!=null?"Accent":"Ink");
        RepeatButton.Content=repeatMode==RepeatMode.One?"\uE8ED":"\uE8EE";
        RepeatButton.ToolTip=RepeatDescription()+" · нажмите для настройки";
        RepeatIndicator.Text=RepeatDescription();RepeatIndicator.Visibility=loopA!=null||repeatMode!=RepeatMode.Off?Visibility.Visible:Visibility.Collapsed;
    }
    private void ClearSegment()
    {
        loopA=loopB=null;loopProvider?.SetRange(null,null);UpdateRepeatButton();
    }
    private void SetRepeatMode(RepeatMode mode)
    {
        CancelPending();ClearSegment();repeatMode=mode;UpdateRepeatButton();SavePlayback();StatusText.Text=RepeatDescription();
    }
    private void MarkA()
    {
        var pos=PositionSeconds();if(current==null||TotalSeconds()-pos<1){StatusText.Text="Для A–B нужен отрезок не короче секунды";return;}
        CancelPending();FinishFade();loopA=Math.Clamp(pos,0,TotalSeconds());loopB=null;loopProvider?.SetRange(null,null);UpdateRepeatButton();StatusText.Text=RepeatDescription();
    }
    private void MarkB()
    {
        double b=PositionSeconds();if(loopA is not double a||!RepeatNavigation.ValidRange(a,b,TotalSeconds())){StatusText.Text="Точка B должна быть минимум на секунду позже A";return;}
        CancelPending();loopB=b;if(!RepeatNavigation.ValidRange(a,loopB.Value,TotalSeconds())){loopB=null;return;}
        loopProvider?.SetRange(a,loopB);UpdateRepeatButton();StatusText.Text=RepeatDescription();
    }
    private void Repeat_Click(object s,RoutedEventArgs e)
    {
        var menu=new ContextMenu();
        foreach(var mode in new[]{RepeatMode.Off,RepeatMode.One,RepeatMode.All})
        {
            var item=new MenuItem{Header=mode switch{RepeatMode.One=>"Повтор одного трека",RepeatMode.All=>"Повтор всей очереди",_=>"Без повтора"},IsCheckable=true,IsChecked=loopA==null&&repeatMode==mode};
            item.Click+=(_,_)=>SetRepeatMode(mode);menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var first=new MenuItem{Header="Поставить A — начало отрезка",IsEnabled=current!=null&&TotalSeconds()>1};first.Click+=(_,_)=>MarkA();menu.Items.Add(first);
        var last=new MenuItem{Header="Поставить B — конец отрезка",IsEnabled=loopA!=null};last.Click+=(_,_)=>MarkB();menu.Items.Add(last);
        var clear=new MenuItem{Header="Очистить отрезок A–B",IsEnabled=loopA!=null};clear.Click+=(_,_)=>{ClearSegment();StatusText.Text=RepeatDescription();};menu.Items.Add(clear);
        menu.PlacementTarget=RepeatButton;menu.IsOpen=true;
    }
    private void Volume_Changed(object s,RoutedPropertyChangedEventArgs<double> e)
    {if(!ready)return;state.Volume=e.NewValue;if(outputControl!=null&&fadingOutput==null)outputControl.Volume=(float)e.NewValue;saveTimer.Stop();saveTimer.Start();}
    private double TotalSeconds()=>reader?.TotalTime.TotalSeconds??Math.Max(0,current?.Length??0);
    private double PositionSeconds()=>reader?.CurrentTime.TotalSeconds??resumePosition;
    private static string Format(double sec)=>TimeSpan.FromSeconds(Math.Max(0,sec)).ToString(sec>=3600?@"h\:mm\:ss":@"m\:ss");
    private void UpdateTime()
    {
        if(seeking)return;
        double total=TotalSeconds(), pos=PositionSeconds();systemMedia?.Timeline(pos,total);if(!MainVisualVisible&&previewDir==null)return;updating=true;
        Seek.IsEnabled=total>0;Seek.Maximum=Math.Max(total,1);Seek.Value=Math.Clamp(pos,0,Seek.Maximum);
        Elapsed.Text=Format(pos);Duration.Text=total>0?Format(total):"0:00";updating=false;
    }
    private void Seek_Down(object s,MouseButtonEventArgs e)=>seeking=true;
    private void Seek_Up(object s,MouseButtonEventArgs e){seeking=false;ApplySeek(Seek.Value);}
    private void Seek_Changed(object s,RoutedPropertyChangedEventArgs<double> e){if(ready&&!updating&&!seeking)ApplySeek(e.NewValue);}
    private void ApplySeek(double seconds)
    {
        if(TotalSeconds()<=0)return;
        if(loopA is double a&&loopB is double b&&(seconds<a||seconds>=b))ClearSegment();
        CancelPending();gaplessAttempt=-1;FinishFade();var time=TimeSpan.FromSeconds(Math.Clamp(seconds,0,TotalSeconds()));
        if(reader!=null){if(lastSpeed!=1&&current!=null){var t=current;bool wasPlaying=playing;Start(t,record:false,startAt:time.TotalSeconds);if(!wasPlaying&&playing)PlayPause_Click(this,new RoutedEventArgs());}else if(loopProvider!=null)loopProvider.Seek(time.TotalSeconds);else reader.CurrentTime=time;}else{resumePosition=time.TotalSeconds;SavePlayback();}systemMedia?.Timeline(time.TotalSeconds,TotalSeconds(),true);
    }
    
    private void Mini_Click(object s,RoutedEventArgs e)
    {
        if(!mini)
        {
            if(fullFocus)FullFocus_Click(s,e);
            oldWindowState=WindowState;var bounds=WindowState==WindowState.Maximized?RestoreBounds:new Rect(Left,Top,ActualWidth,ActualHeight);
            oldWidth=bounds.Width;oldHeight=bounds.Height;oldLeft=bounds.Left;oldTop=bounds.Top;WindowState=WindowState.Normal;
            mini=true;MainHeader.Visibility=Workspace.Visibility=MainPlayerBar.Visibility=Visibility.Collapsed;MiniPanel.Visibility=Visibility.Visible;
            MinWidth=420;MinHeight=190;Width=472;Height=202;Opacity=state.MiniGlass&&!state.Economy?Math.Clamp(state.MiniOpacity,80,100)/100d:1;Topmost=state.MiniTopmost;
            var area=WindowBounds.WorkArea(this);Left=Math.Clamp(double.IsFinite(oldLeft)?oldLeft:area.Left,area.Left,Math.Max(area.Left,area.Right-Width));Top=Math.Clamp(double.IsFinite(oldTop)?oldTop:area.Top,area.Top,Math.Max(area.Top,area.Bottom-Height));
            UpdateMiniPin();UpdateMiniFavorite();
        }
        else
        {
            mini=false;Opacity=1;Topmost=false;MinWidth=880;MinHeight=540;Width=Math.Max(880,oldWidth);Height=Math.Max(540,oldHeight);
            Left=oldLeft;Top=oldTop;MainHeader.Visibility=Workspace.Visibility=MainPlayerBar.Visibility=Visibility.Visible;MiniPanel.Visibility=Visibility.Collapsed;WindowState=oldWindowState;if(previewDir==null)WindowBounds.FitNormal(this);UpdateResponsiveLayout();
        }
        UpdateSpectrumActivity();
    }
    private void MiniSeek_Up(object s,MouseButtonEventArgs e){seeking=false;ApplySeek(MiniSeek.Value);}
    private void UpdateMiniPin(){MiniPinButton.Foreground=state.MiniTopmost?(Brush)FindResource("Accent"):(Brush)FindResource("Muted");}
    private void MiniPin_Click(object s,RoutedEventArgs e){state.MiniTopmost=!state.MiniTopmost;Topmost=mini&&state.MiniTopmost;UpdateMiniPin();Save();}
    private void UpdateMiniFavorite(){HeroHeart.Content=current?.Favorite==true?"\uEB52":"\uEB51";HeroHeart.Foreground=current?.Favorite==true?(Brush)FindResource("Accent"):(Brush)FindResource("Ink");MiniFavoriteButton.Foreground=current?.Favorite==true?(Brush)FindResource("Accent"):(Brush)FindResource("Muted");}
    private void MiniFavorite_Click(object s,RoutedEventArgs e){if(current==null)return;current.Favorite=!current.Favorite;UpdateMiniFavorite();Save();Refresh();}
    private void Hotkeys_Click(object s,RoutedEventArgs e)
    {
        state.GlobalKeys=!state.GlobalKeys;ApplyHotkeys();Save();
        MessageBox.Show(state.GlobalKeys?$"Глобальные клавиши: Ctrl+Alt+F9 — назад, F10 — пауза, F11 — вперёд. Зарегистрировано {hotkeys.Count} из 3.":"Глобальные клавиши отключены.","Sq Music");
    }
    private void ApplyHotkeys()
    {
        RemoveHotkeys();if(hotkeySource==null||previewDir!=null)return;
        if(state.GlobalKeys)for(int i=0;i<3;i++)if(RegisterHotKey(hotkeySource.Handle,700+i,0x4003,(uint)(0x78+i)))hotkeys.Add(700+i);
        if(state.MediaKeys&&systemMedia==null){uint[] keys=[0xB1,0xB3,0xB0];for(int i=0;i<3;i++)if(RegisterHotKey(hotkeySource.Handle,710+i,0x4000,keys[i]))hotkeys.Add(710+i);}
    }
    private void RemoveHotkeys(){if(hotkeySource!=null)foreach(int id in hotkeys)UnregisterHotKey(hotkeySource.Handle,id);hotkeys.Clear();}
    private IntPtr HotkeyMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)
    {
        if(msg!=0x0312||!hotkeys.Contains(wp.ToInt32()))return IntPtr.Zero;
        handled=true;switch(wp.ToInt32()){case 710:case 700:Navigate(-1);break;case 711:case 701:PlayPause_Click(this,new RoutedEventArgs());break;case 712:case 702:Navigate(1);break;}return IntPtr.Zero;
    }
    private void Window_KeyDown(object s,KeyEventArgs e)
    {
        if(e.Key==Key.F12){Visualizer_Click(s,e);e.Handled=true;return;}if(e.Key==Key.F11){FullFocus_Click(s,e);e.Handled=true;return;}if(e.Key==Key.Escape&&focusMode){Focus_Click(s,e);e.Handled=true;return;}
        if(e.Key==Key.F&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)&&!mini){if(focusMode)Focus_Click(s,e);SearchBox.Focus();SearchBox.SelectAll();e.Handled=true;return;}
        if(e.OriginalSource is TextBox || e.OriginalSource is Slider)return;
        if(e.Key==Key.Space&&e.OriginalSource is not Button){PlayPause_Click(s,e);e.Handled=true;return;}
        if(systemMedia!=null)return;
        if(e.Key==Key.MediaPlayPause){PlayPause_Click(s,e);e.Handled=true;}
        else if(e.Key==Key.MediaNextTrack){Navigate(1);e.Handled=true;}
        else if(e.Key==Key.MediaPreviousTrack){Navigate(-1);e.Handled=true;}
    }
}
