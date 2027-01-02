using NAudio.Wave;
using NAudio.Dsp;
namespace SqMusic;
public sealed class Equalizer : ISampleProvider
{
    private readonly ISampleProvider source;
    private readonly object gate=new();
    private BiQuadFilter[][] filters=[];
    private int channel;
    public static readonly float[] Frequencies=[25,40,63,100,160,250,400,630,1000,1600,2500,4000,6300,10000,16000];
    private static readonly float[] OldTen=[31,62,125,250,500,1000,2000,4000,8000,16000];
    private static readonly float[] OldFive=[80,250,1000,4000,12000];
    private bool enabled;
    private float headroom=1;
    public WaveFormat WaveFormat=>source.WaveFormat;
    public Equalizer(ISampleProvider source,float[] gains,float bass=0){this.source=source;SetGains(gains,bass);}
    public static float[] UpgradeGains(float[]? old)
    {
        if(old==null)return new float[Frequencies.Length];
        var safe=old.Select(g=>float.IsFinite(g)?Math.Clamp(g,-8,8):0).ToArray();
        if(safe.Length==Frequencies.Length)return safe;
        var previous=safe.Length==OldTen.Length?OldTen:safe.Length==OldFive.Length?OldFive:null;
        if(previous==null)return new float[Frequencies.Length];
        return Frequencies.Select(f=>{
            int hi=Array.FindIndex(previous,x=>x>=f);
            if(hi<=0)return safe[hi<0?safe.Length-1:0];
            float mix=(float)(Math.Log(f/previous[hi-1])/Math.Log(previous[hi]/previous[hi-1]));
            return safe[hi-1]+(safe[hi]-safe[hi-1])*mix;
        }).ToArray();
    }
    public void SetGains(float[] gains,float bass=0)
    {
        gains=UpgradeGains(gains);bass=float.IsFinite(bass)?Math.Clamp(bass,0,8):0;
        var active=Frequencies.Select((f,i)=>(Frequency:f,Gain:gains[i])).Where(b=>b.Frequency<WaveFormat.SampleRate*.45f&&Math.Abs(b.Gain)>.01).ToArray();
        // Allocate only when settings change, not in the audio callback.
        var next=new BiQuadFilter[WaveFormat.Channels][];
        for(int c=0;c<next.Length;c++)
        {
            var bands=active.Select(b=>BiQuadFilter.PeakingEQ(WaveFormat.SampleRate,b.Frequency,2.1f,b.Gain)).ToList();
            if(bass>.01&&WaveFormat.SampleRate>200)bands.Add(BiQuadFilter.LowShelf(WaveFormat.SampleRate,Math.Min(100,WaveFormat.SampleRate*.4f),.8f,bass));
            next[c]=bands.ToArray();
        }
        var positive=active.Length==0?0:Math.Max(0,active.Max(b=>b.Gain));
        lock(gate){filters=next;enabled=next.Length>0&&next[0].Length>0;headroom=(float)Math.Pow(10,-(positive+bass)/20);}
    }
    public int Read(float[] buffer,int offset,int count)
    {
        int n=source.Read(buffer,offset,count);
        lock(gate)
        {
            int channels=WaveFormat.Channels;
            if(enabled&&channels>0&&filters.Length==channels)
            {
                for(int i=0;i<n;i++)
                {
                    int currentChannel=(channel+i)%channels;
                    float v=buffer[offset+i]*headroom;
                    foreach(var filter in filters[currentChannel])v=filter.Transform(v);
                    buffer[offset+i]=float.IsFinite(v)?v:0;
                }
            }
            // Keep the phase even while the EQ is bypassed, so enabling it
            // cannot swap left and right channels after a partial read.
            if(channels>0)channel=(channel+n)%channels;
        }
        return n;
    }
}
