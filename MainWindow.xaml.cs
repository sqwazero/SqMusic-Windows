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
using NAudio.Wave.SampleProviders;
namespace SqMusic;
public partial class MainWindow : Window
{
    private LibraryState state = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private AudioFileReader? reader;
    private WaveOutEvent? output;
    private Equalizer? eq;
    private GainProvider? gainProvider;
    private CancellationTokenSource? loudnessCancel;
    private readonly Dictionary<string,(long Stamp,float Db)> loudnessCache=new(StringComparer.OrdinalIgnoreCase);
    private WaveOutEvent? fadingOutput;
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
    private bool ready, favoritesOnly, shuffle, repeat, playing, seeking, updating, mini;
    private int generation;
    private double oldWidth, oldHeight;
    private bool homeView=true, focusMode, historyView;
    private bool rightHidden;
    private Track? spotlightTrack;
    private string? groupArtist,groupAlbum;
    private int recordedGeneration=-1;
    private readonly string? previewDir=Environment.GetCommandLineArgs().SkipWhile(a=>a!="--preview").Skip(1).FirstOrDefault();
    private double resumePosition;
    private EqualizerWindow? equalizerWindow;
    private AppearanceWindow? appearanceWindow;
    private LyricsWindow? lyricsWindow;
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
        if(state.History.Count==0)
            state.History=state.Tracks.Where(t=>t.LastPlayed!=default).OrderByDescending(t=>t.LastPlayed).Select(t=>new HistoryEntry(t.Path,t.LastPlayed)).Take(500).ToList();
        state.Gains=Equalizer.UpgradeGains(state.Gains);state.BassBoost=Math.Clamp(state.BassBoost,0,6);state.CrossfadeSeconds=Math.Clamp(state.CrossfadeSeconds,0,5);
        Volume.Value=Math.Clamp(state.Volume,0,1);
        ThemeService.Apply(state.Theme,null,false);
        ready=true;
        shuffle=state.Shuffle;repeat=state.Repeat;
        ShuffleButton.Foreground=shuffle?(Brush)FindResource("Accent"):Brushes.White;
        RepeatButton.Foreground=repeat?(Brush)FindResource("Accent"):Brushes.White;
        queue=state.Queue.Select(p=>state.Tracks.FirstOrDefault(t=>Same(t.Path,p))).OfType<Track>().ToList();
        current=state.Tracks.FirstOrDefault(t=>Same(t.Path,state.CurrentPath??""));
        resumePosition=state.CurrentPosition;
        RefreshPlaylists(); Refresh(); UpdateNowPlaying(); UpdateQueue();
        Loaded+=async (_,_)=>{
            if(previewDir!=null){await RunPreview(previewDir);return;}
            var args=Environment.GetCommandLineArgs().Skip(1).Where(p=>!Track.IsRemotePath(p)&&File.Exists(p)&&extensions.Contains(Path.GetExtension(p))).Select(Path.GetFullPath).ToArray();
            if(args.Length>0){Import(args);var track=state.Tracks.FirstOrDefault(t=>Same(t.Path,args[0]));if(track!=null){queue=state.Tracks.Where(t=>args.Any(p=>Same(t.Path,p))).ToList();Start(track);}}
            await LoadMetadata(state.Tracks.ToList());
        };
        timer.Tick += (_,_)=>{UpdateTime();lyricsWindow?.UpdatePosition(PositionSeconds());MaybeCrossfade();}; timer.Start();
        spectrumTimer.Tick+=(_,_)=>RenderSpectrum();
        fadeTimer.Tick+=(_,_)=>UpdateFade();
        SourceInitialized+=(_,_)=>{hotkeySource=(HwndSource?)PresentationSource.FromVisual(this);hotkeySource?.AddHook(HotkeyMessage);ApplyHotkeys();};
        StateChanged+=(_,_)=>UpdateSpectrumActivity();
        SizeChanged+=(_,_)=>UpdateResponsiveLayout();
        Loaded+=(_,_)=>UpdateResponsiveLayout();
        Closing += (_,_)=> { timer.Stop(); spectrumTimer.Stop(); RemoveHotkeys(); SavePlayback(); StopPlayback(); Save(); };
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
                state.Tracks.Add(new Track{Path="preview:"+i,Title=titles[i],Artist=new[]{"Полярный свет","Линия горизонта","Север","Полярный свет","Тихий океан","Север","Линия горизонта"}[i],Album=i%2==0?"Свет и тень":"Моменты",Length=180+i*17,Artwork=bmp,LastPlayed=DateTime.UtcNow.AddMinutes(-i)});
            }
            state.Playlists.Add(new Playlist{Name="В дороге",Paths=state.Tracks.Take(3).Select(t=>t.Path).ToList()});state.Playlists.Add(new Playlist{Name="Вечер",Paths=state.Tracks.Skip(3).Select(t=>t.Path).ToList()});state.Tracks[1].Favorite=true;RefreshPlaylists();
            current=state.Tracks[0];queue=state.Tracks.ToList();Refresh();UpdateQueue();UpdateNowPlaying();StatusText.Text=current.ArtistLabel+" · демо";
            var example=Enumerable.Range(0,SpectrumMath.BandCount).Select(i=>(float)(.15+.75*Math.Abs(Math.Sin(i*.55))*Math.Exp(-i*.025))).ToArray();
            MiniSpectrum.SetFrame(example,false,(Brush)FindResource("Accent"));FocusSpectrum.SetFrame(example,false,(Brush)FindResource("Accent"));SpectrumLabel.Text="Спектр · демонстрация";
            Seek.Maximum=240;Seek.Value=84;Elapsed.Text="1:24";Duration.Text="4:00";timer.Stop();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            Capture(Path.Combine(dir,"SqMusic-1.1-main.png"));
            All_Click(this,new RoutedEventArgs());await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-1.1-library.png"));
            Width=980;Height=620;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(Path.Combine(dir,"SqMusic-1.1-compact.png"));
            Width=1220;Height=760;Home_Click(this,new RoutedEventArgs());await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            Focus_Click(this,new RoutedEventArgs());FocusSpectrum.SetFrame(example,false,(Brush)FindResource("Accent"));SpectrumLabel.Text="Спектр · демонстрация";
            await Task.Delay(250);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            Capture(Path.Combine(dir,"SqMusic-1.1-focus.png"));
            var appearance=new AppearanceWindow(state.Theme,state.AutoAccent,state.Animations,state.Visualizer,(_,_,_,_)=>{}){Owner=this};appearance.Show();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(appearance,Path.Combine(dir,"SqMusic-1.1-themes.png"));appearance.Close();
            var audioDemo=new EqualizerWindow(state.Gains,0,false,2,(_,_,_,_)=>{}){Owner=this};audioDemo.Show();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);CaptureWindow(audioDemo,Path.Combine(dir,"SqMusic-1.1-audio.png"));audioDemo.Close();
            Close();
        }
        catch(Exception e){File.WriteAllText(Path.Combine(dir,"preview-error.txt"),e.ToString());Close();}
    }
    private void UpdateResponsiveLayout()
    {
        if(!ready)return;
        bool show=!rightHidden&&ActualWidth>=1050&&ActualHeight>=650;
        RightPanel.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        RightColumn.Width=new GridLength(show?292:0);
    }
    private void ToggleRight_Click(object s,RoutedEventArgs e)
    {
        if(ActualWidth<1050||ActualHeight<650){if(!focusMode)Focus_Click(s,e);return;}
        rightHidden=!rightHidden;UpdateResponsiveLayout();
    }
    private void Spotlight_Click(object s,RoutedEventArgs e)
    {
        if(spotlightTrack==null){Add_Click(s,e);return;}
        queue=visible.ToList();Start(spotlightTrack);
    }
    private void PlaylistName_KeyDown(object s,KeyEventArgs e)
    {
        if(e.Key==Key.Enter){CreatePlaylist_Click(s,e);e.Handled=true;}
        else if(e.Key==Key.Escape){PlaylistName.Clear();PlaylistName.Visibility=Visibility.Collapsed;e.Handled=true;}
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
        // Sequential background work avoids overwhelming slower disks.
        var candidates=tracks.Where(t=>File.Exists(t.Path)).ToList();
        for(int offset=0;offset<candidates.Count;offset+=32)
        {
            int start=offset;var batch=candidates.Skip(start).Take(32).ToList();
            var results=await Task.Run(()=>batch.Select((t,i)=>(Track:t,Info:Metadata.Read(t.Path,start+i<600))).ToList());
            foreach(var result in results)
            {
                if(!state.Tracks.Contains(result.Track))continue;
                result.Track.Title=result.Info.Title;result.Track.Artist=result.Info.Artist;result.Track.Album=result.Info.Album;result.Track.Length=result.Info.Length;result.Track.Artwork=result.Info.Artwork;
            }
            Refresh();UpdateNowPlaying();UpdateQueue();
        }
        Save();
    }
    private void SavePlayback()
    {
        state.CurrentPath=current?.Path;state.Queue=queue.Select(t=>t.Path).ToList();
        state.CurrentPosition=reader!=null?PositionSeconds():resumePosition;
        state.Shuffle=shuffle;state.Repeat=repeat;Save();
    }
    private void ApplyTheme()
    {
        ThemeService.Apply(state.Theme,current?.Artwork,state.AutoAccent);
        ShuffleButton.Foreground=shuffle?(Brush)FindResource("Accent"):Brushes.White;
        RepeatButton.Foreground=repeat?(Brush)FindResource("Accent"):Brushes.White;
        if(ready)Refresh();
    }
    private void Appearance_Click(object s,RoutedEventArgs e)
    {
        if(appearanceWindow!=null){appearanceWindow.Activate();return;}
        appearanceWindow=new AppearanceWindow(state.Theme,state.AutoAccent,state.Animations,state.Visualizer,(theme,auto,animations,spectrum)=>
        {
            state.Theme=theme;state.AutoAccent=auto;state.Animations=animations;state.Visualizer=spectrum;
            ApplyTheme();UpdateSpectrumActivity();Save();
        }){Owner=this};
        appearanceWindow.Closed+=(_,_)=>appearanceWindow=null;appearanceWindow.Show();
    }
    private void Lyrics_Click(object s,RoutedEventArgs e)
    {
        if(lyricsWindow!=null){lyricsWindow.Activate();return;}
        lyricsWindow=new LyricsWindow((track,path)=>{track.LyricsPath=path;Save();},ApplySeek){Owner=this};
        lyricsWindow.ShowTrack(current);lyricsWindow.UpdatePosition(PositionSeconds());
        lyricsWindow.Closed+=(_,_)=>lyricsWindow=null;lyricsWindow.Show();
    }
    private void UpdateSpectrumActivity()
    {
        bool active=ready&&state.Visualizer&&playing&&spectrumTap!=null&&WindowState!=WindowState.Minimized&&!mini;
        if(spectrumTap!=null)spectrumTap.Enabled=active;
        if(active){if(!spectrumTimer.IsEnabled)spectrumTimer.Start();}
        else
        {
            spectrumTimer.Stop();
            if(previewDir==null){var brush=(Brush)FindResource("Accent");MiniSpectrum.SetFrame(emptySpectrum,false,brush);FocusSpectrum.SetFrame(emptySpectrum,false,brush);}
        }
        MiniSpectrum.Visibility=state.Visualizer?Visibility.Visible:Visibility.Collapsed;
        FocusSpectrum.Visibility=state.Visualizer?Visibility.Visible:Visibility.Collapsed;
        SpectrumLabel.Text=!state.Visualizer?"Визуализатор отключён":"Спектр звука · локальные файлы";
    }
    private void RenderSpectrum()
    {
        if(spectrumTap==null||!playing||!state.Visualizer){UpdateSpectrumActivity();return;}
        var values=spectrumTap.Snapshot();var brush=(Brush)FindResource("Accent");
        if(focusMode)FocusSpectrum.SetFrame(values,state.Animations,brush);
        else MiniSpectrum.SetFrame(values,state.Animations,brush);
    }
    private void UpdateNowPlaying()
    {
        bool changed=!ReferenceEquals(current,lastShownTrack)||!ReferenceEquals(current?.Artwork,lastArtwork);
        NowPlaying.Text=current?.Title??"Ничего не играет";
        HeroTitle.Text=FocusTitle.Text=current?.Title??"Выбери музыку";
        HeroArtist.Text=FocusArtist.Text=current?.ArtistLabel??"Твоя медиатека";
        HeroArt.Source=FocusArt.Source=BarArt.Source=current?.Artwork;
        if(changed)
        {
            lastShownTrack=current;lastArtwork=current?.Artwork;
            if(state.AutoAccent)ApplyTheme();
            if(state.Animations&&previewDir==null)
            {
                foreach(var image in new[]{HeroArt,FocusArt,BarArt})image.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(220)));
            }
        }
        lyricsWindow?.ShowTrack(current);

        UpdateSpectrumActivity();
    }
    private void UpdateQueue(){QueueList.ItemsSource=null;QueueList.ItemsSource=queue;QueueList.SelectedItem=current;}
    private void ResetViews()
    {homeView=false;historyView=false;groupArtist=null;groupAlbum=null;activePlaylist=null;favoritesOnly=false;}
    private void Home_Click(object s,RoutedEventArgs e){ResetViews();homeView=true;SectionTitle.Text="Главная";Refresh();}
    private void Artists_Click(object s,RoutedEventArgs e)=>OpenCollection(true);
    private void Albums_Click(object s,RoutedEventArgs e)=>OpenCollection(false);
    private void OpenCollection(bool byArtist)
    {
        var groups=state.Tracks.GroupBy(t=>byArtist?t.ArtistLabel:t.AlbumLabel,StringComparer.CurrentCultureIgnoreCase).OrderBy(g=>g.Key).Select(g=>new CollectionItem(g.Key,g.Key,$"Треков: {g.Count()}",g.FirstOrDefault(t=>t.Artwork!=null)?.Artwork)).ToList();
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
        var items=state.History.Where(h=>tracks.ContainsKey(h.Path)).Select(h=>new CollectionItem(h.Path,tracks[h.Path].Title,h.PlayedAt.ToLocalTime().ToString("dd.MM.yyyy  HH:mm")+" · "+tracks[h.Path].ArtistLabel,tracks[h.Path].Artwork)).ToList();
        var picker=new CollectionWindow("Журнал прослушиваний",items){Owner=this};
        if(picker.ShowDialog()==true&&picker.Selected is CollectionItem item&&tracks.TryGetValue(item.Key,out var track)){queue=[track];Start(track);}
    }
    private void HistoryClear_Click(object s,RoutedEventArgs e)
    {
        if(MessageBox.Show("Очистить историю прослушиваний? Музыка и плейлисты останутся.","Sq Music",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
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
        Save();if(homeView||historyView)Refresh();
    }
    private void Minimize_Click(object s,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    private void Maximize_Click(object s,RoutedEventArgs e){if(!mini)WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
    private void Close_Click(object s,RoutedEventArgs e)=>Close();
    private void Focus_Click(object s,RoutedEventArgs e)
    {
        focusMode=!focusMode;FocusPanel.Visibility=focusMode?Visibility.Visible:Visibility.Collapsed;
        if(focusMode&&state.Animations)FocusPanel.BeginAnimation(OpacityProperty,new DoubleAnimation(.2,1,TimeSpan.FromMilliseconds(180)));
        UpdateSpectrumActivity();
    }
    private void OpenEq_Click(object s,RoutedEventArgs e)
    {
        if(equalizerWindow!=null){equalizerWindow.Activate();return;}
        equalizerWindow=new EqualizerWindow(state.Gains,state.BassBoost,state.Normalize,state.CrossfadeSeconds,(gains,bass,normalize,fade)=>
        {
            bool changed=state.Normalize!=normalize;
            state.Gains=gains;state.BassBoost=bass;state.Normalize=normalize;state.CrossfadeSeconds=fade;
            eq?.SetGains(gains,bass);if(changed)UpdateNormalization();Save();
        }){Owner=this};
        equalizerWindow.Closed+=(_,_)=>equalizerWindow=null;equalizerWindow.Show();
    }
    private void Queue_DoubleClick(object s,MouseButtonEventArgs e){if(QueueList.SelectedItem is Track t)Start(t);}
    private void Save() { if(!ready||previewDir!=null)return; try {state.Save();} catch(Exception e) {StatusText.Text="Ошибка сохранения: "+e.Message;} }
    private void RefreshPlaylists()
    {
        var selected=PlaylistList.SelectedItem;
        PlaylistList.ItemsSource=null; PlaylistList.ItemsSource=state.Playlists;
        if(selected is Playlist p && state.Playlists.Contains(p)) PlaylistList.SelectedItem=p;
    }
    private void Refresh()
    {
        if(!ready)return;
        var selected=TrackList.SelectedItem as Track;
        IEnumerable<Track> tracks=state.Tracks;
        if(homeView && SearchBox.Text.Trim().Length==0)
            tracks=tracks.OrderByDescending(t=>t.LastPlayed).ThenBy(t=>t.Title);
        if(favoritesOnly) tracks=tracks.Where(t=>t.Favorite);
        if(groupArtist!=null)tracks=tracks.Where(t=>Same(t.ArtistLabel,groupArtist));
        if(groupAlbum!=null)tracks=tracks.Where(t=>Same(t.AlbumLabel,groupAlbum));
        if(historyView)tracks=tracks.Where(t=>t.LastPlayed!=default).OrderByDescending(t=>t.LastPlayed);
        if(activePlaylist!=null) tracks=activePlaylist.Paths.Select(p=>state.Tracks.FirstOrDefault(t=>Same(t.Path,p))).OfType<Track>();
        string query=SearchBox.Text.Trim();
        SearchHint.Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
        if(query.Length>0) tracks=tracks.Where(t=>t.Title.Contains(query,StringComparison.CurrentCultureIgnoreCase)||t.Artist.Contains(query,StringComparison.CurrentCultureIgnoreCase)||t.Album.Contains(query,StringComparison.CurrentCultureIgnoreCase));
        visible=tracks.ToList();
        TrackList.ItemsSource=null; TrackList.ItemsSource=visible;
        if(selected!=null && visible.Contains(selected)) TrackList.SelectedItem=selected;
        CountText.Text=$"{visible.Count} треков  ·  {Format(visible.Sum(t=>Math.Max(0,t.Length)))}";
        Spotlight.Visibility=homeView&&query.Length==0?Visibility.Visible:Visibility.Collapsed;
        spotlightTrack=homeView?visible.FirstOrDefault():null;
        SpotlightArt.Source=spotlightTrack?.Artwork;
        SpotlightLabel.Text=spotlightTrack?.LastPlayed!=default(DateTime)&&spotlightTrack!=null?"Продолжить слушать":"Твоя коллекция";
        SpotlightTitle.Text=spotlightTrack?.Title??"Вся музыка рядом";
        SpotlightArtist.Text=spotlightTrack?.ArtistLabel??"Добавь любимые треки";
        EmptyPanel.Visibility=visible.Count==0?Visibility.Visible:Visibility.Collapsed;
        ListCaption.Text=historyView?$"ПРОСЛУШИВАНИЙ: {state.History.Count}":homeView&&query.Length==0?"Твоя музыка":"Треки";
        HistoryLogButton.Visibility=HistoryClearButton.Visibility=historyView?Visibility.Visible:Visibility.Collapsed;
        HomeNav.Background=homeView?(Brush)FindResource("Selection"):Brushes.Transparent;
        AllNav.Background=!homeView&&!favoritesOnly&&!historyView&&groupArtist==null&&groupAlbum==null&&activePlaylist==null?(Brush)FindResource("Selection"):Brushes.Transparent;
        HistoryNav.Background=historyView?(Brush)FindResource("Selection"):Brushes.Transparent;
        ArtistNav.Background=groupArtist!=null?(Brush)FindResource("Selection"):Brushes.Transparent;
        AlbumNav.Background=groupAlbum!=null?(Brush)FindResource("Selection"):Brushes.Transparent;
        FavNav.Background=favoritesOnly?(Brush)FindResource("Selection"):Brushes.Transparent;
        EmptyText.Text=query.Length>0?"Ничего не найдено.":activePlaylist!=null?"В этом плейлисте пока нет треков.":historyView?"Здесь появятся прослушанные треки.":"Добавь музыку с компьютера или перетащи файлы сюда.";
    }
    private static bool Same(string a,string b) => string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    private void All_Click(object s,RoutedEventArgs e) { ResetViews(); SectionTitle.Text="Моя музыка"; Refresh(); }
    private void Favorites_Click(object s,RoutedEventArgs e) { ResetViews(); favoritesOnly=true; SectionTitle.Text="Избранное"; Refresh(); }
    private void Playlist_Changed(object s,SelectionChangedEventArgs e)
    {
        if(!ready || PlaylistList.SelectedItem is not Playlist p)return;
        ResetViews(); activePlaylist=p; SectionTitle.Text=p.Name; Refresh();
    }
    private void Search_Changed(object s,TextChangedEventArgs e)=>Refresh();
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
        try
        {
            var files=await Task.Run(()=>paths.SelectMany(p=>Directory.Exists(p)
                ? Directory.EnumerateFiles(p,"*",new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint})
                : new[]{p}).Where(p=>extensions.Contains(Path.GetExtension(p))).ToArray());
            Import(files);
        }
        catch(Exception ex){StatusText.Text=ex.Message;}
    }
    private async void Import(IEnumerable<string> paths)
    {
        int added=0;var newTracks=new List<Track>();
        var known=new HashSet<string>(state.Tracks.Select(t=>t.Path),StringComparer.OrdinalIgnoreCase);
        foreach(var p in paths)
        {
            if(!extensions.Contains(Path.GetExtension(p))||!File.Exists(p)||!known.Add(p)) continue;
            var name=Track.ParseName(p);var t=new Track{Path=p,Title=name.Title,Artist=name.Artist};state.Tracks.Add(t);newTracks.Add(t);added++;
        }
        Save(); Refresh(); StatusText.Text=$"Добавлено: {added}"; await LoadMetadata(newTracks);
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
        {state.Playlists.Remove(p);activePlaylist=null;SectionTitle.Text="Моя музыка";favoritesOnly=false;RefreshPlaylists();Refresh();Save();}
    }
    private void AddToPlaylist_Click(object s,RoutedEventArgs e)
    {
        if(TrackList.SelectedItem is not Track t){StatusText.Text="Выбери трек.";return;}
        if(state.Playlists.Count==0){StatusText.Text="Сначала создай плейлист.";return;}
        var menu=new ContextMenu();
        foreach(var p in state.Playlists)
        {
            var item=new MenuItem{Header=p.Name};
            item.Click+=(_,_)=>{if(!p.Paths.Any(x=>Same(x,t.Path)))p.Paths.Add(t.Path);Save();Refresh();StatusText.Text="Добавлено в «"+p.Name+"»";};
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }
    private void ToggleFavorite_Click(object s,RoutedEventArgs e)
    {
        if(TrackList.SelectedItem is not Track t)return;
        t.Favorite=!t.Favorite;Save();Refresh();
    }
    private void Remove_Click(object s,RoutedEventArgs e)
    {
        if(TrackList.SelectedItem is not Track t)return;
        if(activePlaylist!=null)activePlaylist.Paths.RemoveAll(p=>Same(p,t.Path));
        else if(favoritesOnly)t.Favorite=false;
        else if(historyView){state.History.RemoveAll(h=>Same(h.Path,t.Path));t.LastPlayed=default;t.PlayCount=0;}
        else
        {
            if(MessageBox.Show("Убрать трек из медиатеки? Сам файл не будет удалён.","Sq Music",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            state.Tracks.Remove(t);state.History.RemoveAll(h=>Same(h.Path,t.Path));foreach(var p in state.Playlists)p.Paths.RemoveAll(x=>Same(x,t.Path));queue.Remove(t);
            if(current==t){StopPlayback();current=null;resumePosition=0;UpdateTime();UpdateNowPlaying();}UpdateQueue();SavePlayback();
        }
        Save();Refresh();
    }
    private void Track_DoubleClick(object s,MouseButtonEventArgs e)=>PlaySelection();
    private void PlaySelected_Click(object s,RoutedEventArgs e)=>PlaySelection();
    private void PlaySelection()
    {
        var t=TrackList.SelectedItem as Track ?? visible.FirstOrDefault();
        if(t==null)return;
        queue=visible.ToList(); Start(t);
    }
    private void Start(Track t,bool crossfade=false)
    {
        if(crossfade&&output!=null&&reader!=null)
        {
            FinishFade();
            loudnessCancel?.Cancel();loudnessCancel=null;
            fadingOutput=output;fadingReader=reader;
            if(spectrumTap!=null)spectrumTap.Enabled=false;
            output=null;reader=null;eq=null;spectrumTap=null;gainProvider=null;generation++;
        }
        else {crossfade=false;StopPlayback();}
        current=t;UpdateNowPlaying();UpdateQueue();resumePosition=0;
        try
        {
            if(Track.IsRemotePath(t.Path)||!File.Exists(t.Path))throw new FileNotFoundException("Файл перемещён или удалён.");
            reader=new AudioFileReader(t.Path);
            eq=new Equalizer(reader,state.Gains,state.BassBoost);
            gainProvider=new GainProvider(eq);
            var device=new WaveOutEvent{DesiredLatency=150,NumberOfBuffers=3,Volume=crossfade?0:(float)Volume.Value};
            output=device;int token=generation;
            device.PlaybackStopped+=(_,e)=>Dispatcher.BeginInvoke(new Action(()=>
            {
                if(token!=generation||output!=device)return;
                if(e.Exception!=null)PlaybackError(e.Exception.Message);else EndTrack();
            }));
            spectrumTap=new SpectrumTap(gainProvider){Enabled=state.Visualizer};device.Init(spectrumTap.ToWaveProvider());device.Play();StatusText.Text="Локальный файл";RecordPlayback(t);
            playing=true;PlayButton.Content="\uE769";UpdateNormalization();UpdateSpectrumActivity();UpdateTime();SavePlayback();
            if(crossfade){fadeWatch.Restart();fadeTimer.Start();}
        }
        catch(Exception ex){PlaybackError(ex.Message);}
    }
    private void MaybeCrossfade()
    {
        if(!playing||reader==null||output==null||fadingOutput!=null||seeking||repeat||state.CrossfadeSeconds<=0||queue.Count<2)return;
        double total=TotalSeconds(),remaining=total-PositionSeconds();
        if(total<2*state.CrossfadeSeconds+1||remaining<=.15||remaining>state.CrossfadeSeconds)return;
        int index=queue.IndexOf(current!);if(index<0)return;
        Track? next=null;
        if(shuffle){var choices=queue.Where(t=>t!=current&&File.Exists(t.Path)).ToList();if(choices.Count>0)next=choices[Random.Shared.Next(choices.Count)];}
        else if(index+1<queue.Count&&File.Exists(queue[index+1].Path))next=queue[index+1];
        if(next==null||next.Length>0&&next.Length<2*state.CrossfadeSeconds+1)return;
        fadeDuration=Math.Max(.15,remaining);Start(next,true);
    }
    private void UpdateFade()
    {
        if(fadingOutput==null||output==null){FinishFade();return;}
        double mix=Math.Clamp(fadeWatch.Elapsed.TotalSeconds/fadeDuration,0,1);
        try{fadingOutput.Volume=(float)(Volume.Value*(1-mix));output.Volume=(float)(Volume.Value*mix);}
        catch{FinishFade();return;}
        if(mix>=1)FinishFade();
    }
    private void FinishFade()
    {
        fadeTimer.Stop();fadeWatch.Reset();
        var old=fadingOutput;fadingOutput=null;
        if(old!=null){try{old.Stop();}catch{}finally{old.Dispose();}}
        fadingReader?.Dispose();fadingReader=null;
        if(output!=null)output.Volume=(float)Volume.Value;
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
        StopPlayback();StatusText.Text="Ошибка: "+message;UpdateTime();
    }
    private void StopPlayback()
    {
        generation++;playing=false;loudnessCancel?.Cancel();loudnessCancel=null;FinishFade();
        var old=output;output=null;
        if(old!=null){try{old.Stop();}finally{old.Dispose();}}
        reader?.Dispose();reader=null;eq=null;spectrumTap=null;gainProvider=null;UpdateSpectrumActivity();
        PlayButton.Content="\uE768";
    }
    private void PlayPause_Click(object s,RoutedEventArgs e)
    {
        if(current==null){PlaySelection();return;}
        if(output==null){double pos=resumePosition;Start(current);if(reader!=null&&pos>0)ApplySeek(pos);return;}
        if(playing){FinishFade();output?.Pause();}else output?.Play();
        playing=!playing;PlayButton.Content=playing?"\uE769":"\uE768";UpdateSpectrumActivity();SavePlayback();
    }
    private void EndTrack()
    {
        if(repeat&&current!=null){Start(current);return;}
        Navigate(1);
    }
    private void Navigate(int step)
    {
        if(queue.Count==0){StopPlayback();UpdateTime();return;}
        int index=queue.IndexOf(current!);
        if(shuffle&&queue.Count>1){int n;do{n=Random.Shared.Next(queue.Count);}while(n==index);Start(queue[n]);return;}
        int next=index<0?0:index+step;
        if(next<0||next>=queue.Count){StopPlayback();StatusText.Text="Очередь завершена";UpdateTime();return;}
        Start(queue[next]);
    }
    private void Prev_Click(object s,RoutedEventArgs e)=>Navigate(-1);
    private void Next_Click(object s,RoutedEventArgs e)=>Navigate(1);
    private void Shuffle_Click(object s,RoutedEventArgs e){shuffle=!shuffle;ShuffleButton.Foreground=shuffle?(Brush)FindResource("Accent"):Brushes.White;SavePlayback();StatusText.Text=shuffle?"Случайный порядок включён":"Случайный порядок выключен";}
    private void Repeat_Click(object s,RoutedEventArgs e){repeat=!repeat;RepeatButton.Foreground=repeat?(Brush)FindResource("Accent"):Brushes.White;SavePlayback();StatusText.Text=repeat?"Повтор включён":"Повтор выключен";}
    private void Volume_Changed(object s,RoutedPropertyChangedEventArgs<double> e)
    {if(!ready)return;state.Volume=e.NewValue;if(output!=null&&fadingOutput==null)output.Volume=(float)e.NewValue;Save();}
    private double TotalSeconds()=>reader?.TotalTime.TotalSeconds??0;
    private double PositionSeconds()=>reader?.CurrentTime.TotalSeconds??0;
    private static string Format(double sec)=>TimeSpan.FromSeconds(Math.Max(0,sec)).ToString(sec>=3600?@"h\:mm\:ss":@"m\:ss");
    private void UpdateTime()
    {
        if(seeking)return;
        double total=TotalSeconds(), pos=PositionSeconds();updating=true;
        Seek.IsEnabled=total>0;Seek.Maximum=Math.Max(total,1);Seek.Value=Math.Clamp(pos,0,Seek.Maximum);
        Elapsed.Text=Format(pos);Duration.Text=total>0?Format(total):"0:00";updating=false;
    }
    private void Seek_Down(object s,MouseButtonEventArgs e)=>seeking=true;
    private void Seek_Up(object s,MouseButtonEventArgs e){seeking=false;ApplySeek(Seek.Value);}
    private void Seek_Changed(object s,RoutedPropertyChangedEventArgs<double> e){if(ready&&!updating&&!seeking)ApplySeek(e.NewValue);}
    private void ApplySeek(double seconds)
    {
        if(TotalSeconds()<=0)return;
        FinishFade();var time=TimeSpan.FromSeconds(Math.Clamp(seconds,0,TotalSeconds()));
        if(reader!=null)reader.CurrentTime=time;
    }
    
    private void Mini_Click(object s,RoutedEventArgs e)
    {
        if(!mini){oldWidth=ActualWidth;oldHeight=ActualHeight;WindowState=WindowState.Normal;Workspace.Visibility=Visibility.Collapsed;MinWidth=660;MinHeight=150;Width=700;Height=170;Topmost=true;MiniButton.Content="\uE73B";MiniButton.ToolTip="Развернуть";}
        else{Topmost=false;MinWidth=880;MinHeight=540;Width=Math.Max(880,oldWidth);Height=Math.Max(540,oldHeight);Workspace.Visibility=Visibility.Visible;MiniButton.Content="\uE73F";MiniButton.ToolTip="Мини-плеер";}
        mini=!mini;UpdateSpectrumActivity();
    }
    private void Hotkeys_Click(object s,RoutedEventArgs e)
    {
        state.GlobalKeys=!state.GlobalKeys;ApplyHotkeys();Save();
        MessageBox.Show(state.GlobalKeys?$"Глобальные клавиши: Ctrl+Alt+F9 — назад, F10 — пауза, F11 — вперёд. Зарегистрировано {hotkeys.Count} из 3.":"Глобальные клавиши отключены.","Sq Music");
    }
    private void ApplyHotkeys()
    {
        RemoveHotkeys();if(!state.GlobalKeys||hotkeySource==null||previewDir!=null)return;
        for(int i=0;i<3;i++)if(RegisterHotKey(hotkeySource.Handle,700+i,0x4003,(uint)(0x78+i)))hotkeys.Add(700+i);
    }
    private void RemoveHotkeys(){if(hotkeySource!=null)foreach(int id in hotkeys)UnregisterHotKey(hotkeySource.Handle,id);hotkeys.Clear();}
    private IntPtr HotkeyMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)
    {
        if(msg!=0x0312||!hotkeys.Contains(wp.ToInt32()))return IntPtr.Zero;
        handled=true;switch(wp.ToInt32()){case 700:Navigate(-1);break;case 701:PlayPause_Click(this,new RoutedEventArgs());break;case 702:Navigate(1);break;}return IntPtr.Zero;
    }
    private void Window_KeyDown(object s,KeyEventArgs e)
    {
        if(e.OriginalSource is TextBox || e.OriginalSource is Slider)return;
        if(e.Key==Key.MediaPlayPause){PlayPause_Click(s,e);e.Handled=true;}
        else if(e.Key==Key.MediaNextTrack){Navigate(1);e.Handled=true;}
        else if(e.Key==Key.MediaPreviousTrack){Navigate(-1);e.Handled=true;}
    }
}
