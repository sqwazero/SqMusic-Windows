using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace SqMusic;
public static class ThemeService
{
    public static readonly string[] Names=["Персик","Аметист","Океан","Янтарь","Графит","Розовый кварц","Мята","Лёд","Закат","Обсидиан"];
    public static Color Preset(string? theme)=>theme switch
    {
        {Length:7} hex when hex[0]=='#' && uint.TryParse(hex.AsSpan(1),System.Globalization.NumberStyles.AllowHexSpecifier,System.Globalization.CultureInfo.InvariantCulture,out var rgb)
            =>Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb),
        "Персик"=>Color.FromRgb(255,131,92),
        "Мята"=>Color.FromRgb(58,175,144),
        "Лёд"=>Color.FromRgb(103,173,228),
        "Закат"=>Color.FromRgb(220,108,88),
        "Обсидиан"=>Color.FromRgb(151,144,167),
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
    private static double Luminance(Color color)
    {
        double Linear(byte v){double c=v/255.0;return c<=.04045?c/12.92:Math.Pow((c+.055)/1.055,2.4);}
        return .2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);
    }
    internal static double Contrast(Color a,Color b){double x=Luminance(a),y=Luminance(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
    internal static Color AccentInk(Color accent)=>Contrast(accent,Colors.White)>Contrast(accent,Color.FromRgb(18,16,24))?Colors.White:Color.FromRgb(18,16,24);
    internal static Color SurfaceSeed(Color seed,int strength)=>Blend(Color.FromRgb(113,111,135),seed,strength switch{0=>.12,2=>.72,_=>.34});
    internal static double GlassOpacity(int amount)=>1-.20*Math.Clamp(amount,0,100)/100d;
    private static Color Alpha(Color c,double a)=>Color.FromArgb((byte)Math.Round(255*a),c.R,c.G,c.B);
    public static void Apply(string? theme,BitmapSource? artwork,bool auto,bool light=false,int strength=1,int glass=35,ResourceDictionary? target=null)
    {
        var seed=Preset(theme);if(auto)seed=ArtworkColor(artwork,seed);
        var accent=light?Blend(seed,Colors.Black,.27):Accent(seed);var baseColor=light?Color.FromRgb(243,245,248):Color.FromRgb(12,13,16);
        var surfaceSeed=SurfaceSeed(seed,strength);double wash=strength==2?1:strength==0 ? .48 : .68;var surface=Blend(baseColor,light?Colors.White:Color.FromRgb(33,35,42),light ? .70 : .28);
        var resources=target??Application.Current.Resources;
        double opacity=GlassOpacity(glass);
        LinearGradientBrush Glass(Color a,Color b,double angle)=>new(Alpha(a,Math.Min(1,opacity+.06)),Alpha(b,opacity),angle);
        void Brush(string key,Color c)=>resources[key]=new SolidColorBrush(c);
        Brush("Ink",light?Color.FromRgb(27,29,39):Color.FromRgb(245,244,252));Brush("Muted",light?Color.FromRgb(84,86,101):Color.FromRgb(162,160,178));
        Brush("Accent",accent);Brush("AccentText",AccentInk(accent));Brush("Base",baseColor);Brush("Panel",surface);
        Brush("Raised",Blend(surface,surfaceSeed,.13*wash));Brush("Input",Blend(surface,surfaceSeed,.14*wash));Brush("Edge",Blend(surface,light?Colors.Black:Colors.White,.10));Brush("Selection",Blend(surface,seed,light ? .16 : .23));Brush("Hover",Blend(surface,surfaceSeed,.17*wash));Brush("Cover",Blend(baseColor,surfaceSeed,(light ? .15:.39)*wash));
        resources["Ambient"]=new LinearGradientBrush(Blend(baseColor,surfaceSeed,(light ? .10:.19)*wash),baseColor,115);
        resources["FeatureGradient"]=new LinearGradientBrush(Blend(surface,seed,(light ? .12:.30)*wash),Blend(surface,surfaceSeed,.12*wash),8);
        resources["SurfaceGlass"]=Glass(Blend(surface,surfaceSeed,.08*wash),surface,115);
        resources["PanelGradient"]=Glass(Blend(surface,surfaceSeed,.18*wash),surface,105);
        resources["PlayerGradient"]=Glass(Blend(surface,surfaceSeed,.20*wash),surface,8);
        resources["GlassEdge"]=new LinearGradientBrush(Blend(surface,light?Colors.Black:Colors.White,light ? .16 : .22),Blend(surface,surfaceSeed,.07),105);
        resources["FocusGradient"]=Glass(Blend(surface,surfaceSeed,(light ? .12:.25)*wash),surface,25);
        resources["CoverGradient"]=new LinearGradientBrush(Blend(baseColor,surfaceSeed,(light ? .29:.65)*wash),Blend(baseColor,surfaceSeed,(light ? .10:.19)*wash),45);
        if(theme=="Персик"&&!auto&&!light)
        {
            Color R(byte r,byte g,byte b)=>Color.FromRgb(r,g,b);
            Brush("Accent",R(255,169,143));Brush("AccentText",R(29,13,13));
            Brush("Ink",R(250,246,247));Brush("Muted",R(201,188,194));Brush("Edge",R(57,47,54));
            Brush("Input",R(32,27,32));Brush("Raised",R(35,30,36));Brush("Hover",R(42,32,38));
            resources["Ambient"]=new LinearGradientBrush(R(16,14,19),R(18,16,24),85);
            resources["Selection"]=new LinearGradientBrush(R(99,55,49),R(60,37,42),6);
            resources["PanelGradient"]=Glass(R(42,29,32),R(17,16,21),84);
            resources["PlayerGradient"]=Glass(R(39,31,34),R(23,21,28),12);
        }
    }
}
