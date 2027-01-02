using NAudio.Wave;
namespace SqMusic;
// A bounded, gated RMS estimate; not LUFS, ReplayGain or true-peak analysis.
public static class AudioLevel
{
    public static float GainDb(double rms,double peak)
    {
        if(rms<.0001||!double.IsFinite(rms)||!double.IsFinite(peak))return 0;
        var desired=20*Math.Log10(Math.Pow(10,-18.0/20)/rms);
        var peakLimit=peak>.0001?20*Math.Log10(.95/peak):6;
        return (float)Math.Clamp(Math.Min(desired,peakLimit),-12,6);
    }
    internal static double GatedRms(IEnumerable<double> powers)
    {
        var values=powers.Where(p=>double.IsFinite(p)&&p>=0).ToArray();
        if(values.Length==0)return 0;
        // Exclude silence and segments more than 20 dB below the strongest.
        var gate=Math.Max(1e-8,values.Max()*.01);
        var audible=values.Where(p=>p>=gate).ToArray();
        return audible.Length==0?0:Math.Sqrt(audible.Average());
    }
    public static float Scan(string path,CancellationToken cancel)
    {
        using var r=new AudioFileReader(path);double duration=r.TotalTime.TotalSeconds;
        if(duration<=0)return 0;
        int channels=r.WaveFormat.Channels;int target=r.WaveFormat.SampleRate*channels;
        var buffer=new float[Math.Max(channels,Math.Min(8192,target)/channels*channels)];
        var power=new List<double>();double peak=0;int segments=Math.Clamp((int)(duration/12)+1,1,16);
        for(int i=0;i<segments;i++)
        {
            cancel.ThrowIfCancellationRequested();double sum=0;long total=0;
            r.CurrentTime=TimeSpan.FromSeconds(Math.Max(0,(duration-1)*(i+.5)/segments));
            int left=target;
            while(left>0)
            {
                cancel.ThrowIfCancellationRequested();int read=r.Read(buffer,0,Math.Min(left,buffer.Length));if(read==0)break;
                for(int j=0;j<read;j++){double x=buffer[j];if(!double.IsFinite(x))continue;sum+=x*x;peak=Math.Max(peak,Math.Abs(x));total++;}
                left-=read;
            }
            if(total>0)power.Add(sum/total);
        }
        return GainDb(GatedRms(power),peak);
    }
}
public sealed class GainProvider : ISampleProvider
{
    private readonly ISampleProvider source;
    private float current=1;
    private volatile float target=1;
    private int channel;
    public GainProvider(ISampleProvider source)=>this.source=source;
    public WaveFormat WaveFormat=>source.WaveFormat;
    public void SetDb(float db)=>target=float.IsFinite(db)?(float)Math.Pow(10,Math.Clamp(db,-12,6)/20):1;
    public int Read(float[] buffer,int offset,int count)
    {
        int n=source.Read(buffer,offset,count),channels=WaveFormat.Channels;
        if(channels<=0)return n;
        float step=1f/Math.Max(1,WaveFormat.SampleRate/8);
        for(int i=0;i<n;i++)
        {
            int currentChannel=(channel+i)%channels;
            // Update gain once per frame, including when a read starts or
            // ends between the left and right channel.
            if(currentChannel==0)current+=Math.Clamp(target-current,-step,step);
            buffer[offset+i]*=current;
        }
        channel=(channel+n)%channels;
        return n;
    }
}
internal sealed class PeakLimiter : ISampleProvider
{
    internal const float Ceiling=.97f;
    private readonly ISampleProvider source;
    private readonly float release;
    private float gain=1;
    public WaveFormat WaveFormat=>source.WaveFormat;
    internal PeakLimiter(ISampleProvider source){this.source=source;release=1f/(Math.Max(1,WaveFormat.SampleRate)*.12f);}
    public int Read(float[] buffer,int offset,int count)
    {
        var n=source.Read(buffer,offset,count);var channels=WaveFormat.Channels;
        for(int i=0;i<n;i+=channels)
        {
            int frame=Math.Min(channels,n-i);float peak=0;
            for(int c=0;c<frame;c++){ref float v=ref buffer[offset+i+c];if(!float.IsFinite(v))v=0;peak=Math.Max(peak,Math.Abs(v));}
            float target=peak>Ceiling?Ceiling/peak:1;
            gain=Math.Min(target,gain+release); // linked channels, immediate attack, gentle recovery
            for(int c=0;c<frame;c++)buffer[offset+i+c]=Math.Clamp(buffer[offset+i+c]*gain,-Ceiling,Ceiling);
        }
        return n;
    }
}
