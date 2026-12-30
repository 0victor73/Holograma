using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Holograma
{
    /// <summary>O que fazer com o fundo de uma imagem.</summary>
    public enum Fundo
    {
        /// <summary>Recorta só quando a pessoa (ou o objeto sobre cor lisa) é o assunto da imagem.</summary>
        Automatico,
        Remover,
        Manter
    }

    /// <summary>O que o holograma projeta: uma foto, um GIF animado ou um vídeo.</summary>
    public abstract class Midia : IDisposable
    {
        static readonly string[] ExtensoesVideo = { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".mpg", ".mpeg", ".3gp" };
        public const string Filtro =
            "Imagens e vídeos|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.webm;*.mpg;*.mpeg;*.3gp" +
            "|Imagens|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.tif;*.tiff" +
            "|Vídeos|*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.webm;*.mpg;*.mpeg;*.3gp";

        /// <summary>A imagem tem silhueta (fundo transparente) em vez de preencher o painel.</summary>
        public bool Recortada { get; protected set; }
        public abstract Size Tamanho { get; }
        public virtual double Proporcao { get { return Tamanho.Width / Tamanho.Height; } }
        /// <summary>Muda com o tempo e precisa ser processada quadro a quadro.</summary>
        public virtual bool Movel { get { return false; } }
        /// <summary>Avança até o instante dado; devolve true se há um quadro novo para mostrar.</summary>
        public virtual bool Avancar(double agora) { return false; }
        public abstract void Desenhar(DrawingContext dc, Rect destino);
        public virtual void Tocar(bool tocando) { }
        public virtual void Dispose() { }

        public static bool EhVideo(string arquivo)
        {
            return Array.IndexOf(ExtensoesVideo, Path.GetExtension(arquivo).ToLowerInvariant()) >= 0;
        }

        /// <param name="mascara">Recorte já calculado para esta mesma imagem, ou null.</param>
        public static Midia AbrirImagem(Stream origem, Fundo fundo, byte[] mascara)
        {
            BitmapDecoder d = BitmapDecoder.Create(origem,
                BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            if (d is GifBitmapDecoder && d.Frames.Count > 1) return new Gif(d);
            return new Foto(d.Frames[0], fundo, mascara);
        }

        protected static bool TemTransparencia(byte[] px)
        {
            int vazios = 0;
            for (int i = 3; i < px.Length; i += 4) if (px[i] < 40) vazios++;
            return vazios > px.Length / 4 * 0.02;
        }
    }

    public sealed class Foto : Midia
    {
        const int LadoMaximo = 1400;
        const double FolgaTopo = 0.03;
        readonly BitmapSource imagem;
        bool tocaEsquerda, tocaDireita, tocaBaixo;      // lados em que a silhueta foi cortada pela própria foto

        /// <summary>Recorte da pessoa, para guardar e não precisar calcular de novo. Null se não houve.</summary>
        public byte[] Mascara { get; private set; }
        /// <summary>O arquivo já veio sem fundo, como um PNG transparente.</summary>
        public bool JaRecortada { get; private set; }
        public int LarguraMascara { get; private set; }

        public Foto(BitmapFrame quadro, Fundo fundo, byte[] mascara)
        {
            var ajustes = new TransformGroup();
            double escala = Math.Min(1.0, (double)LadoMaximo / Math.Max(quadro.PixelWidth, quadro.PixelHeight));
            if (escala < 1) ajustes.Children.Add(new ScaleTransform(escala, escala));
            GirarConformeCamera(quadro, ajustes);

            BitmapSource img = quadro;
            if (ajustes.Children.Count > 0) img = new TransformedBitmap(img, ajustes);
            img = new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);

            int w = img.PixelWidth, h = img.PixelHeight;
            LarguraMascara = w;
            var px = new byte[w * h * 4];
            img.CopyPixels(px, w * 4, 0);

            JaRecortada = Recortada = TemTransparencia(px);
            if (!Recortada && fundo != Fundo.Manter)
            {
                Mascara = mascara != null && mascara.Length == w * h ? mascara : EmBytes(Recorte.Pessoa(px, w, h, fundo == Fundo.Remover));
                if (Mascara != null) for (int i = 0; i < Mascara.Length; i++) px[i * 4 + 3] = Mascara[i];
                Recortada = Mascara != null || ApagarFundoLiso(px, w, h, fundo == Fundo.Remover ? 62 : 28);
            }
            imagem = Recortada ? Aparar(px, w, h) : Criar(px, w, h);
            imagem.Freeze();
        }

        public override Size Tamanho { get { return new Size(imagem.PixelWidth, imagem.PixelHeight); } }
        public override void Desenhar(DrawingContext dc, Rect destino) { dc.DrawImage(imagem, destino); }

        static byte[] EmBytes(float[] m)
        {
            if (m == null) return null;
            var b = new byte[m.Length];
            for (int i = 0; i < b.Length; i++) b[i] = (byte)Math.Max(0, Math.Min(255, m[i] * 255 + 0.5f));
            return b;
        }

        /// <summary>
        /// Um retrato cortado embaixo pode perder mais um pouco do busto para a moldura ficar
        /// deitada, como na montagem de referência.
        /// </summary>
        public override double Proporcao
        {
            get
            {
                double natural = base.Proporcao * (1 - FolgaTopo);
                return Recortada && tocaBaixo ? Math.Max(natural, Math.Min(1.37, natural / 0.82)) : base.Proporcao;
            }
        }

        /// <summary>
        /// Onde desenhar a silhueta num painel w x h. Lados que a foto cortou encostam na moldura,
        /// para o corte não aparecer solto no meio do painel.
        /// </summary>
        public Rect Encaixe(double w, double h)
        {
            double iw = imagem.PixelWidth, ih = imagem.PixelHeight, s, x;
            if (!tocaBaixo) s = Math.Min(w * 0.94 / iw, h * 0.94 / ih);
            else s = w * (tocaEsquerda && tocaDireita ? 1 : tocaEsquerda || tocaDireita ? 0.98 : 0.94) / iw;
            double rw = iw * s, rh = ih * s;
            x = tocaEsquerda && !tocaDireita ? 0 : tocaDireita && !tocaEsquerda ? w - rw : (w - rw) / 2;
            return new Rect(x, tocaBaixo ? Math.Max(h - rh, h * FolgaTopo) : (h - rh) / 2, rw, rh);
        }

        /// <summary>Fotos de celular guardam a rotação nos metadados; aqui ela é aplicada.</summary>
        static void GirarConformeCamera(BitmapFrame quadro, TransformGroup ajustes)
        {
            try
            {
                var meta = quadro.Metadata as BitmapMetadata;
                if (meta == null) return;
                object valor = meta.GetQuery("/app1/ifd/{ushort=274}");
                if (!(valor is ushort)) return;
                int graus = 0;
                switch ((ushort)valor) { case 3: graus = 180; break; case 6: graus = 90; break; case 8: graus = 270; break; }
                if (graus != 0) ajustes.Children.Add(new RotateTransform(graus));
            }
            catch (NotSupportedException) { }      // formato sem metadados
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (IOException) { }
        }

        static BitmapSource Criar(byte[] px, int w, int h)
        {
            return BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        }

        /// <summary>Corta as margens vazias em volta da silhueta e anota de que lados ela foi cortada.</summary>
        BitmapSource Aparar(byte[] px, int w, int h)
        {
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (px[(y * w + x) * 4 + 3] > 40)
                    {
                        if (x < x0) x0 = x;
                        if (x > x1) x1 = x;
                        if (y < y0) y0 = y;
                        if (y > y1) y1 = y;
                    }
            BitmapSource tudo = Criar(px, w, h);
            if (x1 - x0 < 8 || y1 - y0 < 8) return tudo;
            int esq = 0, dir = 0, baixo = 0;
            for (int y = 0; y < h; y++) { if (px[(y * w + 1) * 4 + 3] > 128) esq++; if (px[(y * w + w - 2) * 4 + 3] > 128) dir++; }
            for (int x = 0; x < w; x++) if (px[((h - 2) * w + x) * 4 + 3] > 128) baixo++;
            tocaEsquerda = esq > h * 0.03; tocaDireita = dir > h * 0.03; tocaBaixo = baixo > w * 0.08;
            return new CroppedBitmap(tudo, new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1));
        }

        /// <summary>
        /// Apaga um fundo de cor uniforme, entrando pelas bordas de cima e dos lados.
        /// Devolve false (e não mexe em nada) quando o fundo não é liso o bastante.
        /// </summary>
        /// <param name="variacao">Quanto a cor do fundo pode variar e ainda contar como lisa.</param>
        static bool ApagarFundoLiso(byte[] px, int w, int h, int variacao)
        {
            const int DiferencaVizinho = 14, DiferencaFundo = 62;
            long sb = 0, sg = 0, sr = 0; int n = 0;
            var fila = new Queue<int>();
            var fundo = new bool[w * h];

            Action<int> semear = delegate(int i)
            {
                if (fundo[i]) return;
                sb += px[i * 4]; sg += px[i * 4 + 1]; sr += px[i * 4 + 2]; n++;
                fundo[i] = true; fila.Enqueue(i);
            };
            for (int x = 0; x < w; x++) semear(x);
            for (int y = 0; y < h / 2; y++) { semear(y * w); semear(y * w + w - 1); }
            int mb = (int)(sb / n), mg = (int)(sg / n), mr = (int)(sr / n);

            // Sementes longe da cor média pertencem ao assunto, não ao fundo.
            int total = fila.Count, boas = 0, lisas = 0;
            for (int k = 0; k < total; k++)
            {
                int i = fila.Dequeue();
                int d = Distancia(px, i, mb, mg, mr);
                if (d <= variacao) lisas++;
                if (d <= DiferencaFundo) { fila.Enqueue(i); boas++; }
                else fundo[i] = false;
            }
            if (lisas < total * 0.85) return false;

            int apagados = boas;
            while (fila.Count > 0)
            {
                int i = fila.Dequeue(), x = i % w, y = i / w;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int j = ny * w + nx;
                    if (fundo[j]) continue;
                    if (Distancia(px, j, px[i * 4], px[i * 4 + 1], px[i * 4 + 2]) > DiferencaVizinho) continue;
                    if (Distancia(px, j, mb, mg, mr) > DiferencaFundo) continue;
                    fundo[j] = true; apagados++; fila.Enqueue(j);
                }
            }
            double parte = (double)apagados / (w * h);
            if (parte < 0.05 || parte > 0.95) return false;

            var alfa = new float[w * h];
            for (int i = 0; i < alfa.Length; i++) alfa[i] = fundo[i] ? 0f : 1f;
            alfa = Revelador.Desfocar(alfa, w, h, 1);
            for (int i = 0; i < alfa.Length; i++)
                px[i * 4 + 3] = (byte)(255 * Revelador.Suave(0.35, 0.95, alfa[i]));
            return true;
        }

        static int Distancia(byte[] px, int i, int b, int g, int r)
        {
            return (Math.Abs(px[i * 4] - b) + Math.Abs(px[i * 4 + 1] - g) + Math.Abs(px[i * 4 + 2] - r)) / 2;
        }
    }

    /// <summary>GIF animado, com os quadros já montados na memória.</summary>
    public sealed class Gif : Midia
    {
        const double MemoriaMaxima = 96e6, LadoMaximo = 640;
        readonly List<BitmapSource> quadros = new List<BitmapSource>();
        readonly List<double> fins = new List<double>();     // instante em que cada quadro termina
        readonly Size tamanho;
        int atual = -1;

        public Gif(BitmapDecoder d)
        {
            double w = Inteiro(d.Metadata, "/logscrdesc/Width", d.Frames[0].PixelWidth);
            double h = Inteiro(d.Metadata, "/logscrdesc/Height", d.Frames[0].PixelHeight);
            tamanho = new Size(w, h);
            double e = Math.Min(1, LadoMaximo / Math.Max(w, h));
            e = Math.Min(e, Math.Sqrt(MemoriaMaxima / (w * h * 4 * d.Frames.Count)));
            int pw = Math.Max(1, (int)(w * e)), ph = Math.Max(1, (int)(h * e));

            // Cada quadro do GIF é só um remendo sobre o anterior; aqui eles viram imagens inteiras.
            BitmapSource tela = null; double tempo = 0;
            foreach (BitmapFrame f in d.Frames)
            {
                var meta = f.Metadata as BitmapMetadata;
                var onde = new Rect(Inteiro(meta, "/imgdesc/Left", 0) * e, Inteiro(meta, "/imgdesc/Top", 0) * e, f.PixelWidth * e, f.PixelHeight * e);
                int descarte = Inteiro(meta, "/grctlext/Disposal", 0), espera = Inteiro(meta, "/grctlext/Delay", 10);

                BitmapSource pronto = Pintar(pw, ph, tela, f, onde, false);
                quadros.Add(pronto);
                tempo += (espera < 2 ? 10 : espera) / 100.0;   // mesmo mínimo que os navegadores usam
                fins.Add(tempo);

                if (descarte == 2) tela = Pintar(pw, ph, pronto, null, onde, true);
                else if (descarte != 3) tela = pronto;
            }
            var px = new byte[pw * ph * 4];
            quadros[0].CopyPixels(px, pw * 4, 0);
            Recortada = TemTransparencia(px);
        }

        static BitmapSource Pintar(int w, int h, BitmapSource baixo, BitmapSource cima, Rect onde, bool apagar)
        {
            var v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (DrawingContext dc = v.RenderOpen())
            {
                if (apagar) dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, w, h)), new RectangleGeometry(onde)));
                if (baixo != null) dc.DrawImage(baixo, new Rect(0, 0, w, h));
                if (apagar) dc.Pop();
                if (cima != null) dc.DrawImage(cima, onde);
            }
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            r.Render(v); r.Freeze();
            return r;
        }

        static int Inteiro(ImageMetadata m, string chave, int padrao)
        {
            var b = m as BitmapMetadata;
            try { object v = b == null ? null : b.GetQuery(chave); return v == null ? padrao : Convert.ToInt32(v); }
            catch (NotSupportedException) { return padrao; }
            catch (ArgumentException) { return padrao; }
            catch (InvalidOperationException) { return padrao; }
        }

        public override Size Tamanho { get { return tamanho; } }
        public override bool Movel { get { return true; } }

        public override bool Avancar(double agora)
        {
            double t = agora % fins[fins.Count - 1];
            int i = 0;
            while (i < fins.Count - 1 && t >= fins[i]) i++;
            if (i == atual) return false;
            atual = i;
            return true;
        }

        public override void Desenhar(DrawingContext dc, Rect destino) { dc.DrawImage(quadros[Math.Max(0, atual)], destino); }
    }

    /// <summary>Vídeo em repetição contínua, decodificado pelo próprio Windows.</summary>
    public sealed class Video : Midia
    {
        const double Intervalo = 1 / 25.0;
        readonly MediaPlayer tocador = new MediaPlayer();
        double ultimo;

        Video() { }

        /// <summary>A abertura é assíncrona: chama "pronto" ou "falhou", nunca os dois.</summary>
        public static void Abrir(string arquivo, bool som, Action<Video> pronto, Action<string> falhou)
        {
            var v = new Video();
            bool decidido = false;
            var limite = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            Action<string> desistir = delegate(string motivo)
            {
                if (decidido) return;
                decidido = true; limite.Stop(); v.Dispose(); falhou(motivo);
            };
            limite.Tick += delegate { desistir("O vídeo demorou demais para abrir. Tente um arquivo MP4."); };
            v.tocador.MediaFailed += delegate { desistir("O Windows não conseguiu tocar esse vídeo. Converta para MP4 (H.264) e tente de novo."); };
            v.tocador.MediaOpened += delegate
            {
                if (decidido) return;
                if (!v.tocador.HasVideo || v.tocador.NaturalVideoWidth == 0) { desistir("Esse arquivo só tem som, ou usa um formato de vídeo que o Windows não reconhece. Tente um MP4 (H.264)."); return; }
                decidido = true; limite.Stop(); pronto(v);
            };
            v.tocador.MediaEnded += delegate { v.tocador.Position = TimeSpan.Zero; v.tocador.Play(); };
            v.Som = som;
            limite.Start();
            v.tocador.Open(new Uri(arquivo));
            v.tocador.Play();
        }

        public bool Som { get { return !tocador.IsMuted; } set { tocador.IsMuted = !value; tocador.Volume = 0.7; } }
        public override Size Tamanho { get { return new Size(tocador.NaturalVideoWidth, tocador.NaturalVideoHeight); } }
        public override bool Movel { get { return true; } }

        public override bool Avancar(double agora)
        {
            if (agora - ultimo < Intervalo) return false;
            ultimo = agora;
            return true;
        }

        public override void Desenhar(DrawingContext dc, Rect destino) { dc.DrawVideo(tocador, destino); }
        public override void Tocar(bool tocando) { if (tocando) tocador.Play(); else tocador.Pause(); }
        public override void Dispose() { tocador.Close(); }
    }
}
