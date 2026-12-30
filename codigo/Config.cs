using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace Holograma
{
    /// <summary>
    /// Preferências num arquivo de texto ao lado do programa. Se a pasta não permitir escrita
    /// (Arquivos de Programas, por exemplo), usa a pasta de dados do usuário.
    /// </summary>
    public sealed class Config
    {
        public string Cor = "Azul";
        public double Matiz = 285, Intensidade = 1;   // usados quando Cor é "Personalizada"
        public double Escala = 0.8;
        public bool TemPosicao;
        public int X, Y;
        public bool Travado;
        public bool Animado = true;
        public bool Som;
        public Fundo Fundo = Fundo.Automatico;      // vale para a imagem atual; uma imagem nova volta ao automático
        /// <summary>
        /// Imagens são copiadas para a pasta de dados e aqui fica só o nome. Vídeos podem ser
        /// enormes, então fica o caminho completo do original. Vazio = demonstração.
        /// </summary>
        public string Midia = "";
        public string UltimaPasta = "";

        public readonly string Pasta;
        string Arquivo { get { return Path.Combine(Pasta, "holograma.ini"); } }
        public string CaminhoMidia { get { return Midia == "" ? "" : Path.Combine(Pasta, Midia); } }
        public Paleta Paleta { get { return Cor == Paleta.Personalizada ? Paleta.DoMatiz(Matiz, Intensidade) : Paleta.PorNome(Cor); } }

        public static string Programa { get { return Assembly.GetExecutingAssembly().Location; } }

        public Config()
        {
            Pasta = Path.Combine(Path.GetDirectoryName(Programa), "dados");
            if (!PodeEscrever(Pasta))
            {
                Pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Holograma");
                Directory.CreateDirectory(Pasta);
            }
            if (File.Exists(Arquivo)) Ler();
        }

        static bool PodeEscrever(string pasta)
        {
            try
            {
                Directory.CreateDirectory(pasta);
                string teste = Path.Combine(pasta, "teste.tmp");
                File.WriteAllText(teste, "");
                File.Delete(teste);
                return true;
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }

        void Ler()
        {
            var v = new Dictionary<string, string>();
            foreach (string linha in File.ReadAllLines(Arquivo))
            {
                int i = linha.IndexOf('=');
                if (i > 0) v[linha.Substring(0, i).Trim()] = linha.Substring(i + 1).Trim();
            }
            string s; double d; int x, y;
            if (v.TryGetValue("cor", out s)) Cor = s == Paleta.Personalizada ? s : Paleta.PorNome(s).Nome;
            if (v.TryGetValue("matiz", out s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) Matiz = Math.Max(0, Math.Min(360, d));
            if (v.TryGetValue("intensidade", out s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) Intensidade = Math.Max(0, Math.Min(1, d));
            if (v.TryGetValue("escala", out s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0)
                Escala = Math.Max(Janela.EscalaMinima, Math.Min(Janela.EscalaMaxima, d));
            string sx, sy;
            if (v.TryGetValue("x", out sx) && v.TryGetValue("y", out sy) && int.TryParse(sx, out x) && int.TryParse(sy, out y)) { X = x; Y = y; TemPosicao = true; }
            if (v.TryGetValue("travado", out s)) Travado = s == "sim";
            if (v.TryGetValue("animado", out s)) Animado = s == "sim";
            if (v.TryGetValue("som", out s)) Som = s == "sim";
            if (v.TryGetValue("fundo", out s)) Fundo = s == "remover" ? Fundo.Remover : s == "manter" ? Fundo.Manter : Fundo.Automatico;
            if (v.TryGetValue("pasta", out s)) UltimaPasta = s;
            if (v.TryGetValue("midia", out s) && s.IndexOfAny(Path.GetInvalidPathChars()) < 0) Midia = s;
        }

        public void Salvar()
        {
            var linhas = new List<string>
            {
                "cor=" + Cor,
                "matiz=" + Matiz.ToString("0.#", CultureInfo.InvariantCulture),
                "intensidade=" + Intensidade.ToString("0.##", CultureInfo.InvariantCulture),
                "escala=" + Escala.ToString("0.###", CultureInfo.InvariantCulture),
                "travado=" + SimNao(Travado),
                "animado=" + SimNao(Animado),
                "fundo=" + Fundo.ToString().ToLowerInvariant(),
                "som=" + SimNao(Som),
                "pasta=" + UltimaPasta,
                "midia=" + Midia
            };
            if (TemPosicao) { linhas.Add("x=" + X); linhas.Add("y=" + Y); }
            try { File.WriteAllLines(Arquivo, linhas); }
            catch (IOException) { }                    // arquivo em uso: a próxima mudança salva de novo
            catch (UnauthorizedAccessException) { }
        }

        static string SimNao(bool b) { return b ? "sim" : "nao"; }
    }
}
