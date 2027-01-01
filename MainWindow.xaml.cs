using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
namespace SqMusic;
public partial class MainWindow : Window
{
    private LibraryState state = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly MediaPlayer online = new();
    private AudioFileReader? reader;
    private WaveOutEvent? output;
    private Equalizer? eq;
    private Track? current;
    private Playlist? activePlaylist;
    private List<Track> queue = [];
    private List<Track> visible = [];
    private bool ready, favoritesOnly, shuffle, repeat, playing, seeking, updating, mini;
    private bool onlineOpened, onlineActive;
    private int generation;
    private double oldWidth, oldHeight;
    private bool homeView=true, focusMode;
    private readonly string? previewDir=Environment.GetCommandLineArgs().SkipWhile(a=>a!="--preview").Skip(1).FirstOrDefault();
    private double resumePosition;
    private EqualizerWindow? equalizerWindow;
    private readonly HashSet<string> extensions = new(StringComparer.OrdinalIgnoreCase) { ".mp3",".wav",".aiff",".aif",".wma",".m4a",".aac",".flac" };
    public MainWindow()
    {
        InitializeComponent();
        state = previewDir==null?LibraryState.Load():new LibraryState();
        if (state.Gains.Length != 5) state.Gains = new float[5];
        online.MediaOpened += (_,_)=> { if(current?.Online==true) { onlineOpened=true; StatusText.Text="Онлайн"; UpdateTime(); } };
        online.MediaEnded += (_,_)=> { if(current?.Online==true) EndTrack(); };
        online.MediaFailed += (_,e)=> { if(current?.Online==true) PlaybackError(e.ErrorException.Message); };
        online.Volume=Volume.Value=Math.Clamp(state.Volume,0,1);
        ready=true;
        shuffle=state.Shuffle;repeat=state.Repeat;
        ShuffleButton.Foreground=shuffle?(Brush)FindResource("Accent"):Brushes.White;
        RepeatButton.Foreground=repeat?(Brush)FindResource("Accent"):Brushes.White;
        queue=state.Queue.Select(p=>state.Tracks.FirstOrDefault(t=>Same(t.Path,p))).OfType<Track>().ToList();
        current=state.Tracks.FirstOrDefault(t=>Same(t.Path,state.CurrentPath??""));
        resumePosition=state.CurrentPosition;
        RefreshPlaylists(); Refresh(); UpdateNowPlaying(); UpdateQueue();
        Loaded+=async (_,_)=>{if(previewDir!=null)await RunPreview(previewDir);else await LoadMetadata(state.Tracks.ToList());};
        timer.Tick += (_,_)=>UpdateTime(); timer.Start();
        Closing += (_,_)=> { timer.Stop(); SavePlayback(); StopPlayback(); Save(); };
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
                var bitmap=new System.Windows.Media.Imaging.DrawingImage(art);bitmap.Freeze();
                var visual=new DrawingVisual();using(var dc=visual.RenderOpen())dc.DrawImage(bitmap,new Rect(0,0,240,240));
                var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(240,240,96,96,PixelFormats.Pbgra32);bmp.Render(visual);bmp.Freeze();
                state.Tracks.Add(new Track{Path="preview:"+i,Title=titles[i],Artist="Sq Music · демо",Album=i%2==0?"Свет и тень":"Моменты",Length=180+i*17,Artwork=bmp,LastPlayed=DateTime.UtcNow.AddMinutes(-i)});
            }
            current=state.Tracks[0];queue=state.Tracks.ToList();Refresh();UpdateQueue();UpdateNowPlaying();StatusText.Text="Sq Music · демонстрационные данные";
            Seek.Maximum=240;Seek.Value=84;Elapsed.Text="1:24";Duration.Text="4:00";timer.Stop();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            Capture(Path.Combine(dir,"SqMusic-0.2-main.png"));
            Focus_Click(this,new RoutedEventArgs());await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            Capture(Path.Combine(dir,"SqMusic-0.2-focus.png"));
            Close();
        }
        catch(Exception e){File.WriteAllText(Path.Combine(dir,"preview-error.txt"),e.ToString());Close();}
    }
    private void Capture(string path)
    {
        UpdateLayout();var target=new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
        target.Render(this);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(target));using var fs=File.Create(path);encoder.Save(fs);
    }
    private async Task LoadMetadata(List<Track> tracks)
    {
        // Sequential background work avoids overwhelming slower disks.
        var candidates=tracks.Where(t=>!t.Online&&File.Exists(t.Path)).ToList();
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
        state.CurrentPosition=reader!=null||onlineOpened?PositionSeconds():resumePosition;
        state.Shuffle=shuffle;state.Repeat=repeat;Save();
    }
    private void UpdateNowPlaying()
    {
        NowPlaying.Text=current?.Title??"Ничего не играет";
        HeroTitle.Text=FocusTitle.Text=current?.Title??"Выбери музыку";
        HeroArtist.Text=FocusArtist.Text=current?.ArtistLabel??"Твоя медиатека";
        HeroArt.Source=FocusArt.Source=BarArt.Source=current?.Artwork;
    }
    private void UpdateQueue(){QueueList.ItemsSource=null;QueueList.ItemsSource=queue;QueueList.SelectedItem=current;}
    private void Home_Click(object s,RoutedEventArgs e){homeView=true;activePlaylist=null;favoritesOnly=false;SectionTitle.Text="Главная";Refresh();}
    private void Minimize_Click(object s,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    private void Maximize_Click(object s,RoutedEventArgs e){if(!mini)WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
    private void Close_Click(object s,RoutedEventArgs e)=>Close();
    private void Focus_Click(object s,RoutedEventArgs e){focusMode=!focusMode;FocusPanel.Visibility=focusMode?Visibility.Visible:Visibility.Collapsed;}
    private void OpenEq_Click(object s,RoutedEventArgs e)
    {
        if(equalizerWindow!=null){equalizerWindow.Activate();return;}
        equalizerWindow=new EqualizerWindow(state.Gains,gains=>{state.Gains=gains;eq?.SetGains(gains);Save();}){Owner=this};
        equalizerWindow.Closed+=(_,_)=>equalizerWindow=null;equalizerWindow.Show();
    }
    private void Queue_DoubleClick(object s,MouseButtonEventArgs e){if(QueueList.SelectedItem is Track t)Start(t);}
    private void Online_Click(object s,RoutedEventArgs e)
    {
        var w=new OnlineWindow(){Owner=this};
        if(w.ShowDialog()==true && w.SelectedUrl!=null)OpenStream(w.SelectedUrl,w.SelectedTitle,w.SelectedArtist);
    }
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
        if(activePlaylist!=null) tracks=activePlaylist.Paths.Select(p=>state.Tracks.FirstOrDefault(t=>Same(t.Path,p))).OfType<Track>();
        string query=SearchBox.Text.Trim();
        SearchHint.Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
        if(query.Length>0) tracks=tracks.Where(t=>t.Title.Contains(query,StringComparison.CurrentCultureIgnoreCase)||t.Artist.Contains(query,StringComparison.CurrentCultureIgnoreCase)||t.Album.Contains(query,StringComparison.CurrentCultureIgnoreCase));
        visible=tracks.ToList();
        TrackList.ItemsSource=null; TrackList.ItemsSource=visible;
        if(selected!=null && visible.Contains(selected)) TrackList.SelectedItem=selected;
        CountText.Text=$"Треков: {visible.Count}";
        EmptyPanel.Visibility=visible.Count==0?Visibility.Visible:Visibility.Collapsed;
        ListCaption.Text=homeView&&query.Length==0?"НЕДАВНО ПРОСЛУШАННОЕ И МЕДИАТЕКА":"ТРЕКИ";
        HomeNav.Background=homeView?(Brush)new BrushConverter().ConvertFrom("#393048")!:Brushes.Transparent;
        AllNav.Background=!homeView&&!favoritesOnly&&activePlaylist==null?(Brush)new BrushConverter().ConvertFrom("#393048")!:Brushes.Transparent;
        FavNav.Background=favoritesOnly?(Brush)new BrushConverter().ConvertFrom("#393048")!:Brushes.Transparent;
        EmptyText.Text=query.Length>0?"Ничего не найдено.":activePlaylist!=null?"В этом плейлисте пока нет треков.":"Добавь музыку с компьютера или перетащи файлы сюда.";
    }
    private static bool Same(string a,string b) => string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    private void All_Click(object s,RoutedEventArgs e) { homeView=false; activePlaylist=null; favoritesOnly=false; SectionTitle.Text="Моя музыка"; Refresh(); }
    private void Favorites_Click(object s,RoutedEventArgs e) { homeView=false; activePlaylist=null; favoritesOnly=true; SectionTitle.Text="Избранное"; Refresh(); }
    private void Playlist_Changed(object s,SelectionChangedEventArgs e)
    {
        if(!ready || PlaylistList.SelectedItem is not Playlist p)return;
        homeView=false; activePlaylist=p; favoritesOnly=false; SectionTitle.Text=p.Name; Refresh();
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
        string name=PlaylistName.Text.Trim();
        if(name.Length==0){StatusText.Text="Введи название плейлиста.";return;}
        if(state.Playlists.Any(p=>Same(p.Name,name))){StatusText.Text="Такой плейлист уже есть.";return;}
        var p=new Playlist{Name=name};state.Playlists.Add(p);PlaylistName.Clear();RefreshPlaylists();PlaylistList.SelectedItem=p;Save();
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
        else
        {
            if(MessageBox.Show("Убрать трек из медиатеки? Сам файл не будет удалён.","Sq Music",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            state.Tracks.Remove(t);foreach(var p in state.Playlists)p.Paths.RemoveAll(x=>Same(x,t.Path));queue.Remove(t);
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
    private void Start(Track t)
    {
        StopPlayback();current=t;t.LastPlayed=DateTime.UtcNow;UpdateNowPlaying();UpdateQueue();resumePosition=0;
        try
        {
            if(t.Online)
            {
                onlineOpened=false;onlineActive=true;online.Open(new Uri(t.Path));online.Volume=Volume.Value;online.Play();StatusText.Text="Подключение…";
            }
            else
            {
                if(!File.Exists(t.Path))throw new FileNotFoundException("Файл перемещён или удалён.");
                reader=new AudioFileReader(t.Path);
                eq=new Equalizer(reader,state.Gains);
                var device=new WaveOutEvent{DesiredLatency=150,NumberOfBuffers=3,Volume=(float)Volume.Value};
                output=device; int token=generation;
                device.PlaybackStopped+=(_,e)=>Dispatcher.BeginInvoke(new Action(()=>
                {
                    if(token!=generation||output!=device)return;
                    if(e.Exception!=null)PlaybackError(e.Exception.Message);else EndTrack();
                }));
                device.Init(eq.ToWaveProvider());device.Play();StatusText.Text="Локальный файл";
            }
            playing=true;PlayButton.Content="Ⅱ";UpdateTime();SavePlayback();
        }
        catch(Exception ex){PlaybackError(ex.Message);}
    }
    private void PlaybackError(string message)
    {
        StopPlayback();StatusText.Text="Ошибка: "+message;UpdateTime();
    }
    private void StopPlayback()
    {
        generation++;playing=false;onlineOpened=false;onlineActive=false;
        var old=output;output=null;
        if(old!=null){try{old.Stop();}finally{old.Dispose();}}
        reader?.Dispose();reader=null;eq=null;
        online.Close();PlayButton.Content="▶";
    }
    private void PlayPause_Click(object s,RoutedEventArgs e)
    {
        if(current==null){PlaySelection();return;}
        if(current.Online?!onlineActive:output==null){double pos=resumePosition;Start(current);if(reader!=null&&pos>0)ApplySeek(pos);return;}
        if(current.Online)
        {if(playing)online.Pause();else online.Play();}
        else
        {if(playing)output?.Pause();else output?.Play();}
        playing=!playing;PlayButton.Content=playing?"Ⅱ":"▶";SavePlayback();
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
    {if(!ready)return;state.Volume=e.NewValue;if(output!=null)output.Volume=(float)e.NewValue;online.Volume=e.NewValue;Save();}
    private double TotalSeconds()=>reader?.TotalTime.TotalSeconds??(onlineOpened&&online.NaturalDuration.HasTimeSpan?online.NaturalDuration.TimeSpan.TotalSeconds:0);
    private double PositionSeconds()=>reader?.CurrentTime.TotalSeconds??(onlineOpened?online.Position.TotalSeconds:0);
    private static string Format(double sec)=>TimeSpan.FromSeconds(Math.Max(0,sec)).ToString(sec>=3600?@"h\:mm\:ss":@"m\:ss");
    private void UpdateTime()
    {
        if(seeking)return;
        double total=TotalSeconds(), pos=PositionSeconds();updating=true;
        Seek.IsEnabled=total>0;Seek.Maximum=Math.Max(total,1);Seek.Value=Math.Clamp(pos,0,Seek.Maximum);
        Elapsed.Text=Format(pos);Duration.Text=total>0?Format(total):current?.Online==true?"Эфир":"0:00";updating=false;
    }
    private void Seek_Down(object s,MouseButtonEventArgs e)=>seeking=true;
    private void Seek_Up(object s,MouseButtonEventArgs e){seeking=false;ApplySeek(Seek.Value);}
    private void Seek_Changed(object s,RoutedPropertyChangedEventArgs<double> e){if(ready&&!updating&&!seeking)ApplySeek(e.NewValue);}
    private void ApplySeek(double seconds)
    {
        if(TotalSeconds()<=0)return;
        var time=TimeSpan.FromSeconds(Math.Clamp(seconds,0,TotalSeconds()));
        if(reader!=null)reader.CurrentTime=time;else if(onlineOpened)online.Position=time;
    }
    
    private void Mini_Click(object s,RoutedEventArgs e)
    {
        if(!mini){oldWidth=ActualWidth;oldHeight=ActualHeight;WindowState=WindowState.Normal;Workspace.Visibility=Visibility.Collapsed;MinWidth=660;MinHeight=150;Width=700;Height=170;Topmost=true;MiniButton.Content="Развернуть";}
        else{Topmost=false;MinWidth=880;MinHeight=540;Width=Math.Max(880,oldWidth);Height=Math.Max(540,oldHeight);Workspace.Visibility=Visibility.Visible;MiniButton.Content="Мини-плеер";}
        mini=!mini;
    }
    private void OpenStream(string url,string title,string artist)
    {
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri)||uri.Scheme!=Uri.UriSchemeHttps||!string.IsNullOrEmpty(uri.UserInfo)){StatusText.Text="Нужна прямая HTTPS-ссылка.";return;}
        var t=state.Tracks.FirstOrDefault(x=>Same(x.Path,uri.AbsoluteUri));
        if(t==null){string fallback=Uri.UnescapeDataString(uri.Segments.LastOrDefault()??"");t=new Track{Path=uri.AbsoluteUri,Title=string.IsNullOrWhiteSpace(title)?(string.IsNullOrWhiteSpace(fallback)?uri.Host:fallback):title,Artist=artist,Online=true};state.Tracks.Add(t);}
        queue=[t];Save();Refresh();Start(t);
    }
    private void Window_KeyDown(object s,KeyEventArgs e)
    {
        if(e.OriginalSource is TextBox || e.OriginalSource is Slider)return;
        if(e.Key==Key.MediaPlayPause){PlayPause_Click(s,e);e.Handled=true;}
        else if(e.Key==Key.MediaNextTrack){Navigate(1);e.Handled=true;}
        else if(e.Key==Key.MediaPreviousTrack){Navigate(-1);e.Handled=true;}
    }
}
