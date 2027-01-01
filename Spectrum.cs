using NAudio.Wave;
using System.Windows;
using System.Windows.Media;
namespace SqMusic;
// A bounded PCM tap; never performs FFT or allocates on the audio thread.
public sealed class SpectrumTap : ISampleProvider
{
    private readonly ISampleProvider source;
    private readonly float[] ring=new float[2048];
    private readonly object gate=new();
    private int write,filled;
    public volatile bool Enabled=true;
    public WaveFormat WaveFormat=>source.WaveFormat;
    public SpectrumTap(ISampleProvider source)=>this.source=source;
    public int Read(float[] buffer,int offset,int count)
    {
        int n=source.Read(buffer,offset,count);
        if(!Enabled)return n;
        int channels=WaveFormat.Channels;
        lock(gate)
        {
            for(int i=0;i+channels<=n;i+=channels)
            {
                float mono=0;for(int c=0;c<channels;c++)mono+=buffer[offset+i+c];
                ring[write]=mono/channels;write=(write+1)%ring.Length;filled=Math.Min(ring.Length,filled+1);
            }
        }
        return n;
    }
    public float[] Snapshot()
    {
        var samples=new float[ring.Length];
        lock(gate)
        {
            int start=(write-filled+ring.Length)%ring.Length;
            for(int i=0;i<filled;i++)samples[ring.Length-filled+i]=ring[(start+i)%ring.Length];
        }
        return SpectrumMath.Bands(samples,WaveFormat.SampleRate);
    }
}
public static class SpectrumMath
{
    public const int BandCount=24;
    internal static double BandEdge(int i,int sampleRate)=>50*Math.Pow(Math.Max(1.1,Math.Min(18000,sampleRate*.48)/50),(double)i/BandCount);
    public static float[] Bands(float[] samples,int sampleRate)
    {
        int n=samples.Length;
        if(n<4||(n&(n-1))!=0||sampleRate<=0)return new float[BandCount];
        var r=new double[n];var im=new double[n];
        for(int i=0;i<n;i++)r[i]=samples[i]*(.5-.5*Math.Cos(2*Math.PI*i/(n-1)));
        for(int i=1,j=0;i<n;i++)
        {
            int bit=n>>1;for(;(j&bit)!=0;bit>>=1)j^=bit;j^=bit;
            if(i<j)(r[i],r[j])=(r[j],r[i]);
        }
        for(int len=2;len<=n;len<<=1)
        {
            double theta=-2*Math.PI/len, wrStep=Math.Cos(theta),wiStep=Math.Sin(theta);
            for(int start=0;start<n;start+=len)
            {
                double wr=1,wi=0;
                for(int j=0;j<len/2;j++)
                {
                    int a=start+j,b=a+len/2;
                    double tr=wr*r[b]-wi*im[b],ti=wr*im[b]+wi*r[b];
                    r[b]=r[a]-tr;im[b]=im[a]-ti;r[a]+=tr;im[a]+=ti;
                    (wr,wi)=(wr*wrStep-wi*wiStep,wr*wiStep+wi*wrStep);
                }
            }
        }
        var result=new float[BandCount];
        for(int b=0;b<result.Length;b++)
        {
            int lo=Math.Clamp((int)Math.Ceiling(BandEdge(b,sampleRate)*n/sampleRate),1,n/2-1);
            int hi=Math.Clamp((int)Math.Ceiling(BandEdge(b+1,sampleRate)*n/sampleRate)-1,lo,n/2-1);
            double peak=0;for(int j=lo;j<=hi;j++)peak=Math.Max(peak,Math.Sqrt(r[j]*r[j]+im[j]*im[j])*4/n);
            double db=20*Math.Log10(Math.Max(peak,1e-8));result[b]=(float)Math.Clamp((db+65)/65,0,1);
        }
        return result;
    }
}
public sealed class SpectrumView : FrameworkElement
{
    private readonly float[] levels=new float[SpectrumMath.BandCount];
    private Brush ink=Brushes.MediumPurple;
    public string Mode {get;set;}="Полосы";
    public void SetFrame(float[] values,bool smooth,Brush brush)
    {
        ink=brush;
        for(int i=0;i<levels.Length;i++){float v=i<values.Length?Math.Clamp(values[i],0,1):0;levels[i]=smooth?Math.Max(v,levels[i]*.80f):v;}
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double width=ActualWidth/levels.Length,gap=Math.Min(4,width*.28);
        if(Mode=="Линия"&&ActualWidth>0&&ActualHeight>0)
        {
            var pen=new Pen(ink,2);Point previous=new(0,ActualHeight*(1-levels[0]));
            for(int i=1;i<levels.Length;i++){var point=new Point(i*ActualWidth/(levels.Length-1),ActualHeight*(1-levels[i]));dc.DrawLine(pen,previous,point);previous=point;}return;
        }
        if(Mode=="Точки")
        {
            for(int i=0;i<levels.Length;i++){double r=Math.Min(3.5,width*.25);dc.DrawEllipse(ink,null,new Point(width*(i+.5),Math.Clamp(ActualHeight*(1-levels[i]),r,Math.Max(r,ActualHeight-r))),r,r);}return;
        }
        for(int i=0;i<levels.Length;i++)
        {
            double h=Math.Max(2,levels[i]*(ActualHeight-2));
            if(width<=gap||ActualHeight<2)continue;
            dc.PushOpacity(.35+.65*levels[i]);dc.DrawRoundedRectangle(ink,null,new Rect(i*width+gap/2,ActualHeight-h,width-gap,h),Math.Min(3,width/4),Math.Min(3,width/4));dc.Pop();
        }
    }
}
