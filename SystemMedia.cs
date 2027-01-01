using System.Windows.Threading;
using System.Windows.Media.Imaging;
using Windows.Media;
using Windows.Storage.Streams;
using System.IO;
namespace SqMusic;
internal sealed class SystemMedia:IDisposable
{
    private readonly SystemMediaTransportControls controls;
    private readonly Dispatcher dispatcher;
    private readonly Action<string,double> action;
    private Track? track;
    private string? title,artist,album;
    private BitmapSource? art;
    private InMemoryRandomAccessStream? thumbnail;
    private int revision;
    private bool disposed;
    private long lastTimeline;
    private MediaPlaybackStatus? lastStatus;
    internal SystemMedia(IntPtr hwnd,Dispatcher dispatcher,Action<string,double> action)
    {
        this.dispatcher=dispatcher;this.action=action;
        controls=SystemMediaTransportControlsInterop.GetForWindow(hwnd);
        controls.IsPlayEnabled=controls.IsPauseEnabled=controls.IsStopEnabled=true;
        controls.IsNextEnabled=controls.IsPreviousEnabled=true;
        controls.ButtonPressed+=ButtonPressed;controls.PlaybackPositionChangeRequested+=PositionRequested;
        controls.PlaybackStatus=MediaPlaybackStatus.Closed;controls.IsEnabled=false;
    }
    private void Dispatch(string command,double value=0){if(!disposed)dispatcher.BeginInvoke(new Action(()=>{if(!disposed)action(command,value);}));}
    private void ButtonPressed(SystemMediaTransportControls sender,SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        switch(args.Button){case SystemMediaTransportControlsButton.Play:Dispatch("play");break;case SystemMediaTransportControlsButton.Pause:Dispatch("pause");break;case SystemMediaTransportControlsButton.Stop:Dispatch("stop");break;case SystemMediaTransportControlsButton.Next:Dispatch("next");break;case SystemMediaTransportControlsButton.Previous:Dispatch("previous");break;}
    }
    private void PositionRequested(SystemMediaTransportControls sender,PlaybackPositionChangeRequestedEventArgs args)=>Dispatch("seek",args.RequestedPlaybackPosition.TotalSeconds);
    internal void Update(Track? selected,bool playing,bool opened,bool next,bool previous)
    {
        if(disposed)return;
        try
        {
            controls.IsEnabled=selected!=null;controls.IsNextEnabled=next;controls.IsPreviousEnabled=previous ;
            var status=selected==null?MediaPlaybackStatus.Closed:playing?MediaPlaybackStatus.Playing:opened?MediaPlaybackStatus.Paused:MediaPlaybackStatus.Stopped;
            if(lastStatus!=status){controls.PlaybackStatus=status;lastStatus=status;}
            if(track!=selected||title!=selected?.TitleLabel||artist!=selected?.ArtistLabel||album!=selected?.AlbumLabel||art!=selected?.Artwork)
            {
                track=selected;title=selected?.TitleLabel;artist=selected?.ArtistLabel;album=selected?.AlbumLabel;art=selected?.Artwork;
                UpdateMetadata(++revision);lastTimeline=0;
            }
        }catch{}
    }
    private async void UpdateMetadata(int token)
    {
        try
        {
            if(disposed)return;
            var display=controls.DisplayUpdater;display.ClearAll();thumbnail?.Dispose();thumbnail=null;
            if(track==null){display.Update();return;}
            display.Type=MediaPlaybackType.Music;display.MusicProperties.Title=title??"";display.MusicProperties.Artist=artist??"";display.MusicProperties.AlbumTitle=album??"";display.Update();
            if(art==null)return;
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(art));using var bytes=new MemoryStream();encoder.Save(bytes);
            var stream=new InMemoryRandomAccessStream();
            try
            {
                using(var writer=new DataWriter(stream)){writer.WriteBytes(bytes.ToArray());await writer.StoreAsync();writer.DetachStream();}
                if(disposed||token!=revision)return;
                stream.Seek(0);display.Thumbnail=RandomAccessStreamReference.CreateFromStream(stream);display.Update();thumbnail=stream;stream=null!;
            }
            finally{stream?.Dispose();}
        }catch{}
    }
    internal void Timeline(double position,double duration,bool force=false)
    {
        if(disposed||track==null||!double.IsFinite(duration)||duration<=0)return;
        long now=Environment.TickCount64;if(!force&&now-lastTimeline<5000)return;lastTimeline=now;
        try
        {
            var end=TimeSpan.FromSeconds(Math.Clamp(duration,0,86400));var pos=TimeSpan.FromSeconds(Math.Clamp(double.IsFinite(position)?position:0,0,end.TotalSeconds));
            controls.UpdateTimelineProperties(new SystemMediaTransportControlsTimelineProperties{StartTime=TimeSpan.Zero,MinSeekTime=TimeSpan.Zero,EndTime=end,MaxSeekTime=end,Position=pos});
        }catch{}
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;revision++;
        try{controls.ButtonPressed-=ButtonPressed;controls.PlaybackPositionChangeRequested-=PositionRequested;controls.PlaybackStatus=MediaPlaybackStatus.Closed;controls.IsEnabled=false;controls.DisplayUpdater.ClearAll();controls.DisplayUpdater.Update();}catch{}
        thumbnail?.Dispose();thumbnail=null;
    }
}
