using NAudio.Wave;
namespace SqMusic;
internal enum RepeatMode { Off, One, All }
internal static class RepeatNavigation
{
    internal static RepeatMode Migrate(int mode,bool old)=>mode is >=0 and <=2?(RepeatMode)mode:old?RepeatMode.One:RepeatMode.Off;
    internal static (int Index,int Skipped) Next(int count,int current,int direction,bool wrap,Func<int,bool> available)
    {
        if(count<=0)return (-1,0);
        int step=direction<0?-1:1, next=current<0?0:current+step,skipped=0;
        for(int tried=0;tried<count;tried++,next+=step)
        {
            if(next<0||next>=count){if(!wrap)break;next=next<0?count-1:0;}
            if(available(next))return (next,skipped);
            skipped++;
        }
        return (-1,skipped);
    }
    internal static bool ValidRange(double a,double b,double duration)=>double.IsFinite(a)&&double.IsFinite(b)&&double.IsFinite(duration)&&a>=0&&b-a>=1&&b<=duration;
}
// Reads only up to the segment end, seeks, and fills the remainder of the
// current audio buffer. Decoder seek granularity may vary by file format.
internal sealed class SegmentLoopProvider:ISampleProvider
{
    private readonly ISampleProvider source;
    private readonly Func<long> positionFrames;
    private readonly Action<long> seekFrames;
    private readonly object gate=new();
    private long? begin,end;
    public WaveFormat WaveFormat=>source.WaveFormat;
    internal SegmentLoopProvider(AudioFileReader reader):this(reader,()=>reader.Position/reader.WaveFormat.BlockAlign,frame=>reader.Position=frame*reader.WaveFormat.BlockAlign){}
    internal SegmentLoopProvider(ISampleProvider source,Func<long> positionFrames,Action<long> seekFrames){this.source=source;this.positionFrames=positionFrames;this.seekFrames=seekFrames;}
    internal void SetRange(double? a,double? b)
    {
        lock(gate)
        {
            if(a==null||b==null||!RepeatNavigation.ValidRange(a.Value,b.Value,double.MaxValue)){begin=end=null;return;}
            begin=(long)Math.Round(a.Value*WaveFormat.SampleRate);end=(long)Math.Round(b.Value*WaveFormat.SampleRate);
        }
    }
    internal void Seek(double seconds){lock(gate)seekFrames((long)Math.Round(Math.Max(0,seconds)*WaveFormat.SampleRate));}
    public int Read(float[] buffer,int offset,int count)
    {
        lock(gate)
        {
            if(begin is not long a||end is not long b)return source.Read(buffer,offset,count);
            int channels=WaveFormat.Channels,written=0,empty=0;count-=count%channels;
            while(written<count)
            {
                long pos=positionFrames();
                if(pos<a||pos>=b){seekFrames(a);pos=positionFrames();}
                if(pos>=b)return written;
                int wanted=(int)Math.Min(count-written,(b-pos)*channels);
                if(wanted<=0)return written;
                int n=source.Read(buffer,offset+written,wanted);
                if(n<=0){if(++empty>1)return written;seekFrames(a);continue;}
                empty=0;written+=n;
            }
            return written;
        }
    }
}
