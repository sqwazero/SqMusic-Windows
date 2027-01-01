using NAudio.Wave;
using NAudio.Dsp;
namespace SqMusic;
public sealed class Equalizer : ISampleProvider
{
    private readonly ISampleProvider source;
    private readonly object gate=new();
    private BiQuadFilter[,] filters;
    public static readonly float[] Frequencies=[31,62,125,250,500,1000,2000,4000,8000,16000];
    private static readonly float[] Previous=[80,250,1000,4000,12000];
    private bool enabled;
    private float headroom=1;
    public WaveFormat WaveFormat=>source.WaveFormat;
    public Equalizer(ISampleProvider source,float[] gains,float bass=0)
    {
        this.source=source;filters=new BiQuadFilter[WaveFormat.Channels,Frequencies.Length+1];SetGains(gains,bass);
    }
    public static float[] UpgradeGains(float[]? old)
    {
        if(old?.Length==Frequencies.Length)return old.Select(g=>float.IsFinite(g)?Math.Clamp(g,-8,8):0).ToArray();
        if(old?.Length!=Previous.Length)return new float[Frequencies.Length];
        return Frequencies.Select(f=>
        {
            int hi=Array.FindIndex(Previous,x=>x>=f);
            if(hi<=0)return Math.Clamp(old[hi<0?old.Length-1:0],-8,8);
            float mix=(float)(Math.Log(f/Previous[hi-1])/Math.Log(Previous[hi]/Previous[hi-1]));
            return Math.Clamp(old[hi-1]+(old[hi]-old[hi-1])*mix,-8,8);
        }).ToArray();
    }
    public void SetGains(float[] gains,float bass=0)
    {
        gains=UpgradeGains(gains);bass=Math.Clamp(bass,0,6);
        lock(gate)
        {
            enabled=bass>.01||gains.Any(g=>Math.Abs(g)>.01);
            // Reserve headroom for positive EQ, with a final limiter.
            headroom=(float)Math.Pow(10,-(Math.Max(0,gains.Max())+bass)/20);
            for(int c=0;c<WaveFormat.Channels;c++)
            {
                for(int b=0;b<Frequencies.Length;b++)
                    filters[c,b]=BiQuadFilter.PeakingEQ(WaveFormat.SampleRate,Math.Min(Frequencies[b],WaveFormat.SampleRate*.45f),1f,gains[b]);
                filters[c,Frequencies.Length]=BiQuadFilter.PeakingEQ(WaveFormat.SampleRate,Math.Min(85,WaveFormat.SampleRate*.45f),.7f,bass);
            }
        }
    }
    public int Read(float[] buffer,int offset,int count)
    {
        int n=source.Read(buffer,offset,count);
        lock(gate)
        {
            if(!enabled)return n;
            for(int i=0;i<n;i++)
            {
                float v=buffer[offset+i]*headroom;
                for(int b=0;b<=Frequencies.Length;b++)v=filters[i%WaveFormat.Channels,b].Transform(v);
                buffer[offset+i]=Math.Clamp(v,-1f,1f);
            }
        }
        return n;
    }
}
