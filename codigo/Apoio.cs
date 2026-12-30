using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Holograma
{
    /// <summary>
    /// Janela invisível que recebe o foco e é "dona" do menu e das janelas de escolha.
    /// O holograma não pode fazer esse papel: ele vive atrás de tudo, e o Windows levaria junto
    /// para o fundo qualquer janela que pertencesse a ele.
    /// </summary>
    public sealed class Apoio : Window
    {
        IntPtr hwnd;

        public Apoio()
        {
            Title = "Holograma";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = 1; Height = 1;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x80);     // fora do Alt+Tab
        }

        /// <summary>Aparece junto ao mouse, no monitor em uso, e assume o foco antes de qualquer menu abrir.</summary>
        public void Assumir()
        {
            if (hwnd == IntPtr.Zero) new WindowInteropHelper(this).EnsureHandle();
            PONTO p; GetCursorPos(out p);
            SetWindowPos(hwnd, IntPtr.Zero, p.X, p.Y, 0, 0, 1 | 4 | 16);    // só move
            if (!IsVisible) Show();
            SetForegroundWindow(hwnd);
            Activate();
        }

        [StructLayout(LayoutKind.Sequential)] struct PONTO { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out PONTO p);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    }
}
