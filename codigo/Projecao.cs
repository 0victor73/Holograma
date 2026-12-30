using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Holograma
{
    /// <summary>
    /// Desenha o holograma. As partes pesadas ficam prontas em bitmaps na resolução exata da
    /// tela; a cada quadro só se combinam essas camadas com alguns traços simples.
    /// As medidas estão em "unidades": 282 é a largura da moldura na imagem de referência.
    /// </summary>
    public sealed class Projecao : FrameworkElement
    {
        // Moldura original: 594 px de largura externa equivalem a 282 unidades.
        const double PxMoldura = 594.0 / 282.0;
        const double Margem = 50 / PxMoldura;                 // espaço para o brilho
        const double Lado = 30 / PxMoldura, Topo = 24 / PxMoldura, Pe = 27 / PxMoldura;   // da borda externa até o painel
        const double ChanfroFora = 31 / PxMoldura, ChanfroPainel = 23 / PxMoldura;
        const double AreaPainel = 45985;
        // Projetor original: disco de 100 px de raio equivale a 48 unidades.
        const double PxProjetor = 100.0 / 48.0;
        const double DistanciaDisco = 52, AbaixoDisco = 24;

        const double DuracaoAbertura = 1.1, FaixaVarredura = 46;

        double k = 0.8, dpi = 1, larg = 282, alt = 205;
        Paleta paleta = Paleta.Todas[0];
        Rect areaTela, areaFoto, areaProjetor;
        Midia midia; Revelador revelador;
        BitmapSource bmpCena, bmpPainel, bmpMoldura, bmpDisco, bmpRaios1, bmpRaios2;
        Geometry recortePainel, areaClique;
        Point[] contorno; double[] passos; double perimetro;
        Brush pincelVarredura;
        Pen canetaArco, canetaArcoFina;
        // Um pincel pronto para cada nível de transparência: PushOpacity criaria uma superfície
        // temporária por traço, e são dezenas de traços por quadro.
        const int NiveisAlfa = 24;
        readonly Brush[] brilhos = new Brush[NiveisAlfa + 1], claros = new Brush[NiveisAlfa + 1], quentes = new Brush[NiveisAlfa + 1];
        readonly Pen[] cometas = new Pen[NiveisAlfa + 1], ondas = new Pen[NiveisAlfa + 1];
        Particula[] poeira, faiscas;

        readonly Stopwatch relogio = Stopwatch.StartNew();
        readonly Random acaso = new Random();
        double inicio, proximaFalha = 5, fimFalha, esperandoDesde = -1;
        readonly double[] desvios = new double[7];

        struct Particula { public double X, Y, Tamanho, Fase, Ritmo; }

        public bool Animado = true;

        public double LarguraTotal { get { return (larg + 2 * Margem) * k; } }
        public double AlturaTotal { get { return (Margem + alt + DistanciaDisco + AbaixoDisco) * k; } }
        /// <summary>Distância entre a borda da janela e a moldura visível, em DIPs.</summary>
        public double MargemVisivel { get { return Margem * k; } }

        /// <summary>Refaz as camadas. Chamado ao trocar mídia, cor, tamanho ou de monitor.</summary>
        public void Montar(Midia novaMidia, Paleta novaPaleta, double escala, double escalaTela)
        {
            midia = novaMidia; paleta = novaPaleta; k = escala; dpi = escalaTela;
            // A área fica parecida em qualquer proporção, mas a moldura tem uma largura mínima.
            double prop = Math.Max(0.56, Math.Min(2.1, midia.Proporcao));
            double pw = Math.Max(188, Math.Sqrt(AreaPainel * prop)), ph = pw / prop;
            larg = pw + 2 * Lado; alt = ph + Topo + Pe;

            double kp = k * dpi;   // pixels por unidade
            int tw = (int)Math.Ceiling(LarguraTotal * dpi), th = (int)Math.Ceiling(AlturaTotal * dpi);
            areaTela = new Rect(0, 0, tw / dpi, th / dpi);

            var painel = new Rect(Margem + Lado, Margem + Topo, pw, ph);
            recortePainel = Octogono(painel, ChanfroPainel);
            var fora = new Rect(Margem, Margem, larg, alt);
            areaClique = Octogono(fora, ChanfroFora);

            int fx = (int)Math.Round(painel.X * kp), fy = (int)Math.Round(painel.Y * kp);
            int fw = (int)Math.Round(painel.Right * kp) - fx, fh = (int)Math.Round(painel.Bottom * kp) - fy;
            revelador = new Revelador(midia, fw, fh, paleta, kp, ChanfroPainel);
            areaFoto = new Rect(fx / k / dpi, fy / k / dpi, fw / k / dpi, fh / k / dpi);

            bmpPainel = Compor(tw, th, delegate(DrawingContext dc) { DesenharPainel(dc, painel, fora); });
            BitmapSource moldura = Tingir("moldura.png", true);
            bmpMoldura = Compor(tw, th, delegate(DrawingContext dc)
            {
                EsticarMoldura(dc, moldura, kp);
                DesenharDetalhes(dc, painel);
            });

            bool original = paleta.Nome == Paleta.Todas[0].Nome;     // o projetor já é azul
            var projetor = new Rect(Cx - 240 / PxProjetor, Cy - 231 / PxProjetor, 480 / PxProjetor, 270 / PxProjetor);
            BitmapSource disco = Tingir("disco.png", !original), r1 = Tingir("raios1.png", !original), r2 = Tingir("raios2.png", !original);
            // Os raios somem logo depois de entrar na moldura, para não lavar a foto.
            var sumir = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, fora.Bottom - 34), EndPoint = new Point(0, fora.Bottom + 6) };
            sumir.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            sumir.GradientStops.Add(new GradientStop(Colors.Black, 1));
            bmpDisco = Compor(tw, th, delegate(DrawingContext dc) { dc.DrawImage(disco, projetor); });
            bmpRaios1 = Compor(tw, th, delegate(DrawingContext dc) { dc.PushOpacityMask(sumir); dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, tw / kp, th / kp)); dc.DrawImage(r1, projetor); dc.Pop(); });
            bmpRaios2 = Compor(tw, th, delegate(DrawingContext dc) { dc.PushOpacityMask(sumir); dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, tw / kp, th / kp)); dc.DrawImage(r2, projetor); dc.Pop(); });

            // Com imagem parada, painel, foto e moldura viram uma camada só: um desenho por quadro em vez de três.
            bmpCena = midia.Movel ? null : Compor(tw, th, delegate(DrawingContext dc)
            {
                var tudo = new Rect(0, 0, tw / kp, th / kp);
                dc.DrawImage(bmpPainel, tudo);
                dc.DrawImage(revelador.Resultado, areaFoto);
                dc.DrawImage(bmpMoldura, tudo);
            });

            // O projetor ocupa só a parte de baixo; recortar poupa trabalho em todo quadro.
            int px0 = Math.Max(0, (int)((Cx - 82) * kp)), px1 = Math.Min(tw, (int)Math.Ceiling((Cx + 82) * kp));
            int py0 = Math.Max(0, (int)((fora.Bottom - 36) * kp));
            var parte = new Int32Rect(px0, py0, px1 - px0, th - py0);
            areaProjetor = new Rect(px0 / dpi, py0 / dpi, parte.Width / dpi, parte.Height / dpi);
            bmpDisco = Recortar(bmpDisco, parte); bmpRaios1 = Recortar(bmpRaios1, parte); bmpRaios2 = Recortar(bmpRaios2, parte);

            PrepararTracos(painel, fora);
            InvalidateVisual();
        }

        /// <summary>Prepara o próximo quadro da animação (e do vídeo, se houver).</summary>
        public void Avancar()
        {
            if (revelador != null && midia.Movel && midia.Avancar(Agora)) revelador.Revelar();
            InvalidateVisual();
        }

        /// <summary>Repete a animação do holograma ligando.</summary>
        public void Ligar() { inicio = Agora; proximaFalha = inicio + 4; esperandoDesde = -1; }

        /// <summary>Recolhe a imagem para o disco enquanto a próxima é preparada.</summary>
        public void Esperar() { if (esperandoDesde < 0) esperandoDesde = Agora; }

        public bool Abrindo { get { return esperandoDesde >= 0 || Agora - inicio < DuracaoAbertura + 0.1; } }

        double Agora { get { return relogio.Elapsed.TotalSeconds; } }
        double Cx { get { return Margem + larg / 2; } }
        double Cy { get { return Margem + alt + DistanciaDisco; } }

        // ------------------------------------------------------------------
        //  Camadas fixas
        // ------------------------------------------------------------------

        BitmapSource Compor(int tw, int th, Action<DrawingContext> desenhar)
        {
            var v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (DrawingContext dc = v.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(k * dpi, k * dpi));
                desenhar(dc);
            }
            var alvo = new RenderTargetBitmap(tw, th, 96, 96, PixelFormats.Pbgra32);
            alvo.Render(v);
            alvo.Freeze();
            return alvo;
        }

        static BitmapSource Recortar(BitmapSource b, Int32Rect parte)
        {
            var copia = new WriteableBitmap(new CroppedBitmap(b, parte));   // cópia própria, para liberar o bitmap grande
            copia.Freeze();
            return copia;
        }

        void DesenharPainel(DrawingContext dc, Rect painel, Rect fora)
        {
            dc.DrawGeometry(Pincel(paleta.Fundo, 0.34), null, areaClique);
            dc.DrawGeometry(Pincel(paleta.Fundo, 0.30), null, recortePainel);

            dc.PushClip(recortePainel);
            int cols = Math.Max(3, (int)Math.Round(painel.Width / 30)), lins = Math.Max(3, (int)Math.Round(painel.Height / 24));
            Pen linha = Caneta(paleta.Medio, 0.50, 0.6);
            for (int c = 1; c < cols; c++) { double x = painel.X + painel.Width * c / cols; dc.DrawLine(linha, new Point(x, painel.Y), new Point(x, painel.Bottom)); }
            for (int l = 1; l < lins; l++) { double y = painel.Y + painel.Height * l / lins; dc.DrawLine(linha, new Point(painel.X, y), new Point(painel.Right, y)); }
            Brush no = Pincel(paleta.Claro, 0.55);
            for (int c = 1; c < cols; c++)
                for (int l = 1; l < lins; l++)
                    dc.DrawEllipse(no, null, new Point(painel.X + painel.Width * c / cols, painel.Y + painel.Height * l / lins), 0.9, 0.9);
            dc.Pop();
        }

        /// <summary>
        /// Encaixa a moldura em qualquer proporção: os cantos com detalhes mantêm o tamanho e só
        /// os trechos retos do meio esticam.
        /// </summary>
        void EsticarMoldura(DrawingContext dc, BitmapSource arte, double kp)
        {
            const int X0 = 24, Y0 = 12, W = 694, H = 533;     // moldura com 50 px de folga em volta
            int[] sx = { 0, 232, 370, W }, sy = { 0, 233, 328, H };
            double tw = larg + 2 * Margem, th = alt + 2 * Margem;
            double[] dx = { 0, sx[1] / PxMoldura, tw - (W - sx[2]) / PxMoldura, tw };
            double[] dy = { 0, sy[1] / PxMoldura, th - (H - sy[2]) / PxMoldura, th };
            for (int i = 0; i < 4; i++) { dx[i] = Math.Round(dx[i] * kp) / kp; dy[i] = Math.Round(dy[i] * kp) / kp; }

            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                {
                    var parte = new CroppedBitmap(arte, new Int32Rect(X0 + sx[c], Y0 + sy[r], sx[c + 1] - sx[c], sy[r + 1] - sy[r]));
                    dc.DrawImage(parte, new Rect(dx[c], dy[r], dx[c + 1] - dx[c], dy[r + 1] - dy[r]));
                }
        }

        /// <summary>Hachuras e linhas internas que aparecem na montagem de referência.</summary>
        void DesenharDetalhes(DrawingContext dc, Rect p)
        {
            Brush hachura = Pincel(paleta.Claro, 1);
            for (int i = 0; i < 4; i++)
            {
                Inclinada(dc, hachura, p.X + 16.5 + i * 9, p.Y + 11.5);
                Inclinada(dc, hachura, p.Right - 53.5 + i * 9, p.Bottom - 3.2);
            }
            Pen forte = Caneta(paleta.Claro, 0.90, 1.1), fraca = Caneta(paleta.Medio, 0.75, 0.7);
            Linha(dc, forte, p.X + 17, p.Y + 3, p.X + 6, p.Y + 13.5, p.X + 6, p.Y + 34);
            Linha(dc, fraca, p.X + 6, p.Y + 34, p.X + 6, p.Bottom - 26);
            Linha(dc, fraca, p.Right - 17, p.Y + 3, p.Right - 6, p.Y + 13.5, p.Right - 6, p.Y + p.Height * 0.5);
            Linha(dc, forte, p.Right - 6, p.Y + p.Height * 0.5, p.Right - 6, p.Bottom - 13.5, p.Right - 17, p.Bottom - 3);
        }

        static void Inclinada(DrawingContext dc, Brush b, double x, double y)
        {
            dc.DrawGeometry(b, null, Poligono(true, new Point(x, y), new Point(x + 4.4, y), new Point(x + 11.4, y - 8), new Point(x + 7, y - 8)));
        }

        static void Linha(DrawingContext dc, Pen caneta, params double[] xy)
        {
            var pts = new Point[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = new Point(xy[2 * i], xy[2 * i + 1]);
            dc.DrawGeometry(null, caneta, Poligono(false, pts));
        }

        void PrepararTracos(Rect painel, Rect fora)
        {
            var varredura = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, FaixaVarredura) };
            varredura.GradientStops.Add(new GradientStop(Alfa(paleta.Medio, 0), 0));
            varredura.GradientStops.Add(new GradientStop(Alfa(paleta.Medio, 0.38), 0.94));
            varredura.GradientStops.Add(new GradientStop(Alfa(paleta.Claro, 0.80), 0.97));
            varredura.GradientStops.Add(new GradientStop(Alfa(paleta.Claro, 0), 1));
            varredura.Freeze(); pincelVarredura = varredura;

            for (int i = 0; i <= NiveisAlfa; i++)
            {
                double a = (double)i / NiveisAlfa;
                var brilho = new RadialGradientBrush();
                brilho.GradientStops.Add(new GradientStop(Alfa(paleta.Quente, a), 0));
                brilho.GradientStops.Add(new GradientStop(Alfa(paleta.Claro, 0.65 * a), 0.22));
                brilho.GradientStops.Add(new GradientStop(Alfa(paleta.Medio, 0), 1));
                brilho.Freeze(); brilhos[i] = brilho;
                claros[i] = Pincel(paleta.Claro, a);
                quentes[i] = Pincel(paleta.Quente, a);
                ondas[i] = Caneta(paleta.Claro, a, 1);
                // Pontas retas, para os trechos do rastro não se sobreporem.
                var rastro = new Pen(quentes[i], 1.6); rastro.Freeze(); cometas[i] = rastro;
            }
            canetaArco = Caneta(paleta.Claro, 0.95, 1.3);
            canetaArcoFina = Caneta(paleta.Claro, 0.75, 0.9);

            contorno = Cantos(fora, ChanfroFora);
            passos = new double[contorno.Length + 1];
            for (int i = 0; i < contorno.Length; i++)
                passos[i + 1] = passos[i] + (contorno[(i + 1) % contorno.Length] - contorno[i]).Length;
            perimetro = passos[contorno.Length];

            if (poeira != null) return;      // as partículas continuam onde estavam ao trocar cor ou tamanho
            poeira = new Particula[16];
            for (int i = 0; i < poeira.Length; i++)
                poeira[i] = new Particula { X = 0.06 + 0.88 * acaso.NextDouble(), Y = acaso.NextDouble(), Tamanho = 0.5 + acaso.NextDouble() * 0.7, Fase = acaso.NextDouble() * 6.28, Ritmo = 0.5 + acaso.NextDouble() };
            faiscas = new Particula[12];
            for (int i = 0; i < faiscas.Length; i++)
                faiscas[i] = new Particula { X = acaso.NextDouble() * 2 - 1, Tamanho = 0.5 + acaso.NextDouble() * 0.6, Fase = acaso.NextDouble(), Ritmo = 0.22 + acaso.NextDouble() * 0.25 };
        }

        // ------------------------------------------------------------------
        //  Um quadro da animação
        // ------------------------------------------------------------------

        protected override void OnRender(DrawingContext dc)
        {
            if (revelador == null) return;
            double agora = Agora;
            double t = Animado ? agora : 2.0;
            double ligando = Animado ? Math.Min(1, (agora - inicio) / DuracaoAbertura) : 1;
            double projetorAceso = Math.Min(1, ligando / 0.35);
            double subida = 1 - Math.Pow(1 - Math.Max(0, (ligando - 0.25) / 0.75), 3);
            if (Animado && esperandoDesde >= 0) subida = Math.Pow(Math.Max(0, 1 - (agora - esperandoDesde) / 0.35), 2);
            double tremor = Animado ? 0.955 + 0.025 * Math.Sin(t * 11.3) + 0.02 * Math.Sin(t * 27.1 + 1) : 1;
            bool falhando = Animado && Falhar(agora);

            DesenharProjetor(dc, t, projetorAceso, tremor);

            // Camadas de opacidade e escala custam caro, então só existem enquanto fazem diferença.
            bool abrindo = subida < 1, apagado = abrindo || falhando;
            ModoDeEscala(abrindo ? BitmapScalingMode.Linear : BitmapScalingMode.NearestNeighbor);
            if (apagado) dc.PushOpacity(subida * (falhando ? 0.80 : 1));
            // A moldura inteira "sai" do disco quando o holograma liga.
            if (abrindo) dc.PushTransform(new ScaleTransform(0.35 + 0.65 * subida, Math.Max(0.001, subida), Cx * k, Cy * k));

            if (bmpCena != null && !falhando) Aplicar(dc, areaTela, bmpCena, tremor);
            else
            {
                dc.DrawImage(bmpPainel, areaTela);
                dc.PushTransform(new ScaleTransform(k, k));
                DesenharFoto(dc, falhando, tremor);
                dc.Pop();
                dc.DrawImage(bmpMoldura, areaTela);
            }

            dc.PushTransform(new ScaleTransform(k, k));
            DesenharPoeira(dc, t);
            if (Animado) DesenharVarredura(dc, t);
            if (Animado && !abrindo) { DesenharCometa(dc, t * 62); DesenharCometa(dc, t * 62 + perimetro / 2); }
            // Quase invisível: faz a janela aceitar o mouse em toda a área da moldura.
            dc.DrawGeometry(Pincel(Colors.Black, 0.008), null, areaClique);
            dc.Pop();

            if (abrindo) dc.Pop();
            if (apagado) dc.Pop();
        }

        void ModoDeEscala(BitmapScalingMode modo)
        {
            // Com as camadas já no tamanho da tela, copiar pixel a pixel é exato e mais rápido.
            if (RenderOptions.GetBitmapScalingMode(this) != modo) RenderOptions.SetBitmapScalingMode(this, modo);
        }

        void DesenharProjetor(DrawingContext dc, double t, double aceso, double tremor)
        {
            if (aceso < 1) dc.PushOpacity(aceso);
            Aplicar(dc, areaProjetor, bmpRaios1, 0.80 + 0.20 * Math.Sin(t * 1.9));
            Aplicar(dc, areaProjetor, bmpRaios2, 0.80 + 0.20 * Math.Sin(t * 1.9 + 2.6));
            Aplicar(dc, areaProjetor, bmpDisco, tremor);

            dc.PushTransform(new ScaleTransform(k, k));
            dc.DrawEllipse(Pincel(Colors.Black, 0.008), null, new Point(Cx, Cy), 50, 13.5);

            Arco(dc, canetaArco, 47, t * 24 + 100, 46);
            Arco(dc, canetaArco, 47, t * 24 + 220, 34);
            Arco(dc, canetaArco, 47, t * 24 + 340, 40);
            Arco(dc, canetaArcoFina, 34, -t * 38 + 20, 80);
            Arco(dc, canetaArcoFina, 34, -t * 38 + 200, 55);
            for (int i = 0; i < 4; i++) Arco(dc, canetaArcoFina, 19, t * 66 + i * 90, 38);

            if (Animado)
            {
                double onda = (t * 0.45) % 1;
                dc.DrawEllipse(null, ondas[Nivel(0.56 * (1 - onda))], new Point(Cx, Cy), 6 + 42 * onda, (6 + 42 * onda) * 0.27);

                double topo = Margem + alt - 2;
                foreach (Particula p in faiscas)
                {
                    double sobe = (p.Fase + t * p.Ritmo) % 1;
                    double y = Cy - 3 - sobe * (Cy - 3 - topo);
                    double x = Cx + p.X * (5 + 30 * sobe);
                    dc.DrawEllipse(quentes[Nivel(0.9 * Math.Sin(sobe * Math.PI))], null, new Point(x, y), p.Tamanho, p.Tamanho);
                }
            }
            double nucleo = 9 + 1.6 * Math.Sin(t * 3.1);
            dc.DrawEllipse(brilhos[Nivel(0.75)], null, new Point(Cx, Cy - 1), nucleo, nucleo * 0.62);
            dc.Pop();
            if (aceso < 1) dc.Pop();
        }

        void DesenharPoeira(DrawingContext dc, double t)
        {
            foreach (Particula p in poeira)
            {
                double x = areaFoto.X + areaFoto.Width * p.X + 4 * Math.Sin(t * 0.35 * p.Ritmo + p.Fase);
                double y = areaFoto.Y + areaFoto.Height * (1 - (1 - p.Y + t * 0.018 * p.Ritmo) % 1);
                // Os pontos flutuam atrás da foto: somem onde ela é opaca.
                double livre = 1 - revelador.Opacidade((x - areaFoto.X) / areaFoto.Width, (y - areaFoto.Y) / areaFoto.Height);
                double forca = livre * (0.45 + 0.35 * Math.Sin(t * 1.6 * p.Ritmo + p.Fase));
                if (forca < 0.03) continue;
                dc.DrawEllipse(brilhos[Nivel(forca)], null, new Point(x, y), p.Tamanho * 3.4, p.Tamanho * 3.4);
            }
        }

        void DesenharFoto(DrawingContext dc, bool falhando, double tremor)
        {
            if (!falhando)
            {
                Aplicar(dc, areaFoto, revelador.Resultado, tremor);
                return;
            }
            double faixa = areaFoto.Height / desvios.Length;
            for (int i = 0; i < desvios.Length; i++)
            {
                dc.PushClip(new RectangleGeometry(new Rect(areaFoto.X, areaFoto.Y + i * faixa, areaFoto.Width, faixa)));
                Rect r = areaFoto; r.Offset(desvios[i], 0);
                dc.DrawImage(revelador.Resultado, r);
                dc.Pop();
            }
        }

        void DesenharVarredura(DrawingContext dc, double t)
        {
            double y = areaFoto.Y - FaixaVarredura + (t % 4.2) / 3.0 * (areaFoto.Height + FaixaVarredura);
            double de = Math.Max(y, areaFoto.Y), ate = Math.Min(y + FaixaVarredura, areaFoto.Bottom);
            if (ate - de < 0.5) return;

            // A faixa acompanha os cantos cortados do painel, sem precisar de máscara.
            var alturas = new List<double> { de };
            if (de < areaFoto.Y + ChanfroPainel && ate > areaFoto.Y + ChanfroPainel) alturas.Add(areaFoto.Y + ChanfroPainel);
            if (de < areaFoto.Bottom - ChanfroPainel && ate > areaFoto.Bottom - ChanfroPainel) alturas.Add(areaFoto.Bottom - ChanfroPainel);
            alturas.Add(ate);
            var pts = new List<Point>();
            foreach (double h in alturas) pts.Add(new Point(areaFoto.X + Recuo(h), h - y));
            alturas.Reverse();
            foreach (double h in alturas) pts.Add(new Point(areaFoto.Right - Recuo(h), h - y));

            dc.PushTransform(new TranslateTransform(0, y));
            dc.DrawGeometry(pincelVarredura, null, Poligono(true, pts.ToArray()));
            dc.Pop();
        }

        double Recuo(double y)
        {
            return Math.Max(0, Math.Max(ChanfroPainel - (y - areaFoto.Y), ChanfroPainel - (areaFoto.Bottom - y)));
        }

        /// <summary>Ponto de luz que corre pela borda externa deixando rastro.</summary>
        void DesenharCometa(DrawingContext dc, double distancia)
        {
            const int Rastro = 14;
            Point antes = NoContorno(distancia);
            for (int i = 1; i <= Rastro; i++)
            {
                Point p = NoContorno(distancia - i * 2.6);
                dc.DrawLine(cometas[Nivel(Math.Pow(1 - (double)i / (Rastro + 1), 1.6))], antes, p);
                antes = p;
            }
            dc.DrawEllipse(brilhos[NiveisAlfa], null, NoContorno(distancia), 7, 7);
        }

        Point NoContorno(double d)
        {
            d = ((d % perimetro) + perimetro) % perimetro;
            for (int i = 0; i < contorno.Length; i++)
                if (d <= passos[i + 1])
                {
                    double f = (d - passos[i]) / (passos[i + 1] - passos[i]);
                    return contorno[i] + (contorno[(i + 1) % contorno.Length] - contorno[i]) * f;
                }
            return contorno[0];
        }

        /// <summary>De tempos em tempos o sinal "falha" por um instante e a foto se desloca em faixas.</summary>
        bool Falhar(double agora)
        {
            if (agora >= proximaFalha)
            {
                fimFalha = agora + 0.14 + acaso.NextDouble() * 0.16;
                proximaFalha = agora + 6 + acaso.NextDouble() * 8;
            }
            if (agora >= fimFalha) return false;
            for (int i = 0; i < desvios.Length; i++)
                desvios[i] = acaso.NextDouble() < 0.5 ? 0 : (acaso.NextDouble() - 0.5) * 16;
            return true;
        }

        static int Nivel(double alfa) { return Math.Max(0, Math.Min(NiveisAlfa, (int)Math.Round(alfa * NiveisAlfa))); }

        static void Aplicar(DrawingContext dc, Rect area, BitmapSource bmp, double opacidade)
        {
            var b = new ImageBrush(bmp) { Opacity = opacidade };
            if (bmp.IsFrozen) b.Freeze();        // no vídeo o bitmap é reescrito a cada quadro
            dc.DrawRectangle(b, null, area);
        }

        /// <summary>Arco de um anel deitado: gira no plano do disco, visto em perspectiva.</summary>
        void Arco(DrawingContext dc, Pen caneta, double raio, double grau, double abertura)
        {
            const int Partes = 12;
            var g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
                for (int i = 0; i <= Partes; i++)
                {
                    double a = (grau + abertura * i / Partes) * Math.PI / 180;
                    var p = new Point(Cx + raio * Math.Cos(a), Cy + raio * 0.27 * Math.Sin(a));
                    if (i == 0) c.BeginFigure(p, false, false); else c.LineTo(p, true, true);
                }
            g.Freeze();
            dc.DrawGeometry(null, caneta, g);
        }

        // ------------------------------------------------------------------
        //  Utilidades
        // ------------------------------------------------------------------

        public static Stream Recurso(string nome)
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(nome);
        }

        sealed class Camada { public int W, H; public byte[] Px; }
        static readonly Dictionary<string, Camada> originais = new Dictionary<string, Camada>();

        static Camada Original(string recurso)
        {
            Camada c;
            if (originais.TryGetValue(recurso, out c)) return c;
            using (Stream s = Recurso(recurso))
            {
                var img = new FormatConvertedBitmap(BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0);
                c = new Camada { W = img.PixelWidth, H = img.PixelHeight };
                c.Px = new byte[c.W * c.H * 4];
                img.CopyPixels(c.Px, c.W * 4, 0);
            }
            return originais[recurso] = c;
        }

        /// <summary>Carrega uma camada e, se pedido, passa as cores dela para a paleta escolhida.</summary>
        BitmapSource Tingir(string recurso, bool recolorir)
        {
            Camada c = Original(recurso);
            byte[] px = c.Px;
            if (recolorir)
            {
                var tab = new Color[256];
                for (int i = 0; i < 256; i++) tab[i] = paleta.Rampa(Math.Min(1, 0.08 + 1.12 * i / 255));
                px = (byte[])px.Clone();
                for (int i = 0; i < px.Length; i += 4)
                {
                    if (px[i + 3] == 0) continue;
                    Color cor = tab[(px[i] * 28 + px[i + 1] * 151 + px[i + 2] * 77) >> 8];
                    px[i] = cor.B; px[i + 1] = cor.G; px[i + 2] = cor.R;
                }
            }
            BitmapSource pronta = BitmapSource.Create(c.W, c.H, 96, 96, PixelFormats.Bgra32, null, px, c.W * 4);
            pronta.Freeze();
            return pronta;
        }

        static Point[] Cantos(Rect r, double c)
        {
            return new[]
            {
                new Point(r.X + c, r.Y), new Point(r.Right - c, r.Y), new Point(r.Right, r.Y + c), new Point(r.Right, r.Bottom - c),
                new Point(r.Right - c, r.Bottom), new Point(r.X + c, r.Bottom), new Point(r.X, r.Bottom - c), new Point(r.X, r.Y + c)
            };
        }

        static Geometry Octogono(Rect r, double c) { return Poligono(true, Cantos(r, c)); }

        static Geometry Poligono(bool fechado, params Point[] pts)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(pts[0], fechado, fechado);
                for (int i = 1; i < pts.Length; i++) c.LineTo(pts[i], true, false);
            }
            g.Freeze();
            return g;
        }

        static Color Alfa(Color c, double a) { return Color.FromArgb((byte)Math.Round(255 * a), c.R, c.G, c.B); }

        static readonly Dictionary<Color, Brush> pinceis = new Dictionary<Color, Brush>();
        static Brush Pincel(Color c, double a)
        {
            Color cor = Alfa(c, a);
            Brush b;
            if (!pinceis.TryGetValue(cor, out b)) { b = new SolidColorBrush(cor); b.Freeze(); pinceis[cor] = b; }
            return b;
        }

        static Pen Caneta(Color c, double a, double espessura)
        {
            var p = new Pen(Pincel(c, a), espessura) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            p.Freeze();
            return p;
        }
    }
}
