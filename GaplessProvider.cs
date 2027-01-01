using NAudio.Wave;
namespace SqMusic;
// A single output stream; the next compatible provider fills the remainder of
// the same output buffer. Ownership of readers is handled by MainWindow.
internal sealed class GaplessProvider:ISampleProvider
{
    private ISampleProvider current;
    private ISampleProvider? next;
    private Action? onSwitch;
    private readonly object gate=new();
    public WaveFormat WaveFormat{get;}
    public GaplessProvider(ISampleProvider source){current=source;WaveFormat=source.WaveFormat;}
    public bool TryQueue(ISampleProvider provider,Action switched)
    {
        lock(gate)
        {
            if(next!=null||!WaveFormat.Equals(provider.WaveFormat))return false;
            next=provider;onSwitch=switched;return true;
        }
    }
    public bool CancelQueued()
    {
        lock(gate){if(next==null)return false;next=null;onSwitch=null;return true;}
    }
    public int Read(float[] buffer,int offset,int count)
    {
        lock(gate)
        {
            int read=current.Read(buffer,offset,count);
            if(read<count&&next!=null)
            {
                current=next;next=null;var callback=onSwitch;onSwitch=null;callback?.Invoke();
                read+=current.Read(buffer,offset+read,count-read);
            }
            return read;
        }
    }
}
