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
    private readonly List<Slider> bands = [];
    private readonly HashSet<string> extensions = new(StringComparer.OrdinalIgnoreCase) { ".mp3",".wav",".aiff",".aif",".wma",".m4a",".aac",".flac" };
    public MainWindow()
    {
        InitializeComponent();
        state = LibraryState.Load();
        if (state.Gains.Length != 5) state.Gains = new float[5];
        for(int i=0;i<5;i++)
        {
            int band=i; var panel=new StackPanel { Margin=new Thickness(0,0,0,9) };
            var label=new TextBlock { Foreground=Brushes.White, Text=BandText(i) };
            var slider=new Slider { Minimum=-8, Maximum=8, Value=Math.Clamp(state.Gains[i],-8,8), TickFrequency=1, IsSnapToTickEnabled=true };
            slider.ValueChanged += (_,_)=> { state.Gains[band]=(float)slider.Value; label.Text=BandText(band); eq?.SetGains(state.Gains); Save(); };
            bands.Add(slider); panel.Children.Add(label); panel.Children.Add(slider); EqControls.Items.Add(panel);
        }
        online.MediaOpened += (_,_)=> { if(current?.Online==true) { onlineOpened=true; StatusText.Text="Онлайн"; UpdateTime(); } };
        online.MediaEnded += (_,_)=> { if(current?.Online==true) EndTrack(); };
        online.MediaFailed += (_,e)=> { if(current?.Online==true) PlaybackError(e.ErrorException.Message); };
        online.Volume=Volume.Value=Math.Clamp(state.Volume,0,1);
        ready=true;
        RefreshPlaylists(); Refresh();
        timer.Tick += (_,_)=>UpdateTime(); timer.Start();
        Closing += (_,_)=> { timer.Stop(); StopPlayback(); Save(); };
    }
    private string BandText(int i) => $"{Equalizer.Frequencies[i]:0} Гц   {state.Gains[i]:+0;-0;0} дБ";
    private void Save() { if(!ready)return; try {state.Save();} catch(Exception e) {StatusText.Text="Ошибка сохранения: "+e.Message;} }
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
        if(favoritesOnly) tracks=tracks.Where(t=>t.Favorite);
        if(activePlaylist!=null) tracks=activePlaylist.Paths.Select(p=>state.Tracks.FirstOrDefault(t=>Same(t.Path,p))).OfType<Track>();
        string query=SearchBox.Text.Trim();
        if(query.Length>0) tracks=tracks.Where(t=>t.Title.Contains(query,StringComparison.CurrentCultureIgnoreCase));
        visible=tracks.ToList();
        TrackList.ItemsSource=null; TrackList.ItemsSource=visible;
        if(selected!=null && visible.Contains(selected)) TrackList.SelectedItem=selected;
        CountText.Text=$"Треков: {visible.Count}";
        EmptyText.Visibility=visible.Count==0?Visibility.Visible:Visibility.Collapsed;
        EmptyText.Text=query.Length>0?"Ничего не найдено.":activePlaylist!=null?"В этом плейлисте пока нет треков.":"Добавь музыку с компьютера или перетащи файлы сюда.";
    }
    private static bool Same(string a,string b) => string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    private void All_Click(object s,RoutedEventArgs e) { activePlaylist=null; favoritesOnly=false; SectionTitle.Text="Моя музыка"; Refresh(); }
    private void Favorites_Click(object s,RoutedEventArgs e) { activePlaylist=null; favoritesOnly=true; SectionTitle.Text="Избранное"; Refresh(); }
    private void Playlist_Changed(object s,SelectionChangedEventArgs e)
    {
        if(!ready || PlaylistList.SelectedItem is not Playlist p)return;
        activePlaylist=p; favoritesOnly=false; SectionTitle.Text=p.Name; Refresh();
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
    private void Import(IEnumerable<string> paths)
    {
        int added=0;
        var known=new HashSet<string>(state.Tracks.Select(t=>t.Path),StringComparer.OrdinalIgnoreCase);
        foreach(var p in paths)
        {
            if(!extensions.Contains(Path.GetExtension(p))||!File.Exists(p)||!known.Add(p)) continue;
            state.Tracks.Add(new Track{Path=p,Title=Path.GetFileNameWithoutExtension(p)}); added++;
        }
        Save(); Refresh(); StatusText.Text=$"Добавлено: {added}";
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
            if(current==t){StopPlayback();current=null;NowPlaying.Text="Ничего не играет";UpdateTime();}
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
        StopPlayback();current=t;NowPlaying.Text=t.Title;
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
            playing=true;PlayButton.Content="Ⅱ";UpdateTime();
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
        if(current.Online?!onlineActive:output==null){Start(current);return;}
        if(current.Online)
        {if(playing)online.Pause();else online.Play();}
        else
        {if(playing)output?.Pause();else output?.Play();}
        playing=!playing;PlayButton.Content=playing?"Ⅱ":"▶";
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
    private void Shuffle_Click(object s,RoutedEventArgs e){shuffle=!shuffle;ShuffleButton.Background=shuffle?Brushes.DarkSlateBlue:Brushes.Transparent;StatusText.Text=shuffle?"Случайный порядок включён":"Случайный порядок выключен";}
    private void Repeat_Click(object s,RoutedEventArgs e){repeat=!repeat;RepeatButton.Background=repeat?Brushes.DarkSlateBlue:Brushes.Transparent;StatusText.Text=repeat?"Повтор включён":"Повтор выключен";}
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
    private void ResetEq_Click(object s,RoutedEventArgs e){foreach(var slider in bands)slider.Value=0;}
    private void Mini_Click(object s,RoutedEventArgs e)
    {
        if(!mini){oldWidth=ActualWidth;oldHeight=ActualHeight;WindowState=WindowState.Normal;Workspace.Visibility=Visibility.Collapsed;MinWidth=550;MinHeight=160;Width=620;Height=175;Topmost=true;MiniButton.Content="Развернуть";}
        else{Topmost=false;MinWidth=780;MinHeight=480;Width=Math.Max(780,oldWidth);Height=Math.Max(480,oldHeight);Workspace.Visibility=Visibility.Visible;MiniButton.Content="Мини-плеер";}
        mini=!mini;
    }
    private void Stream_Click(object s,RoutedEventArgs e)
    {
        if(!Uri.TryCreate(UrlBox.Text.Trim(),UriKind.Absolute,out var uri)||uri.Scheme!=Uri.UriSchemeHttps||!string.IsNullOrEmpty(uri.UserInfo)){StatusText.Text="Нужна прямая HTTPS-ссылка на разрешённое аудио.";return;}
        if(MessageBox.Show("Воспроизводи только аудио, на которое у тебя есть право доступа. Открыть ссылку?","Онлайн",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        var t=state.Tracks.FirstOrDefault(x=>Same(x.Path,uri.AbsoluteUri));
        if(t==null){string title=Uri.UnescapeDataString(uri.Segments.LastOrDefault()??"");t=new Track{Path=uri.AbsoluteUri,Title=string.IsNullOrWhiteSpace(title)||title=="/"?uri.Host:title,Online=true};state.Tracks.Add(t);}
        queue=[t];Save();Refresh();Start(t);
    }
    private void Musopen_Click(object s,RoutedEventArgs e)=>OpenWebsite("https://musopen.org/music/");
    private void Fma_Click(object s,RoutedEventArgs e)=>OpenWebsite("https://freemusicarchive.org/");
    private void OpenWebsite(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception ex){StatusText.Text=ex.Message;}}
    private void Window_KeyDown(object s,KeyEventArgs e)
    {
        if(e.OriginalSource is TextBox || e.OriginalSource is Slider)return;
        if(e.Key==Key.MediaPlayPause){PlayPause_Click(s,e);e.Handled=true;}
        else if(e.Key==Key.MediaNextTrack){Navigate(1);e.Handled=true;}
        else if(e.Key==Key.MediaPreviousTrack){Navigate(-1);e.Handled=true;}
    }
}
