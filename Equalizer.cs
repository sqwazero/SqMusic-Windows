using NAudio.Wave;
using NAudio.Dsp;
namespace SqMusic;
// A five-band peaking EQ with a fixed headroom allowance.
public sealed class Equalizer : ISampleProvider
{
    private readonly ISampleProvider source;
    private readonly object gate = new();
    private BiQuadFilter[,] filters;
    public static readonly float[] Frequencies = [80, 250, 1000, 4000, 12000];
    private bool enabled;
    private float headroom = 1;
    public WaveFormat WaveFormat => source.WaveFormat;
    public Equalizer(ISampleProvider source, float[] gains)
    {
        this.source = source;
        filters = new BiQuadFilter[WaveFormat.Channels,Frequencies.Length];
        SetGains(gains);
    }
    public void SetGains(float[] gains)
    {
        lock(gate)
        {
            enabled = gains.Any(g => Math.Abs(g) > .01);
            headroom = (float)Math.Pow(10, -Math.Max(0,gains.Sum(g => Math.Max(0,g)))/20);
            for (int c=0;c<WaveFormat.Channels;c++)
                for(int b=0;b<Frequencies.Length;b++)
                    filters[c,b] = BiQuadFilter.PeakingEQ(WaveFormat.SampleRate, Math.Min(Frequencies[b],WaveFormat.SampleRate*.45f), 1f, gains[b]);
        }
    }
    public int Read(float[] buffer,int offset,int count)
    {
        int n = source.Read(buffer,offset,count);
        lock(gate)
        {
            if(!enabled) return n;
            for(int i=0;i<n;i++)
            {
                float v=buffer[offset+i]*headroom;
                for(int b=0;b<Frequencies.Length;b++) v=filters[i%WaveFormat.Channels,b].Transform(v);
                buffer[offset+i]=Math.Clamp(v,-1f,1f);
            }
        }
        return n;
    }
}
