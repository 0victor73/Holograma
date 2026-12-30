# Gera as camadas transparentes do holograma a partir das imagens com fundo preto.
# So precisa rodar de novo se voce trocar os arquivos da pasta "originais".
Add-Type -AssemblyName PresentationCore,WindowsBase
Add-Type -ReferencedAssemblies PresentationCore,WindowsBase,System.Xaml -TypeDefinition @'
using System; using System.IO; using System.Windows; using System.Windows.Media; using System.Windows.Media.Imaging;
public static class Preparo {
  static int w, h;
  static double[][] Ler(string arq) {
    using (var fs = File.OpenRead(arq)) {
      var f = new FormatConvertedBitmap(BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgr32, null, 0);
      w = f.PixelWidth; h = f.PixelHeight; var p = new byte[w*h*4]; f.CopyPixels(p, w*4, 0);
      var c = new double[3][]; for (int k=0;k<3;k++){ c[k]=new double[w*h]; for(int i=0;i<w*h;i++) c[k][i]=p[i*4+k]; }
      return c;
    }
  }
  // Luz sobre preto vira cor pura + opacidade; "mascara" escolhe a parte que fica.
  static void Gravar(string arq, double[][] c, Func<int,int,double> mascara, double piso, double fechar = 1) {
    var p = new byte[w*h*4];
    for (int y=0;y<h;y++) for (int x=0;x<w;x++) { int i=y*w+x;
      double m = Math.Max(c[0][i], Math.Max(c[1][i], c[2][i])); if (m <= piso) continue;
      double a = Math.Pow((m-piso)/(255-piso), fechar) * mascara(x,y);   // fechar > 1 recolhe o brilho
      for (int k=0;k<3;k++) p[i*4+k]=(byte)Math.Min(255, c[k][i]/m*255);
      p[i*4+3]=(byte)Math.Max(0, Math.Min(255, a*255)); }
    var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,p,w*4)));
    using (var o = File.Create(arq)) e.Save(o);
  }
  static double[] Extremo(double[] a, int r, bool max) {
    var b = new double[a.Length]; var c = new double[a.Length];
    for (int y=0;y<h;y++) for (int x=0;x<w;x++) { double v=a[y*w+x]; for (int d=-r;d<=r;d++){ double u=a[y*w+Math.Max(0,Math.Min(w-1,x+d))]; v = max?Math.Max(v,u):Math.Min(v,u);} b[y*w+x]=v; }
    for (int y=0;y<h;y++) for (int x=0;x<w;x++) { double v=b[y*w+x]; for (int d=-r;d<=r;d++){ double u=b[Math.Max(0,Math.Min(h-1,y+d))*w+x]; v = max?Math.Max(v,u):Math.Min(v,u);} c[y*w+x]=v; }
    return c;
  }
  static double S(double a, double b, double v){ double t=Math.Max(0,Math.Min(1,(v-a)/(b-a))); return t*t*(3-2*t); }

  // Moldura: tira a grade e os pontos de dentro do painel (o programa os desenha animados).
  public static void Moldura(string de, string para) {
    var c = Ler(de);
    const double X0=104, Y0=86, X1=638, Y1=468, Chanfro=23;
    for (int k=0;k<3;k++) {
      var liso = Extremo(Extremo(c[k], 5, false), 5, true);
      double centro = liso[(int)((Y0+Y1)/2)*w+(int)((X0+X1)/2)];
      for (int y=0;y<h;y++) for (int x=0;x<w;x++) {
        double d = Math.Min(Math.Min(x-X0, X1-x), Math.Min(y-Y0, Y1-y));
        double dx = Math.Min(x-X0, X1-x), dy = Math.Min(y-Y0, Y1-y);
        d = Math.Min(d, (dx+dy-Chanfro)/1.4142);
        double t = S(5, 9, d); if (t<=0) continue;
        int i=y*w+x; c[k][i] = c[k][i]*(1-t) + Math.Max(0, liso[i]-centro)*t;
      }
    }
    // O brilho se apaga antes do limite do recorte usado pelo programa (24,12)-(718,545).
    Gravar(para, c, (x,y)=>S(0, 34, Math.Min(Math.Min(x-24, 717-x), Math.Min(y-12, 544-y))), 9, 1.45);
  }

  // Projetor: disco numa camada, raios em duas (leques alternados) para cintilarem separados.
  public static void Projetor(string de, string pasta) {
    var c = Ler(de);
    const double CX=240, CY=231;
    Func<int,int,double> disco = (x,y) => { double e=Math.Sqrt(Math.Pow((x-CX)/106,2)+Math.Pow((y-CY)/33,2)); return 1-S(0.86,1.0,e); };
    Func<int,int,double> leque = (x,y) => { double ang=Math.Atan2(x-CX, Math.Max(1,CY+6-y)); return 0.5+0.5*Math.Cos(ang*11+0.6); };
    Gravar(Path.Combine(pasta,"disco.png"), c, disco, 12);
    Gravar(Path.Combine(pasta,"raios1.png"), c, (x,y)=>1.45*(1-disco(x,y))*leque(x,y), 9);
    Gravar(Path.Combine(pasta,"raios2.png"), c, (x,y)=>1.45*(1-disco(x,y))*(1-leque(x,y)), 9);
  }
}
'@
$aqui = $PSScriptRoot
[Preparo]::Moldura("$aqui\originais\moldura.png", "$aqui\moldura.png")
[Preparo]::Projetor("$aqui\originais\projetor.jpg", $aqui)
Get-ChildItem $aqui -Filter *.png | Select-Object Name, Length
