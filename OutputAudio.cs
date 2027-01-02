using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NAudio.CoreAudioApi;
namespace SqMusic;
internal sealed class OutputControl:ISampleProvider
{
    private readonly ISampleProvider source;
    private int channel;
    public volatile float Volume=1;
    public volatile float Balance;
    public OutputControl(ISampleProvider source){this.source=source;}
    public WaveFormat WaveFormat=>source.WaveFormat;
    public int Read(float[] buffer,int offset,int count)
    {
        int n=source.Read(buffer,offset,count);
        int channels=WaveFormat.Channels;
        if(channels<=0)return n;
        float volume=Volume,balance=Balance;
        float left=volume*(balance>0?1-balance:1),right=volume*(balance<0?1+balance:1);
        // A read may end in the middle of a stereo frame. Keep the channel
        // phase between calls instead of treating every buffer as frame-aligned.
        for(int i=0;i<n;i++)
        {
            int currentChannel=(channel+i)%channels;
            float gain=channels==2?(currentChannel==0?left:right):volume;
            buffer[offset+i]*=gain;
        }
        channel=(channel+n)%channels;
        return n;
    }
}
internal sealed class RateDeclaredProvider:ISampleProvider
{
    private readonly ISampleProvider source;
    public WaveFormat WaveFormat{get;}
    public RateDeclaredProvider(ISampleProvider source,double speed)
    {
        this.source=source;
        double safeSpeed=double.IsFinite(speed)?Math.Clamp(speed,.5,2):1;
        double rate=source.WaveFormat.SampleRate*safeSpeed;
        if(!double.IsFinite(rate)||rate<1||rate>int.MaxValue)throw new ArgumentOutOfRangeException(nameof(speed));
        WaveFormat=WaveFormat.CreateIeeeFloatWaveFormat((int)Math.Round(rate),source.WaveFormat.Channels);
    }
    public int Read(float[] buffer,int offset,int count)=>source.Read(buffer,offset,count);
}
internal static class OutputAudio
{
    internal static ISampleProvider Speed(ISampleProvider source,double speed)
    {
        double safeSpeed=double.IsFinite(speed)?Math.Clamp(speed,.5,2):1;
        return Math.Abs(safeSpeed-1)<.001?source:new WdlResamplingSampleProvider(new RateDeclaredProvider(source,safeSpeed),source.WaveFormat.SampleRate);
    }
    internal static IWavePlayer Create(LibraryState state,out MMDevice? endpoint,bool forceWaveOut=false)
    {
        endpoint=null;int latency=state.AudioLatency is 80 or 150 or 300?state.AudioLatency:150;
        if(state.UseWasapi&&!forceWaveOut)
        {
            using var enumerator=new MMDeviceEnumerator();
            try{endpoint=string.IsNullOrWhiteSpace(state.WasapiDeviceId)?enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia):enumerator.GetDevice(state.WasapiDeviceId);}
            catch{endpoint=enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);}
            return new WasapiOut(endpoint,AudioClientShareMode.Shared,true,latency);
        }
        int device=-1;try{for(int i=0;i<WaveOut.DeviceCount;i++)if(!forceWaveOut&&WaveOut.GetCapabilities(i).ProductName==state.DeviceName){device=i;break;}}catch{}
        return new WaveOutEvent{DeviceNumber=device,DesiredLatency=latency,NumberOfBuffers=3,Volume=1};
    }
}
