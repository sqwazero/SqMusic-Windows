using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace SqMusic;
public static class ThemeService
{
    public static readonly string[] Names=["Аметист","Океан","Янтарь","Графит","Розовый кварц"];
    public static Color Preset(string? theme)=>theme switch
    {
        "Океан"=>Color.FromRgb(66,153,187),
        "Янтарь"=>Color.FromRgb(212,139,65),
        "Графит"=>Color.FromRgb(120,130,148),
        "Розовый кварц"=>Color.FromRgb(200,100,147),
        _=>Color.FromRgb(144,107,223)
    };
    public static Color Blend(Color a,Color b,double t)=>Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*t),(byte)Math.Round(a.G+(b.G-a.G)*t),(byte)Math.Round(a.B+(b.B-a.B)*t));
    public static Color ArtworkColor(BitmapSource? image,Color fallback)
    {
        if(image==null||image.PixelWidth<1||image.PixelHeight<1)return fallback;
        try
        {
            double scale=Math.Min(1,32.0/Math.Max(image.PixelWidth,image.PixelHeight));
            BitmapSource thumbnail=scale<1?new TransformedBitmap(image,new ScaleTransform(scale,scale)):image;
            var bitmap=new FormatConvertedBitmap(thumbnail,PixelFormats.Bgra32,null,0);
            int stride=bitmap.PixelWidth*4;byte[] data=new byte[stride*bitmap.PixelHeight];bitmap.CopyPixels(data,stride,0);
            double[] w=new double[12],rs=new double[12],gs=new double[12],bs=new double[12];
            for(int i=0;i<data.Length;i+=4)
            {
                double b=data[i]/255.0,g=data[i+1]/255.0,r=data[i+2]/255.0;
                double max=Math.Max(r,Math.Max(g,b)),min=Math.Min(r,Math.Min(g,b)),delta=max-min;
                if(data[i+3]<128||max<.16||delta<.09)continue;
                double hue=max==r?(g-b)/delta:max==g?2+(b-r)/delta:4+(r-g)/delta;
                if(hue<0)hue+=6;int bin=Math.Clamp((int)(hue*2),0,11);
                double weight=delta*delta*(.3+max);w[bin]+=weight;rs[bin]+=weight*data[i+2];gs[bin]+=weight*data[i+1];bs[bin]+=weight*data[i];
            }
            int top=Array.IndexOf(w,w.Max());if(w[top]<.01)return fallback;
            return Color.FromRgb((byte)(rs[top]/w[top]),(byte)(gs[top]/w[top]),(byte)(bs[top]/w[top]));
        }
        catch{return fallback;}
    }
    public static Color Accent(Color seed)=>Blend(seed,Colors.White,.36);
    public static void Apply(string? theme,BitmapSource? artwork,bool auto)
    {
        var seed=Preset(theme);if(auto)seed=ArtworkColor(artwork,seed);
        var accent=Accent(seed);var baseColor=Color.FromRgb(14,15,19);
        var surface=Blend(baseColor,seed,.045);
        var resources=Application.Current.Resources;
        void Brush(string key,Color c)=>resources[key]=new SolidColorBrush(c);
        Brush("Accent",accent);Brush("AccentText",Color.FromRgb(18,16,24));Brush("Base",baseColor);Brush("Panel",surface);
        Brush("Raised",Blend(baseColor,seed,.13));Brush("Input",Blend(baseColor,seed,.09));Brush("Edge",Blend(baseColor,Colors.White,.15));Brush("Selection",Blend(baseColor,seed,.24));Brush("Hover",Blend(baseColor,seed,.13));Brush("Cover",Blend(baseColor,seed,.39));
        resources["Ambient"]=new LinearGradientBrush(Blend(baseColor,seed,.19),baseColor,115);
        resources["FeatureGradient"]=new LinearGradientBrush(Blend(baseColor,seed,.39),Blend(baseColor,seed,.14),10);
        resources["PanelGradient"]=new LinearGradientBrush(Blend(baseColor,seed,.085),surface,105);
        resources["FocusGradient"]=new LinearGradientBrush(Blend(baseColor,seed,.29),baseColor,112);
        resources["CoverGradient"]=new LinearGradientBrush(Blend(baseColor,seed,.65),Blend(baseColor,seed,.19),45);
    }
}
