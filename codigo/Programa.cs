using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Bandeja = System.Windows.Forms;

[assembly: AssemblyTitle("Holograma")]
[assembly: AssemblyProduct("Holograma")]
[assembly: AssemblyDescription("Projeta uma imagem ou vídeo como holograma na área de trabalho")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Holograma
{
    public sealed class Programa : Application
    {
        const string ChaveInicio = @"Software\Microsoft\Windows\CurrentVersion\Run";

        Config config;
        Janela janela;
        Apoio apoio;
        ContextMenu menu;
        Midia atual;
        int ultimoPedido;         // só a mídia pedida por último vai para a tela
        bool escolhendo;          // há uma janela de escolha aberta
        Bandeja.NotifyIcon icone;

        [STAThread]
        public static void Main()
        {
            bool primeira;
            using (var unica = new Mutex(true, "Holograma-na-area-de-trabalho", out primeira))
            {
                if (!primeira)
                {
                    MessageBox.Show("O Holograma já está aberto. Procure o ícone dele perto do relógio.", "Holograma");
                    return;
                }
                new Programa().Run();
                GC.KeepAlive(unica);
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Resources = (ResourceDictionary)XamlReader.Parse(Estilo.Menu);

            // Numa janela tão pequena o processador dá conta, e a placa de vídeo reservaria uns 300 MB.
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

            config = new Config();
            janela = new Janela(config);
            apoio = new Apoio();
            janela.PedirMenu += AbrirMenu;
            janela.ArquivoSolto += delegate(string arquivo) { UsarArquivo(arquivo); };

            icone = new Bandeja.NotifyIcon { Text = "Holograma", Visible = true };
            using (Stream s = Projecao.Recurso("holograma.ico"))
                icone.Icon = new System.Drawing.Icon(s, Bandeja.SystemInformation.SmallIconSize);
            icone.MouseUp += delegate { AbrirMenu(); };

            bool primeiraVez = !config.TemPosicao;
            janela.Show();
            CarregarAtual(null);
            if (primeiraVez)
            {
                janela.PosicaoInicial();      // a primeira vez é sempre a demonstração, que abre na hora
                icone.ShowBalloonTip(8000, "Holograma ligado", "Clique com o botão direito nele para trocar a imagem ou o vídeo, a cor e o tamanho.", Bandeja.ToolTipIcon.None);
            }
            if (IniciaComWindows) IniciaComWindows = true;   // atualiza o caminho se o programa mudou de pasta
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (icone != null) icone.Dispose();
            base.OnExit(e);
        }

        // ------------------------------------------------------------------
        //  Imagem ou vídeo
        // ------------------------------------------------------------------

        void Projetar(Midia nova) { atual = nova; janela.Projetar(nova); }

        void ProjetarDemonstracao()
        {
            ultimoPedido++;
            using (Stream s = Projecao.Recurso("demo.png")) Projetar(Midia.AbrirImagem(s, Fundo.Manter, null));
        }

        /// <summary>Mostra o que está salvo. Se o arquivo sumiu, avisa e volta para a demonstração.</summary>
        void CarregarAtual(Action<Midia> depois)
        {
            string arquivo = config.CaminhoMidia;
            if (arquivo == "") { ProjetarDemonstracao(); return; }
            Action<string> falhou = delegate(string motivo)
            {
                ProjetarDemonstracao();
                Avisar("Não deu para abrir " + System.IO.Path.GetFileName(arquivo), motivo);
            };
            Action<Midia> pronto = delegate(Midia m) { Projetar(m); if (depois != null) depois(m); };
            if (!File.Exists(arquivo)) { falhou("O arquivo foi movido ou apagado. Clique com o botão direito no holograma para escolher outro."); return; }
            if (Midia.EhVideo(arquivo)) AbrirVideo(arquivo, pronto, falhou);
            else AbrirImagem(arquivo, config.Fundo, config.Fundo == Fundo.Remover ? LerRecorte(arquivo) : null, delegate(Midia m)
            {
                if (config.Fundo == Fundo.Automatico) Decidir(m);
                GuardarRecorte(m);
                pronto(m);
            }, falhou);
        }

        /// <summary>Guarda a decisão automática, para não refazer a análise a cada abertura.</summary>
        void Decidir(Midia m)
        {
            config.Fundo = m.Recortada ? Fundo.Remover : Fundo.Manter;
            config.Salvar();
        }

        void AbrirVideo(string arquivo, Action<Midia> pronto, Action<string> falhou)
        {
            int pedido = ++ultimoPedido;
            Video.Abrir(arquivo, config.Som,
                delegate(Video v) { if (pedido == ultimoPedido) pronto(v); else v.Dispose(); },
                delegate(string erro) { if (pedido == ultimoPedido) falhou(erro); });
        }

        /// <summary>
        /// Abre e recorta a imagem fora da linha da interface, porque reconhecer a pessoa leva
        /// cerca de um segundo. Se outra mídia for escolhida nesse meio-tempo, o resultado é descartado.
        /// </summary>
        void AbrirImagem(string arquivo, Fundo fundo, byte[] mascara, Action<Midia> pronto, Action<string> falhou)
        {
            int pedido = ++ultimoPedido;
            janela.Esperar();
            var tarefa = new Thread(delegate()
            {
                string erro;
                Midia m = LerImagem(arquivo, fundo, mascara, out erro);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (pedido != ultimoPedido) { if (m != null) m.Dispose(); return; }
                    if (m != null) pronto(m); else { janela.Retomar(); falhou(erro); }
                }));
            });
            tarefa.IsBackground = true;
            tarefa.Start();
        }

        static Midia LerImagem(string arquivo, Fundo fundo, byte[] mascara, out string erro)
        {
            erro = null;
            try
            {
                using (Stream s = File.OpenRead(arquivo)) return Midia.AbrirImagem(s, fundo, mascara);
            }
            catch (NotSupportedException) { erro = "O Windows não reconhece o formato desse arquivo. Use uma imagem PNG, JPG ou WEBP, ou um vídeo MP4."; }
            catch (FileFormatException) { erro = "Esse arquivo está danificado ou não é uma imagem. Tente outro."; }
            catch (UnauthorizedAccessException) { erro = "O Windows não deixou ler esse arquivo. Copie para outra pasta e tente de novo."; }
            catch (IOException) { erro = "Não foi possível ler esse arquivo. Verifique se ele ainda existe e tente de novo."; }
            catch (ArgumentException) { erro = "Esse arquivo está danificado ou não é uma imagem. Tente outro."; }
            catch (OverflowException) { erro = "Essa imagem é grande demais. Reduza o tamanho dela e tente de novo."; }
            catch (OutOfMemoryException) { erro = "Essa imagem é grande demais. Reduza o tamanho dela e tente de novo."; }
            catch (COMException) { erro = "Esse arquivo está danificado ou não é uma imagem. Tente outro."; }
            return null;
        }

        // O recorte pronto fica guardado ao lado da imagem, para o holograma abrir na hora.
        string ArquivoRecorte { get { return System.IO.Path.Combine(config.Pasta, "recorte.png"); } }

        byte[] LerRecorte(string imagem)
        {
            try
            {
                if (!File.Exists(ArquivoRecorte) || File.GetLastWriteTimeUtc(ArquivoRecorte) < File.GetLastWriteTimeUtc(imagem)) return null;
                using (Stream s = File.OpenRead(ArquivoRecorte))
                {
                    var b = new FormatConvertedBitmap(BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Gray8, null, 0);
                    var m = new byte[b.PixelWidth * b.PixelHeight];
                    b.CopyPixels(m, b.PixelWidth, 0);
                    return m;
                }
            }
            catch (IOException) { return null; }                  // sem o recorte guardado, ele é refeito
            catch (UnauthorizedAccessException) { return null; }
            catch (NotSupportedException) { return null; }
        }

        void GuardarRecorte(Midia m)
        {
            var foto = m as Foto;
            if (foto == null || foto.Mascara == null) return;
            try
            {
                var e = new PngBitmapEncoder();
                e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(foto.LarguraMascara, foto.Mascara.Length / foto.LarguraMascara, 96, 96, PixelFormats.Gray8, null, foto.Mascara, foto.LarguraMascara)));
                using (Stream s = File.Create(ArquivoRecorte)) e.Save(s);
            }
            catch (IOException) { }                                // é só um atalho; na próxima vez ele é refeito
            catch (UnauthorizedAccessException) { }
        }

        void EscolherArquivo()
        {
            var d = new OpenFileDialog { Title = "Escolha a imagem ou o vídeo do holograma", Filter = Midia.Filtro };
            d.InitialDirectory = Directory.Exists(config.UltimaPasta) ? config.UltimaPasta : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            bool escolheu = Escolher(delegate { return d.ShowDialog(apoio); });
            if (!escolheu) return;
            config.UltimaPasta = System.IO.Path.GetDirectoryName(d.FileName);
            config.Salvar();
            UsarArquivo(d.FileName);
        }

        void UsarArquivo(string arquivo)
        {
            if (Midia.EhVideo(arquivo))
            {
                AbrirVideo(arquivo, delegate(Midia v)
                {
                    ApagarCopia("");
                    config.Midia = arquivo;
                    config.Salvar();
                    Projetar(v);
                }, MostrarErro);
                return;
            }
            AbrirImagem(arquivo, Fundo.Automatico, null, delegate(Midia nova)
            {
                Decidir(nova);
                GuardarCopia(arquivo);
                GuardarRecorte(nova);
                Projetar(nova);
            }, MostrarErro);
        }

        /// <summary>Guarda uma cópia, para o holograma continuar mesmo se o original for movido.</summary>
        void GuardarCopia(string arquivo)
        {
            string nome = "imagem" + System.IO.Path.GetExtension(arquivo).ToLowerInvariant();
            string destino = System.IO.Path.Combine(config.Pasta, nome);
            try
            {
                if (!string.Equals(System.IO.Path.GetFullPath(arquivo), destino, StringComparison.OrdinalIgnoreCase))
                {
                    ApagarCopia(nome);
                    File.Copy(arquivo, destino, true);
                    File.SetAttributes(destino, FileAttributes.Normal);
                }
                File.Delete(ArquivoRecorte);
                config.Midia = nome;
                config.Salvar();
            }
            catch (IOException) { AvisarCopia(); }
            catch (UnauthorizedAccessException) { AvisarCopia(); }
        }

        /// <summary>Remove a cópia da imagem anterior. Nunca toca em arquivos fora da pasta de dados.</summary>
        void ApagarCopia(string manter)
        {
            if (config.Midia == "" || config.Midia == manter || System.IO.Path.GetFileName(config.Midia) != config.Midia) return;
            try { File.Delete(config.CaminhoMidia); File.Delete(ArquivoRecorte); }
            catch (IOException) { }                      // em uso: fica para a próxima troca
            catch (UnauthorizedAccessException) { }
        }

        void MostrarErro(string erro)
        {
            Escolher(delegate { MessageBox.Show(apoio, erro, "Holograma", MessageBoxButton.OK, MessageBoxImage.Warning); return true; });
        }

        /// <summary>Abre uma janela na frente de tudo e só devolve o foco quando ela fecha.</summary>
        bool Escolher(Func<bool?> abrir)
        {
            apoio.Assumir();
            escolhendo = true;
            try { return abrir() == true; }
            finally { escolhendo = false; apoio.Hide(); }
        }

        void Avisar(string titulo, string texto) { icone.ShowBalloonTip(8000, titulo, texto, Bandeja.ToolTipIcon.None); }
        void AvisarCopia() { Avisar("A imagem não foi guardada", "Ela aparece agora, mas some quando você fechar o programa. Verifique o espaço em disco."); }

        void AlternarFundo()
        {
            config.Fundo = atual.Recortada ? Fundo.Manter : Fundo.Remover;
            config.Salvar();
            CarregarAtual(delegate(Midia m)
            {
                if (config.Fundo == Fundo.Remover && !m.Recortada)
                    Avisar("O fundo foi mantido", "Não encontrei uma pessoa nem um fundo de uma cor só nesta imagem. Para ter a silhueta, use um PNG já recortado.");
            });
        }

        void AlternarSom(Video video)
        {
            config.Som = !config.Som;
            video.Som = config.Som;
            config.Salvar();
        }

        void PersonalizarCor()
        {
            string corAntes = config.Cor; double matizAntes = config.Matiz, intensidadeAntes = config.Intensidade;
            apoio.Assumir();
            var d = new JanelaCor(config.Matiz, config.Intensidade, delegate(double matiz, double intensidade)
            {
                config.Cor = Paleta.Personalizada; config.Matiz = matiz; config.Intensidade = intensidade;
                janela.Redesenhar();
            });
            d.Owner = apoio;
            bool aceitou = Escolher(d.ShowDialog);
            if (!aceitou) { config.Cor = corAntes; config.Matiz = matizAntes; config.Intensidade = intensidadeAntes; }
            Aplicar();
        }

        // ------------------------------------------------------------------
        //  Menu
        // ------------------------------------------------------------------

        void AbrirMenu()
        {
            if (atual == null || escolhendo) return;
            if (menu != null && menu.IsOpen) menu.IsOpen = false;
            // O foco precisa mudar antes de o menu abrir; se mudasse depois, o menu fecharia sozinho.
            apoio.Assumir();
            menu = new ContextMenu { PlacementTarget = apoio, Placement = PlacementMode.MousePoint };

            menu.Items.Add(Item("Trocar imagem ou vídeo…", false, EscolherArquivo));
            var video = atual as Video;
            if (video != null) menu.Items.Add(Item("Som do vídeo", config.Som, delegate { AlternarSom(video); }));
            var foto = atual as Foto;
            if (foto != null && !foto.JaRecortada && config.Midia != "") menu.Items.Add(Item("Remover fundo", foto.Recortada, AlternarFundo));
            menu.Items.Add(new Separator());

            var cores = new MenuItem { Header = "Cor" };
            foreach (Paleta p in Paleta.Todas)
            {
                Paleta escolhida = p;
                cores.Items.Add(Item(Amostra(p), config.Cor == p.Nome, delegate { config.Cor = escolhida.Nome; Aplicar(); }));
            }
            cores.Items.Add(new Separator());
            cores.Items.Add(Item("Personalizar…", config.Cor == Paleta.Personalizada, PersonalizarCor));
            menu.Items.Add(cores);

            var tamanhos = new MenuItem { Header = "Tamanho" };
            Tamanho(tamanhos, "Pequeno", 0.6);
            Tamanho(tamanhos, "Médio", 0.8);
            Tamanho(tamanhos, "Grande", 1.1);
            Tamanho(tamanhos, "Muito grande", 1.6);
            menu.Items.Add(tamanhos);
            menu.Items.Add(Item("Animação", config.Animado, delegate { config.Animado = !config.Animado; Aplicar(); }));
            menu.Items.Add(new Separator());

            menu.Items.Add(Item("Travar no lugar", config.Travado, delegate { config.Travado = !config.Travado; Aplicar(); }));
            menu.Items.Add(Item("Iniciar com o Windows", IniciaComWindows, delegate { IniciaComWindows = !IniciaComWindows; }));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Fechar holograma", false, Shutdown));

            ContextMenu este = menu;
            menu.Closed += delegate
            {
                // Depois da ação escolhida, que roda antes por ter prioridade maior.
                Dispatcher.BeginInvoke(new Action(delegate { if (!escolhendo && menu == este) apoio.Hide(); }), DispatcherPriority.ApplicationIdle);
            };
            menu.IsOpen = true;
        }

        void Aplicar() { config.Salvar(); janela.Redesenhar(); }

        void Tamanho(MenuItem pai, string nome, double escala)
        {
            pai.Items.Add(Item(nome, Math.Abs(config.Escala - escala) < 0.02, delegate { config.Escala = escala; Aplicar(); }));
        }

        static object Amostra(Paleta p)
        {
            var linha = new StackPanel { Orientation = Orientation.Horizontal };
            linha.Children.Add(new Ellipse { Width = 12, Height = 12, Margin = new Thickness(0, 1, 8, 0), Fill = new LinearGradientBrush(p.Claro, p.Medio, 60) });
            linha.Children.Add(new TextBlock { Text = p.Nome });
            return linha;
        }

        static MenuItem Item(object texto, bool marcado, Action acao)
        {
            var i = new MenuItem { Header = texto, IsChecked = marcado };
            // Espera o menu fechar, para janelas de escolha abrirem na frente.
            i.Click += delegate { Current.Dispatcher.BeginInvoke(acao, DispatcherPriority.Background); };
            return i;
        }

        static bool IniciaComWindows
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ChaveInicio)) return k != null && k.GetValue("Holograma") != null;
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ChaveInicio))
                    if (value) k.SetValue("Holograma", "\"" + Config.Programa + "\""); else k.DeleteValue("Holograma", false);
            }
        }
    }

    static class Estilo
    {
        public const string Menu = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <SolidColorBrush x:Key='Fundo' Color='#FF0C1322'/>
  <SolidColorBrush x:Key='Borda' Color='#FF26406B'/>
  <SolidColorBrush x:Key='Texto' Color='#FFE4EEFA'/>
  <SolidColorBrush x:Key='Apagado' Color='#FF6F809A'/>
  <SolidColorBrush x:Key='Realce' Color='#FF1B3358'/>
  <SolidColorBrush x:Key='Acento' Color='#FF5AD2FF'/>

  <Style TargetType='ContextMenu'>
    <Setter Property='FontFamily' Value='Segoe UI Variable Text, Segoe UI'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Foreground' Value='{StaticResource Texto}'/>
    <Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ContextMenu'>
        <Border Background='{StaticResource Fundo}' BorderBrush='{StaticResource Borda}' BorderThickness='1' CornerRadius='8' Padding='4' MinWidth='208'>
          <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
        </Border>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style TargetType='MenuItem'>
    <Setter Property='Foreground' Value='{StaticResource Texto}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='MenuItem'>
        <Grid>
          <Border x:Name='Linha' Background='Transparent' CornerRadius='5' Padding='8,6,10,7'>
            <Grid>
              <Grid.ColumnDefinitions><ColumnDefinition Width='20'/><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
              <Path x:Name='Marca' Data='M0,4 L3.5,7.5 L10,0.5' Stroke='{StaticResource Acento}' StrokeThickness='1.7' HorizontalAlignment='Left' VerticalAlignment='Center' Visibility='Hidden'/>
              <ContentPresenter Grid.Column='1' ContentSource='Header' VerticalAlignment='Center'/>
              <Path x:Name='Seta' Grid.Column='2' Data='M0,0 L4,4 L0,8' Stroke='{StaticResource Texto}' StrokeThickness='1.4' Margin='16,0,0,0' VerticalAlignment='Center' Visibility='Collapsed'/>
            </Grid>
          </Border>
          <Popup x:Name='PART_Popup' Placement='Right' HorizontalOffset='6' VerticalOffset='-5' AllowsTransparency='True' Focusable='False'
                 IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}'>
            <Border Background='{StaticResource Fundo}' BorderBrush='{StaticResource Borda}' BorderThickness='1' CornerRadius='8' Padding='4' MinWidth='148'>
              <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
            </Border>
          </Popup>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Linha' Property='Background' Value='{StaticResource Realce}'/></Trigger>
          <Trigger Property='IsChecked' Value='True'><Setter TargetName='Marca' Property='Visibility' Value='Visible'/></Trigger>
          <Trigger Property='HasItems' Value='True'><Setter TargetName='Seta' Property='Visibility' Value='Visible'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='{StaticResource Apagado}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style x:Key='{x:Static MenuItem.SeparatorStyleKey}' TargetType='Separator'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Separator'><Border Height='1' Margin='8,4' Background='{StaticResource Borda}' Opacity='0.7'/></ControlTemplate>
    </Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
    }
}
