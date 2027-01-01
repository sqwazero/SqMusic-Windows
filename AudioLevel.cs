using NAudio.Wave;
namespace SqMusic;
// A bounded, approximate RMS scan (not a LUFS or ReplayGain measurement).
public static class AudioLevel
{
    public static float GainDb(double rms,double peak)
    {
        if(rms<.0001||!double.IsFinite(rms)||!double.IsFinite(peak))return 0;
        var desired=20*Math.Log10(Math.Pow(10,-18.0/20)/rms);
        var peakLimit=peak>.0001?20*Math.Log10(.95/peak):6;
        return (float)Math.Clamp(Math.Min(desired,peakLimit),-12,6);
    }
    public static float Scan(string path,CancellationToken cancel)
    {
        using var r=new AudioFileReader(path);double duration=r.TotalTime.TotalSeconds;
        if(duration<=0)return 0;
        int channels=r.WaveFormat.Channels;int target=r.WaveFormat.SampleRate*channels;
        var buffer=new float[Math.Max(channels,Math.Min(8192,target)/channels*channels)];double sum=0,peak=0;long total=0;
        int segments=Math.Clamp((int)(duration/12)+1,1,10);
        for(int i=0;i<segments;i++)
        {
            cancel.ThrowIfCancellationRequested();
            r.CurrentTime=TimeSpan.FromSeconds(Math.Max(0,(duration-1)*(i+.5)/segments));
            int left=target;
            while(left>0)
            {
                cancel.ThrowIfCancellationRequested();int read=r.Read(buffer,0,Math.Min(left,buffer.Length));if(read==0)break;
                for(int j=0;j<read;j++){double x=buffer[j];if(!double.IsFinite(x))continue;sum+=x*x;peak=Math.Max(peak,Math.Abs(x));total++;}
                left-=read;
            }
        }
        return total==0?0:GainDb(Math.Sqrt(sum/total),peak);
    }
}
public sealed class GainProvider : ISampleProvider
{
    private readonly ISampleProvider source;
    private float current=1;
    private volatile float target=1;
    public GainProvider(ISampleProvider source)=>this.source=source;
    public WaveFormat WaveFormat=>source.WaveFormat;
    public void SetDb(float db)=>target=(float)Math.Pow(10,Math.Clamp(db,-12,6)/20);
    public int Read(float[] buffer,int offset,int count)
    {
        int n=source.Read(buffer,offset,count);
        float step=1f/Math.Max(1,WaveFormat.SampleRate*WaveFormat.Channels/8);
        for(int i=0;i<n;i++)
        {
            current+=Math.Clamp(target-current,-step,step);
            buffer[offset+i]=Math.Clamp(buffer[offset+i]*current,-1f,1f);
        }
        return n;
    }
}
