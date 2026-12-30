using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using Windows.AI.MachineLearning;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.FaceAnalysis;
using Windows.Storage.Streams;

namespace Holograma
{
    /// <summary>
    /// Separa a pessoa do fundo com o modelo MODNet (licença Apache 2.0), executado pelo Windows ML.
    /// Tudo acontece neste computador; a foto não é enviada a lugar nenhum.
    /// </summary>
    public static class Recorte
    {
        const int Lado = 512;

        /// <summary>
        /// Opacidade de cada pixel (0 fundo, 1 pessoa), ou null se não houver ninguém reconhecível
        /// na imagem ou se este Windows não tiver o recurso.
        /// </summary>
        /// <param name="mesmoSemDestaque">Recorta ainda que a foto pareça uma cena, porque foi pedido no menu.</param>
        public static float[] Pessoa(byte[] bgra, int w, int h, bool mesmoSemDestaque)
        {
            double e = (double)Lado / Math.Min(w, h);
            int mw = Math.Max(1, (int)Math.Round(Math.Min(w * e, Lado * 2.5) / 32)) * 32;
            int mh = Math.Max(1, (int)Math.Round(Math.Min(h * e, Lado * 2.5) / 32)) * 32;

            var canais = new float[3 * mw * mh];
            for (int c = 0; c < 3; c++)
            {
                var plano = new float[w * h];
                for (int i = 0; i < plano.Length; i++) plano[i] = bgra[i * 4 + 2 - c] / 127.5f - 1;
                Array.Copy(Redimensionar(plano, w, h, mw, mh), 0, canais, c * mw * mh, mw * mh);
            }

            float[] m;
            try { m = Executar(canais, mw, mh); }
            catch (Exception) { return null; }      // Windows sem o recurso, falta de memória: a foto é usada sem recorte
            if (!Limpar(m, mw, mh)) return null;
            m = Redimensionar(m, mw, mh, w, h);
            return mesmoSemDestaque || EhAssunto(bgra, m, w, h) ? m : null;
        }

        /// <summary>
        /// A pessoa recortada é o assunto da foto? Sim se o rosto dela aparece, ou se ela tem luz
        /// própria. Mãos e silhuetas escuras na frente de um palco não são: ali a luz, que é o que o
        /// holograma mostra, está no fundo.
        /// </summary>
        static bool EhAssunto(byte[] bgra, float[] m, int w, int h)
        {
            var frente = new int[256]; var fundo = new int[256];
            int nf = 0, nb = 0;
            var cinza = new float[w * h];
            for (int i = 0; i < m.Length; i++)
            {
                int y = (bgra[i * 4] * 28 + bgra[i * 4 + 1] * 151 + bgra[i * 4 + 2] * 77) >> 8;
                cinza[i] = y;
                if (m[i] > 0.8f) { frente[y]++; nf++; } else if (m[i] < 0.2f) { fundo[y]++; nb++; }
            }
            int claroFrente = Revelador.Percentil(frente, nf, 0.90), medioFrente = Revelador.Percentil(frente, nf, 0.75);
            int claroFundo = nb == 0 ? 0 : Revelador.Percentil(fundo, nb, 0.90);
            if (claroFrente >= 60 && medioFrente >= claroFundo * 0.35) return true;

            try { return TemRosto(cinza, m, w, h); }
            catch (Exception) { return false; }      // Windows sem detector de rostos
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool TemRosto(float[] cinza, float[] m, int w, int h)
        {
            if (!FaceDetector.IsSupported) return false;
            double e = Math.Min(1, 900.0 / Math.Max(w, h));
            int dw = Math.Max(1, (int)(w * e)), dh = Math.Max(1, (int)(h * e));
            float[] menor = Redimensionar(cinza, w, h, dw, dh);
            var px = new byte[dw * dh];
            for (int i = 0; i < px.Length; i++) px[i] = (byte)Math.Max(0, Math.Min(255, menor[i]));

            using (var escritor = new DataWriter())
            using (var bitmap = new SoftwareBitmap(BitmapPixelFormat.Gray8, dw, dh))
            {
                escritor.WriteBytes(px);
                bitmap.CopyFromBuffer(escritor.DetachBuffer());
                FaceDetector detector = Esperar(FaceDetector.CreateAsync());
                foreach (DetectedFace r in Esperar(detector.DetectFacesAsync(bitmap)))
                {
                    int cx = (int)((r.FaceBox.X + r.FaceBox.Width / 2.0) / e), cy = (int)((r.FaceBox.Y + r.FaceBox.Height / 2.0) / e);
                    if (m[Math.Min(h - 1, cy) * w + Math.Min(w - 1, cx)] > 0.5f) return true;
                }
                return false;
            }
        }

        static T Esperar<T>(IAsyncOperation<T> tarefa)
        {
            while (tarefa.Status == AsyncStatus.Started) Thread.Sleep(1);
            return tarefa.GetResults();
        }

        // Separado para que um Windows sem o recurso falhe aqui dentro, e não ao carregar a classe.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static float[] Executar(float[] canais, int w, int h)
        {
            var memoria = new InMemoryRandomAccessStream();
            using (Stream origem = Projecao.Recurso("modnet.onnx"))
            using (var leitor = new BinaryReader(origem))
            using (var escritor = new DataWriter(memoria))
            {
                escritor.WriteBytes(leitor.ReadBytes((int)origem.Length));
                var gravacao = escritor.StoreAsync();
                while (gravacao.Status == AsyncStatus.Started) Thread.Sleep(1);
                gravacao.GetResults();
                escritor.DetachStream();
            }
            memoria.Seek(0);

            using (memoria)
            using (LearningModel modelo = LearningModel.LoadFromStream(RandomAccessStreamReference.CreateFromStream(memoria)))
            using (var sessao = new LearningModelSession(modelo, new LearningModelDevice(LearningModelDeviceKind.Cpu)))
            {
                var ligacao = new LearningModelBinding(sessao);
                ligacao.Bind("input", TensorFloat.CreateFromArray(new long[] { 1, 3, h, w }, canais));
                var saida = (TensorFloat)sessao.Evaluate(ligacao, "").Outputs["output"];
                var m = new float[w * h];
                int i = 0;
                foreach (float v in saida.GetAsVectorView()) m[i++] = v < 0 ? 0 : v > 1 ? 1 : v;
                return m;
            }
        }

        /// <summary>
        /// Tira pedaços soltos (alguém cortado na beirada) e tapa furos dentro da silhueta.
        /// Devolve false quando a máscara não parece uma pessoa.
        /// </summary>
        static bool Limpar(float[] m, int w, int h)
        {
            int total = w * h, cheios = 0, duvida = 0;
            for (int i = 0; i < total; i++) { if (m[i] > 0.5f) cheios++; if (m[i] > 0.15f && m[i] < 0.85f) duvida++; }
            if (cheios < total * 0.04 || cheios > total * 0.97 || duvida > cheios * 0.30) return false;

            // Encolher a máscara rompe as pontes finas entre a pessoa principal e os pedaços soltos.
            const int Raio = 9;
            var solido = new bool[total];
            for (int i = 0; i < total; i++) solido[i] = m[i] > 0.92f;
            bool[] miolo = Encolher(solido, w, h, Raio);
            int[] grupo; List<int> tamanhos = Agrupar(miolo, w, h, out grupo);
            if (tamanhos.Count == 0) return false;
            int maior = 0;
            foreach (int t in tamanhos) maior = Math.Max(maior, t);

            // Cada pixel fica com o miolo mais próximo; só sobrevivem os de miolo grande.
            var fila = new Queue<int>();
            var dono = new int[total];
            for (int i = 0; i < total; i++) { dono[i] = grupo[i]; if (grupo[i] > 0) fila.Enqueue(i); }
            while (fila.Count > 0)
            {
                int i = fila.Dequeue(), x = i % w, y = i / w;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int j = ny * w + nx;
                    if (dono[j] != 0 || m[j] < 0.03f) continue;
                    dono[j] = dono[i]; fila.Enqueue(j);
                }
            }
            var tirado = new float[total]; bool tirou = false;
            for (int i = 0; i < total; i++)
                if (dono[i] == 0 || tamanhos[dono[i] - 1] < maior * 0.15)
                {
                    if (m[i] > 0.5f) { tirado[i] = 1; tirou = true; }
                    m[i] = 0;
                }
            if (tirou)
            {
                // Onde um pedaço foi arrancado sobra uma beirada quebrada; aqui ela é arredondada.
                float[] perto = Revelador.Desfocar(tirado, w, h, 14);
                float[] macia = Revelador.Desfocar(Revelador.Desfocar(m, w, h, 9), w, h, 9);
                for (int i = 0; i < total; i++)
                {
                    float quanto = Math.Min(1, perto[i] * 12);
                    if (quanto > 0) m[i] += ((float)Revelador.Suave(0.42, 0.62, macia[i]) - m[i]) * quanto;
                }
            }

            // Furo é fundo que não alcança a beirada da imagem. Só os pequenos: um vão entre braço e corpo é real.
            var vazio = new bool[total];
            for (int i = 0; i < total; i++) vazio[i] = m[i] < 0.9f;
            int[] buraco; List<int> areas = Agrupar(vazio, w, h, out buraco);
            var aberto = new bool[areas.Count + 1];
            for (int x = 0; x < w; x++) { aberto[buraco[x]] = true; aberto[buraco[(h - 1) * w + x]] = true; }
            for (int y = 0; y < h; y++) { aberto[buraco[y * w]] = true; aberto[buraco[y * w + w - 1]] = true; }
            for (int i = 0; i < total; i++)
                if (buraco[i] > 0 && !aberto[buraco[i]] && areas[buraco[i] - 1] < total * 0.006) m[i] = 1;
            return true;
        }

        static bool[] Encolher(bool[] a, int w, int h, int raio)
        {
            var b = new bool[a.Length]; var c = new bool[a.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool v = true;
                    for (int d = -raio; d <= raio && v; d++) v = a[y * w + Math.Max(0, Math.Min(w - 1, x + d))];
                    b[y * w + x] = v;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool v = true;
                    for (int d = -raio; d <= raio && v; d++) v = b[Math.Max(0, Math.Min(h - 1, y + d)) * w + x];
                    c[y * w + x] = v;
                }
            return c;
        }

        /// <summary>Numera as regiões ligadas (a partir de 1) e devolve o tamanho de cada uma.</summary>
        static List<int> Agrupar(bool[] a, int w, int h, out int[] grupo)
        {
            grupo = new int[a.Length];
            var tamanhos = new List<int>();
            var pilha = new Stack<int>();
            for (int s = 0; s < a.Length; s++)
            {
                if (!a[s] || grupo[s] != 0) continue;
                int id = tamanhos.Count + 1, n = 0;
                grupo[s] = id; pilha.Push(s);
                while (pilha.Count > 0)
                {
                    int i = pilha.Pop(), x = i % w, y = i / w; n++;
                    if (x > 0 && a[i - 1] && grupo[i - 1] == 0) { grupo[i - 1] = id; pilha.Push(i - 1); }
                    if (x < w - 1 && a[i + 1] && grupo[i + 1] == 0) { grupo[i + 1] = id; pilha.Push(i + 1); }
                    if (y > 0 && a[i - w] && grupo[i - w] == 0) { grupo[i - w] = id; pilha.Push(i - w); }
                    if (y < h - 1 && a[i + w] && grupo[i + w] == 0) { grupo[i + w] = id; pilha.Push(i + w); }
                }
                tamanhos.Add(n);
            }
            return tamanhos;
        }

        /// <summary>Muda o tamanho de um canal: média ao reduzir, interpolação ao ampliar.</summary>
        static float[] Redimensionar(float[] a, int w, int h, int nw, int nh)
        {
            var meio = new float[nw * h];
            float[] pesos; int[] inicios; int n;
            Pesos(w, nw, out pesos, out inicios, out n);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < nw; x++)
                {
                    float s = 0;
                    for (int k = 0; k < n; k++) s += pesos[x * n + k] * a[y * w + Math.Max(0, Math.Min(w - 1, inicios[x] + k))];
                    meio[y * nw + x] = s;
                }
            var fim = new float[nw * nh];
            Pesos(h, nh, out pesos, out inicios, out n);
            for (int y = 0; y < nh; y++)
                for (int k = 0; k < n; k++)
                {
                    float p = pesos[y * n + k];
                    if (p == 0) continue;
                    int o = Math.Max(0, Math.Min(h - 1, inicios[y] + k)) * nw;
                    for (int x = 0; x < nw; x++) fim[y * nw + x] += p * meio[o + x];
                }
            return fim;
        }

        static void Pesos(int de, int para, out float[] pesos, out int[] inicios, out int n)
        {
            double razao = (double)de / para, raio = Math.Max(1, razao);
            n = (int)Math.Ceiling(raio) * 2 + 1;
            pesos = new float[para * n]; inicios = new int[para];
            for (int i = 0; i < para; i++)
            {
                double centro = (i + 0.5) * razao - 0.5, soma = 0;
                inicios[i] = (int)Math.Floor(centro - raio) + 1;
                for (int k = 0; k < n; k++)
                {
                    double p = Math.Max(0, 1 - Math.Abs(inicios[i] + k - centro) / raio);
                    pesos[i * n + k] = (float)p; soma += p;
                }
                for (int k = 0; k < n; k++) pesos[i * n + k] /= (float)soma;
            }
        }
    }
}
