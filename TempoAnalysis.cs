using NAudio.Wave;
namespace SqMusic;
internal static class TempoAnalysis
{
    internal static double Estimate(IReadOnlyList<double> envelope,int framesPerSecond=50)
    {
        if(envelope.Count<framesPerSecond*6)return 0;
        var onset=new double[envelope.Count];for(int i=1;i<onset.Length;i++)onset[i]=Math.Max(0,envelope[i]-envelope[i-1]);
        double mean=onset.Average();if(mean<1e-6)return 0;
        int min=(int)Math.Ceiling(framesPerSecond*60.0/200),max=(int)Math.Floor(framesPerSecond*60.0/60);var scores=new double[max+1];
        for(int lag=min;lag<=max;lag++)
        {
            double xy=0,xx=0,yy=0;for(int i=lag;i<onset.Length;i++){double a=onset[i]-mean,b=onset[i-lag]-mean;xy+=a*b;xx+=a*a;yy+=b*b;}
            scores[lag]=xx>0&&yy>0?xy/Math.Sqrt(xx*yy):0;
        }
        int best=min;double score=0;
        for(int lag=min;lag<=max;lag++)
        {
            double bpm=framesPerSecond*60.0/lag;
            // Small preference near ordinary beat rates, not a genre classifier.
            double merit=scores[lag]*(bpm>=95&&bpm<=165?1.05:1);
            if(merit>score){best=lag;score=merit;}
        }
        return score<.18?0:Math.Round(framesPerSecond*60.0/best,1);
    }
    internal static double Scan(string path,CancellationToken cancel)
    {
        using var reader=new AudioFileReader(path);int channels=reader.WaveFormat.Channels;
        int size=Math.Max(channels,reader.WaveFormat.SampleRate/50*channels);
        var buffer=new float[size];var envelope=new List<double>(2000);
        if(reader.TotalTime.TotalSeconds>55)reader.CurrentTime=TimeSpan.FromSeconds(Math.Min(15,reader.TotalTime.TotalSeconds*.15));
        for(int i=0;i<2000;i++)
        {
            cancel.ThrowIfCancellationRequested();int n=reader.Read(buffer,0,buffer.Length);if(n==0)break;
            double sum=0;for(int j=0;j<n;j++)sum+=buffer[j]*buffer[j];envelope.Add(Math.Sqrt(sum/n));
        }
        return Estimate(envelope);
    }
}
