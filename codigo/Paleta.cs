using System;
using System.Windows.Media;

namespace Holograma
{
    /// <summary>Cores de um holograma, da sombra ao ponto mais quente da luz.</summary>
    public sealed class Paleta
    {
        public const string Personalizada = "Personalizada";

        public readonly string Nome;
        public readonly Color Fundo, Medio, Claro, Quente, Feixe;

        Paleta(string nome, Color fundo, Color medio, Color claro, Color quente, Color feixe)
        {
            Nome = nome; Fundo = fundo; Medio = medio; Claro = claro; Quente = quente; Feixe = feixe;
        }

        Paleta(string nome, uint fundo, uint medio, uint claro, uint quente, uint feixe)
            : this(nome, Rgb(fundo), Rgb(medio), Rgb(claro), Rgb(quente), Rgb(feixe)) { }

        /// <summary>A primeira é a das imagens originais, usadas sem recolorir.</summary>
        public static readonly Paleta[] Todas =
        {
            new Paleta("Azul",     0x001E82, 0x0A78F5, 0x5AD2FF, 0xD2F8FF, 0x007896),
            new Paleta("Ciano",    0x003C46, 0x00A0AA, 0x6EF5F0, 0xE1FFFC, 0x007864),
            new Paleta("Verde",    0x003C14, 0x0AA046, 0x78FFA0, 0xE1FFE6, 0x3C7800),
            new Paleta("Roxo",     0x28006E, 0x8232F0, 0xD296FF, 0xF8E6FF, 0x820A82),
            new Paleta("Vermelho", 0x500008, 0xDC1E28, 0xFF8C82, 0xFFEBE1, 0x824600),
            new Paleta("Âmbar",    0x461E00, 0xE67800, 0xFFC85A, 0xFFF5D7, 0x785A00)
        };

        public static Paleta PorNome(string nome)
        {
            foreach (Paleta p in Todas) if (p.Nome == nome) return p;
            return Todas[0];
        }

        /// <summary>Monta as cinco cores a partir de um matiz (0 a 360) e de uma intensidade (0 a 1).</summary>
        public static Paleta DoMatiz(double matiz, double forca)
        {
            return new Paleta(Personalizada,
                Hsv(matiz + 8, forca, 0.46), Hsv(matiz, 0.95 * forca, 0.94), Hsv(matiz - 8, 0.60 * forca, 1),
                Hsv(matiz - 8, 0.16 * forca, 1), Hsv(matiz - 14, forca, 0.55));
        }

        public static Color Hsv(double h, double s, double v)
        {
            h = ((h % 360) + 360) % 360 / 60;
            double c = v * s, x = c * (1 - Math.Abs(h % 2 - 1)), m = v - c, r = 0, g = 0, b = 0;
            if (h < 1) { r = c; g = x; } else if (h < 2) { r = x; g = c; } else if (h < 3) { g = c; b = x; }
            else if (h < 4) { g = x; b = c; } else if (h < 5) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
        }

        /// <summary>Cor correspondente a uma intensidade de luz, de 0 (sombra) a 1.</summary>
        public Color Rampa(double v)
        {
            if (v < 0.45) return Misturar(Fundo, Medio, v / 0.45);
            if (v < 0.88) return Misturar(Medio, Claro, (v - 0.45) / 0.43);
            return Misturar(Claro, Quente, (v - 0.88) / 0.12 * 0.45);
        }

        static Color Misturar(Color a, Color b, double t)
        {
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        static Color Rgb(uint rgb) { return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb); }
    }
}
