using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Holograma
{
    /// <summary>
    /// Janela transparente que mora na área de trabalho: atrás de todos os programas, fora da
    /// barra de tarefas e do Alt+Tab, e ainda visível quando se usa Win+D.
    /// </summary>
    public sealed class Janela : Window
    {
        public const double EscalaMinima = 0.45, EscalaMaxima = 2.5;
        const string NomeAuxiliar = "HologramaAuxiliar";

        readonly Config config;
        readonly Projecao projecao = new Projecao();
        readonly DispatcherTimer quadros, vigia;
        readonly DispatcherTimer nitidez;
        HwndSource auxiliar;
        IntPtr hwnd;
        bool mostrandoDesktop, coberta, posicionada, arrastando;
        int pegoX, pegoY;           // onde o mouse segurou a janela
        Midia midia;

        public event Action PedirMenu;
        public event Action<string> ArquivoSolto;

        public Janela(Config config)
        {
            this.config = config;
            Title = "Holograma";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            AllowDrop = true;
            Width = 300; Height = 300;
            projecao.HorizontalAlignment = HorizontalAlignment.Left;
            projecao.VerticalAlignment = VerticalAlignment.Top;
            Content = projecao;

            quadros = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
            quadros.Tick += delegate { projecao.Avancar(); };
            vigia = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            vigia.Tick += delegate { Vigiar(); };
            nitidez = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            nitidez.Tick += delegate { nitidez.Stop(); Redesenhar(); config.Salvar(); };
        }

        double EscalaTela { get { return VisualTreeHelper.GetDpi(this).DpiScaleX; } }

        // ------------------------------------------------------------------
        //  O que o menu comanda
        // ------------------------------------------------------------------

        public void Projetar(Midia nova)
        {
            Midia antiga = midia;
            midia = nova;
            Redesenhar();
            projecao.Ligar();
            if (antiga != null) antiga.Dispose();
        }

        /// <summary>Recolhe o holograma até a próxima chamada de Projetar ou Retomar.</summary>
        public void Esperar() { projecao.Esperar(); AtualizarRitmo(); }
        public void Retomar() { projecao.Ligar(); AtualizarRitmo(); }

        public void Redesenhar()
        {
            if (midia == null || hwnd == IntPtr.Zero) return;
            projecao.Animado = config.Animado;
            projecao.Montar(midia, config.Paleta, config.Escala, EscalaTela);
            AjustarTamanho();
            Cursor = config.Travado ? Cursors.Arrow : Cursors.SizeAll;
            AtualizarRitmo();
        }

        /// <summary>
        /// Muda o tamanho mantendo o disco projetor no mesmo lugar. Na primeira vez, põe a janela
        /// exatamente onde ela foi deixada.
        /// </summary>
        void AjustarTamanho()
        {
            RECT r; GetWindowRect(hwnd, out r);
            int w = (int)Math.Ceiling(projecao.LarguraTotal * EscalaTela), h = (int)Math.Ceiling(projecao.AlturaTotal * EscalaTela);
            if (!posicionada && config.TemPosicao)
            {
                posicionada = true;
                SetWindowPos(hwnd, IntPtr.Zero, config.X, config.Y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
                return;
            }
            if (r.Right - r.Left == w && r.Bottom - r.Top == h) return;
            int x = r.Left + (r.Right - r.Left - w) / 2, y = r.Bottom - h;
            SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
            if (posicionada) GuardarPosicao();
        }

        public void PosicaoInicial()
        {
            // Canto inferior esquerdo da tela principal, como na imagem de referência.
            Rect area = SystemParameters.WorkArea;
            double e = EscalaTela;
            int x = (int)((area.Left + 54) * e - projecao.MargemVisivel * e);
            int y = (int)(area.Bottom * e - projecao.AlturaTotal * e + 6);
            SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            posicionada = true;
            GuardarPosicao();
        }

        void GuardarPosicao()
        {
            RECT r; GetWindowRect(hwnd, out r);
            config.X = r.Left; config.Y = r.Top; config.TemPosicao = true;
            config.Salvar();
        }

        // ------------------------------------------------------------------
        //  Mouse
        // ------------------------------------------------------------------

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (config.Travado || !CaptureMouse()) return;
            PONTO p; RECT r;
            GetCursorPos(out p); GetWindowRect(hwnd, out r);
            pegoX = p.X - r.Left; pegoY = p.Y - r.Top;
            arrastando = true;
        }

        // Arrasto próprio: o do Windows exigiria dar foco ao holograma, que precisa ficar no fundo.
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!arrastando) return;
            PONTO p; GetCursorPos(out p);
            SetWindowPos(hwnd, IntPtr.Zero, p.X - pegoX, p.Y - pegoY, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            ReleaseMouseCapture();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (!arrastando) return;
            arrastando = false;
            GuardarPosicao();
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            if (PedirMenu != null) PedirMenu();
        }

        void Rolar(int passo)
        {
            if (config.Travado) return;
            config.Escala = Math.Max(EscalaMinima, Math.Min(EscalaMaxima, config.Escala * Math.Pow(1.06, passo / 120.0)));
            nitidez.Stop(); nitidez.Start();
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        protected override void OnDrop(DragEventArgs e)
        {
            var arquivos = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (arquivos != null && arquivos.Length > 0 && ArquivoSolto != null) ArquivoSolto(arquivos[0]);
        }

        // ------------------------------------------------------------------
        //  Presença na área de trabalho
        // ------------------------------------------------------------------

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
            HwndSource.FromHwnd(hwnd).AddHook(Mensagens);

            // Janela invisível mantida no fundo da pilha. Quando a área de trabalho passa por
            // cima dela, é porque o usuário pediu "mostrar área de trabalho" (Win+D).
            auxiliar = new HwndSource(new HwndSourceParameters(NomeAuxiliar)
            {
                WindowStyle = unchecked((int)(WS_POPUP | WS_DISABLED)), ExtendedWindowStyle = WS_EX_TOOLWINDOW, Width = 0, Height = 0
            });
            SetWindowPos(auxiliar.Handle, HWND_BOTTOM, 0, 0, 0, 0, MESMO_LUGAR);

            if (config.TemPosicao)
                SetWindowPos(hwnd, IntPtr.Zero, config.X, config.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, MESMO_LUGAR);
            vigia.Start();
        }

        protected override void OnDpiChanged(DpiScale antes, DpiScale depois)
        {
            base.OnDpiChanged(antes, depois);
            Dispatcher.BeginInvoke(new Action(Redesenhar), DispatcherPriority.Loaded);
        }

        IntPtr Mensagens(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool tratada)
        {
            if (msg == WM_MOUSEACTIVATE) { tratada = true; return new IntPtr(MA_NOACTIVATE); }
            if (msg == WM_MOUSEWHEEL)
            {
                // A própria mensagem diz se o Ctrl estava pressionado; sem foco, o WPF não saberia.
                long dados = w.ToInt64();
                if ((dados & MK_CONTROL) != 0) Rolar((short)(dados >> 16));
                tratada = true;
                return IntPtr.Zero;
            }
            if (msg == WM_WINDOWPOSCHANGING && !mostrandoDesktop)
            {
                // Qualquer tentativa de trazer a janela para a frente termina no fundo.
                var pos = (WINDOWPOS)Marshal.PtrToStructure(l, typeof(WINDOWPOS));
                if ((pos.flags & SWP_NOZORDER) == 0 && pos.hwndInsertAfter != HWND_NOTOPMOST)
                {
                    pos.hwndInsertAfter = HWND_BOTTOM;
                    pos.flags |= SWP_NOOWNERZORDER;
                    Marshal.StructureToPtr(pos, l, false);
                }
            }
            return IntPtr.Zero;
        }

        void Vigiar()
        {
            bool desktop = DesktopPorCima();
            if (desktop != mostrandoDesktop)
            {
                if (desktop)
                {
                    mostrandoDesktop = true;
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, MESMO_LUGAR);
                }
                else
                {
                    SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, MESMO_LUGAR);
                    mostrandoDesktop = false;
                    SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, MESMO_LUGAR);
                }
            }

            if (MonitorFromWindow(hwnd, 0) == IntPtr.Zero) PosicaoInicial();   // o monitor foi desconectado

            bool agora = !desktop && CobertaPorPrograma();
            coberta = agora;
            if (DeveAnimar != quadros.IsEnabled) AtualizarRitmo();
        }

        /// <summary>
        /// Sem ninguém olhando, a animação para e não gasta processador. A abertura sempre vai até
        /// o fim, para o holograma nunca ficar congelado pela metade.
        /// </summary>
        bool DeveAnimar { get { return config.Animado && (!coberta || projecao.Abrindo); } }

        void AtualizarRitmo()
        {
            bool visivel = DeveAnimar;
            if (visivel) quadros.Start(); else { quadros.Stop(); projecao.InvalidateVisual(); }
            // Com o som ligado, o vídeo continua tocando mesmo atrás de outra janela.
            if (midia != null) midia.Tocar(visivel || (config.Animado && config.Som));
        }

        static bool DesktopPorCima()
        {
            IntPtr area = FindWindow("Progman", null);
            if (area != IntPtr.Zero && FindWindowEx(area, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero)
            {
                area = IntPtr.Zero;
                IntPtr w = IntPtr.Zero;
                while ((w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
                    if (FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) { area = w; break; }
            }
            return area != IntPtr.Zero && IsWindowVisible(area) && FindWindowEx(IntPtr.Zero, area, null, NomeAuxiliar) != IntPtr.Zero;
        }

        bool CobertaPorPrograma()
        {
            IntPtr f = GetForegroundWindow();
            if (f == IntPtr.Zero || f == hwnd || !IsWindowVisible(f) || IsIconic(f)) return false;
            var classe = new StringBuilder(64);
            GetClassName(f, classe, classe.Capacity);
            string c = classe.ToString();
            if (c == "Progman" || c == "WorkerW") return false;
            int oculta;       // janela que existe mas o Windows não está mostrando (outra área de trabalho virtual)
            if (DwmGetWindowAttribute(f, DWMWA_CLOAKED, out oculta, 4) == 0 && oculta != 0) return false;
            RECT a, b;
            GetWindowRect(f, out a); GetWindowRect(hwnd, out b);
            return a.Left <= b.Left && a.Top <= b.Top && a.Right >= b.Right && a.Bottom >= b.Bottom;
        }

        // ------------------------------------------------------------------
        //  Windows
        // ------------------------------------------------------------------

        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, MK_CONTROL = 8, DWMWA_CLOAKED = 14, WM_MOUSEWHEEL = 0x20A, WM_MOUSEACTIVATE = 0x21, WM_WINDOWPOSCHANGING = 0x46, MA_NOACTIVATE = 3;
        const uint WS_POPUP = 0x80000000, WS_DISABLED = 0x08000000;
        const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 16, SWP_NOOWNERZORDER = 0x200;
        const uint MESMO_LUGAR = SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
        static readonly IntPtr HWND_BOTTOM = new IntPtr(1), HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

        [StructLayout(LayoutKind.Sequential)] struct PONTO { public int X, Y; }

        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int atributo, out int valor, int tamanho);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out PONTO p);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string classe, string titulo);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr pai, IntPtr depois, string classe, string titulo);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    }
}
