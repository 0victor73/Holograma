using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Holograma
{
    /// <summary>
    /// Converte a mídia em luz: o brilho vira cor da paleta e também opacidade, então as partes
    /// escuras deixam o papel de parede aparecer. Em vídeo roda a cada quadro, por isso o que
    /// não muda entre quadros fica pronto em tabelas.
    /// </summary>
    public sealed class Revelador
    {
        const int Niveis = 1024;
        readonly Midia midia;
        readonly int w, h;
        readonly double unidade;                       // pixels por unidade
        readonly byte[] tabB = new byte[Niveis], tabG = new byte[Niveis], tabR = new byte[Niveis];
        readonly float[] tabAlfa = new float[Niveis];
        readonly float[] mascara;                      // bordas esfumadas e linhas de varredura
        readonly float[] sombraLinha;
        readonly Color contorno, brilho;
        readonly byte[] px, saida;
        readonly float[] luz;
        readonly float[] curva = new float[256];
        readonly DrawingVisual visual = new DrawingVisual();
        readonly RenderTargetBitmap alvo;
        double preto, branco, gama;
        int quadros;

        public readonly WriteableBitmap Resultado;

        public Revelador(Midia midia, int w, int h, Paleta paleta, double unidade, double chanfro)
        {
            this.midia = midia; this.w = w; this.h = h; this.unidade = unidade;
            contorno = paleta.Rampa(0.95); brilho = paleta.Medio;
            px = new byte[w * h * 4]; saida = new byte[w * h * 4]; luz = new float[w * h];
            alvo = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            Resultado = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);

            for (int i = 0; i < Niveis; i++)
            {
                double v = i / (Niveis - 1.0);
                Color c = paleta.Rampa(v);
                tabB[i] = c.B; tabG[i] = c.G; tabR[i] = c.R;
                tabAlfa[i] = (float)(midia.Recortada ? 0.50 + 0.48 * Suave(0, 0.5, v) : 0.10 + 0.88 * Suave(0.02, 0.5, v));
            }

            int periodo = Math.Max(2, (int)Math.Round(unidade * 1.9));
            mascara = new float[w * h]; sombraLinha = new float[h];
            for (int y = 0; y < h; y++)
            {
                bool escura = y % periodo == 0;
                sombraLinha[y] = escura ? 0.90f : 1f;
                for (int x = 0; x < w; x++)
                {
                    double ex = Math.Min(x, w - 1 - x) / unidade, ey = Math.Min(y, h - 1 - y) / unidade;
                    double canto = (ex + ey - chanfro) / 1.4142;            // negativo fora do canto cortado
                    double borda = midia.Recortada ? 1 : 0.25 + 0.75 * Suave(0, 7, Math.Min(Math.Min(ex, ey), Math.Max(0, canto)));
                    borda *= Limitar(canto * unidade + 0.5);
                    mascara[y * w + x] = (float)(borda * (escura ? 0.90 : 1));
                }
            }
            RenderOptions.SetBitmapScalingMode(visual, midia is Video ? BitmapScalingMode.Linear : BitmapScalingMode.HighQuality);
            Revelar();
        }

        /// <summary>Processa o quadro atual da mídia e publica em Resultado.</summary>
        public void Revelar()
        {
            Encaixar();
            int total = w * h;
            var hist = new int[256];
            int opacos = 0; long soma = 0;
            for (int i = 0, p = 0; i < total; i++, p += 4)
            {
                int y = (px[p] * 28 + px[p + 1] * 151 + px[p + 2] * 77) >> 8;
                luz[i] = y;
                if (px[p + 3] > 127) { hist[y]++; opacos++; soma += y; }
            }
            AjustarExposicao(hist, opacos);
            for (int i = 0; i < total; i++) luz[i] = curva[(int)luz[i]];

            float[] alfa = null, fio = null, halo = null;
            if (midia.Recortada)
            {
                alfa = new float[total];
                for (int i = 0; i < total; i++) alfa[i] = px[i * 4 + 3] / 255f;
                Modelar(alfa, 0.55f);
                Contornar(alfa, out fio, out halo);
            }
            else if (midia is Foto)      // em vídeo o ganho não compensa o custo por quadro
            {
                var tudo = new float[total];
                for (int i = 0; i < total; i++) tudo[i] = 1;
                Modelar(tudo, 0.30f);
            }

            for (int y = 0; y < h; y++)
            {
                int cima = y > 0 ? -w : 0, baixo = y < h - 1 ? w : 0;
                float sombra = sombraLinha[y];
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, p = i * 4;
                    // Realça contornos, como luz acumulada nas arestas.
                    float gx = luz[x < w - 1 ? i + 1 : i] - luz[x > 0 ? i - 1 : i], gy = luz[i + baixo] - luz[i + cima];
                    float v = luz[i] + 0.24f * ((gx < 0 ? -gx : gx) + (gy < 0 ? -gy : gy));
                    int n = v >= 1 ? Niveis - 1 : (int)(v * (Niveis - 1));
                    float a = tabAlfa[n], b = tabB[n], g = tabG[n], r = tabR[n];

                    if (alfa != null)
                    {
                        float m = fio[i];
                        b += (contorno.B - b) * m; g += (contorno.G - g) * m; r += (contorno.R - r) * m;
                        a = Math.Max(a * alfa[i], m);
                        // Halo em volta do fio, por baixo da imagem.
                        float resto = halo[i] * (1 - a), junto = a + resto;
                        if (junto > 0.001f)
                        {
                            float q = resto / junto;
                            b += (brilho.B - b) * q; g += (brilho.G - g) * q; r += (brilho.R - r) * q;
                            a = junto;
                        }
                    }
                    a *= mascara[i];
                    float f = a * sombra;
                    saida[p] = (byte)(b * f); saida[p + 1] = (byte)(g * f); saida[p + 2] = (byte)(r * f);
                    saida[p + 3] = (byte)(255 * a);
                }
            }
            Resultado.WritePixels(new Int32Rect(0, 0, w, h), saida, w * 4, 0);
            quadros++;
        }

        /// <summary>
        /// Contraste local: compara cada ponto com a média em volta, só dentro da silhueta. Dá volume
        /// ao rosto e traz de volta os fios de cabelo que a exposição geral deixaria chapados.
        /// </summary>
        void Modelar(float[] alfa, float forca)
        {
            var peso = new float[luz.Length]; var massa = new float[luz.Length];
            for (int i = 0; i < luz.Length; i++) { peso[i] = alfa[i]; massa[i] = luz[i] * alfa[i]; }
            int raio = Math.Max(2, (int)Math.Round(unidade * 9));
            float[] mp = Desfocar(Desfocar(peso, w, h, raio), w, h, raio), mm = Desfocar(Desfocar(massa, w, h, raio), w, h, raio);
            for (int i = 0; i < luz.Length; i++)
            {
                if (alfa[i] < 0.02f) continue;
                float media = mm[i] / Math.Max(0.001f, mp[i]);
                float v = luz[i] + forca * (luz[i] - media);
                luz[i] = v < 0 ? 0 : v > 1 ? 1 : v;
            }
        }

        /// <summary>Fio de luz na beirada da silhueta e o halo que ele espalha.</summary>
        void Contornar(float[] alfa, out float[] fio, out float[] halo)
        {
            var nitida = new float[alfa.Length];
            for (int i = 0; i < alfa.Length; i++) nitida[i] = (float)Suave(0.30, 0.70, alfa[i]);
            float[] entorno = Desfocar(nitida, w, h, Math.Max(1, (int)Math.Round(unidade * 1.7)));
            fio = new float[alfa.Length];
            for (int i = 0; i < alfa.Length; i++) fio[i] = (float)Limitar(nitida[i] * (1 - entorno[i]) * 2.7);
            int raio = Math.Max(1, (int)Math.Round(unidade * 1.6));
            halo = Desfocar(Desfocar(fio, w, h, raio), w, h, raio);
            for (int i = 0; i < halo.Length; i++) halo[i] = (float)Limitar(halo[i] * 1.35);
        }

        /// <summary>Opacidade da imagem num ponto, com x e y de 0 a 1.</summary>
        public double Opacidade(double x, double y)
        {
            int c = (int)(Limitar(x) * (w - 1)), l = (int)(Limitar(y) * (h - 1));
            return saida[(l * w + c) * 4 + 3] / 255.0;
        }

        /// <summary>
        /// Níveis automáticos. Em vídeo eles acompanham a cena devagar, senão a imagem piscaria
        /// a cada mudança de iluminação.
        /// </summary>
        void AjustarExposicao(int[] hist, int total)
        {
            double p = Percentil(hist, total, 0.03), b = Percentil(hist, total, midia.Recortada ? 0.965 : 0.985);
            if (b - p < 50) { double meio = (b + p) / 2; p = Math.Max(0, meio - 25); b = p + 50; }
            double soma = 0;
            for (int i = 0; i < 256; i++) soma += hist[i] * Limitar((i - p) / (b - p));
            double media = Math.Max(0.05, Math.Min(0.95, soma / Math.Max(1, total)));
            // Numa silhueta o cabelo escuro puxa a média para baixo, e é o rosto que precisa de luz.
            double g = Math.Max(midia.Recortada ? 0.62 : 0.75, Math.Min(1.9, Math.Log(midia.Recortada ? 0.42 : 0.36) / Math.Log(media)));

            double passo = quadros < 6 ? 1 : 0.06;
            preto += (p - preto) * passo; branco += (b - branco) * passo; gama += (g - gama) * passo;

            for (int i = 0; i < 256; i++)
            {
                double v = Math.Pow(Limitar((i - preto) / Math.Max(1, branco - preto)), gama);
                curva[i] = (float)(0.70 * v + 0.30 * v * v * (3 - 2 * v));
            }
        }

        /// <summary>Imagem comum preenche o painel; silhueta recortada aparece inteira, apoiada embaixo.</summary>
        void Encaixar()
        {
            var foto = midia as Foto;
            Rect onde;
            if (midia.Recortada && foto != null) onde = foto.Encaixe(w, h);
            else
            {
                double iw = midia.Tamanho.Width, ih = midia.Tamanho.Height;
                double s = midia.Recortada ? Math.Min(w * 0.96 / iw, h * 0.95 / ih) : Math.Max(w / iw, h / ih);
                double rh = ih * s;
                // Corta mais embaixo, para preservar rostos; GIF recortado fica apoiado na base.
                onde = new Rect((w - iw * s) / 2, midia.Recortada ? h - rh : (h - rh) * 0.35, iw * s, rh);
            }

            using (DrawingContext dc = visual.RenderOpen()) midia.Desenhar(dc, onde);
            alvo.Clear();
            alvo.Render(visual);
            alvo.CopyPixels(px, w * 4, 0);

            if (!midia.Recortada) return;
            for (int p = 0; p < px.Length; p += 4)           // desfaz a pré-multiplicação
            {
                int a = px[p + 3];
                if (a == 0 || a == 255) continue;
                px[p] = (byte)Math.Min(255, px[p] * 255 / a);
                px[p + 1] = (byte)Math.Min(255, px[p + 1] * 255 / a);
                px[p + 2] = (byte)Math.Min(255, px[p + 2] * 255 / a);
            }
        }

        public static int Percentil(int[] hist, int total, double p)
        {
            long alvo = (long)(total * p), soma = 0;
            for (int i = 0; i < 256; i++) { soma += hist[i]; if (soma > alvo) return i; }
            return 255;
        }

        /// <summary>Média em caixa separável; repete os pixels da beirada para não criar borda falsa.</summary>
        public static float[] Desfocar(float[] a, int w, int h, int raio)
        {
            var meio = new float[a.Length];
            var fim = new float[a.Length];
            float div = 2 * raio + 1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float s = 0;
                    for (int d = -raio; d <= raio; d++) s += a[y * w + Math.Min(w - 1, Math.Max(0, x + d))];
                    meio[y * w + x] = s / div;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float s = 0;
                    for (int d = -raio; d <= raio; d++) s += meio[Math.Min(h - 1, Math.Max(0, y + d)) * w + x];
                    fim[y * w + x] = s / div;
                }
            return fim;
        }

        public static double Suave(double de, double ate, double v)
        {
            double t = Limitar((v - de) / (ate - de));
            return t * t * (3 - 2 * t);
        }

        static double Limitar(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    }
}
