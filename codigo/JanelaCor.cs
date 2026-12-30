using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace Holograma
{
    /// <summary>Escolha livre de cor; o holograma muda enquanto os controles são arrastados.</summary>
    public sealed class JanelaCor : Window
    {
        readonly Slider matiz, intensidade;
        readonly GradientStop pontaForte;
        readonly DispatcherTimer espera;

        public JanelaCor(double matizAtual, double intensidadeAtual, Action<double, double> mudou)
        {
            Title = "Cor do holograma";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;

            var raiz = (FrameworkElement)XamlReader.Parse(Desenho);
            Content = raiz;
            matiz = (Slider)raiz.FindName("Matiz");
            intensidade = (Slider)raiz.FindName("Intensidade");

            var arco = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            for (int i = 0; i <= 12; i++) arco.GradientStops.Add(new GradientStop(Paleta.Hsv(i * 30, 0.85, 1), i / 12.0));
            matiz.Background = arco;
            pontaForte = new GradientStop(Colors.White, 1);
            intensidade.Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromRgb(225, 232, 240), 0), pontaForte }, new Point(0, 0), new Point(1, 0));

            matiz.Value = matizAtual;
            intensidade.Value = intensidadeAtual * 100;
            PintarTrilho();

            espera = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            espera.Tick += delegate { espera.Stop(); mudou(matiz.Value, intensidade.Value / 100); };
            RoutedPropertyChangedEventHandler<double> aoMudar = delegate { PintarTrilho(); if (!espera.IsEnabled) espera.Start(); };
            matiz.ValueChanged += aoMudar;
            intensidade.ValueChanged += aoMudar;

            ((Button)raiz.FindName("Usar")).Click += delegate { espera.Stop(); mudou(matiz.Value, intensidade.Value / 100); DialogResult = true; };
            raiz.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            Loaded += delegate { Activate(); matiz.Focus(); };
            Closed += delegate { espera.Stop(); };
        }

        void PintarTrilho() { pontaForte.Color = Paleta.Hsv(matiz.Value, 0.9, 1); }

        const string Desenho = @"
<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Background='#FF0C1322' BorderBrush='#FF26406B' BorderThickness='1' CornerRadius='10' Padding='20,16,20,18' Width='340'
        TextElement.Foreground='#FFE4EEFA' TextElement.FontFamily='Segoe UI Variable Text, Segoe UI' TextElement.FontSize='13'>
  <Border.Resources>
    <Style x:Key='Trilho' TargetType='RepeatButton'>
      <Setter Property='Focusable' Value='False'/><Setter Property='IsTabStop' Value='False'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='Slider'>
      <Setter Property='Height' Value='26'/>
      <Setter Property='IsMoveToPointEnabled' Value='True'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Slider'>
          <Grid>
            <Border Height='10' CornerRadius='5' Background='{TemplateBinding Background}' Margin='4,0'/>
            <Track x:Name='PART_Track'>
              <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Style='{StaticResource Trilho}'/></Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Style='{StaticResource Trilho}'/></Track.IncreaseRepeatButton>
              <Track.Thumb><Thumb Width='20' Height='20' Cursor='Hand'><Thumb.Template><ControlTemplate TargetType='Thumb'>
                <Ellipse Fill='#FF0C1322' Stroke='White' StrokeThickness='4'/>
              </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
            </Track>
            <Border x:Name='Foco' BorderBrush='#FF5AD2FF' BorderThickness='1.5' CornerRadius='8' Margin='-4,-1' Visibility='Collapsed' IsHitTestVisible='False'/>
          </Grid>
          <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Foco' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
    <Style TargetType='Button'>
      <Setter Property='Foreground' Value='#FFE4EEFA'/><Setter Property='Background' Value='#FF1B3358'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='B' Background='{TemplateBinding Background}' BorderBrush='Transparent' BorderThickness='1.5' CornerRadius='6' Padding='16,7'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Opacity' Value='0.85'/></Trigger>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='B' Property='BorderBrush' Value='White'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
  </Border.Resources>
  <StackPanel>
    <TextBlock Text='Cor do holograma' FontSize='15' FontWeight='SemiBold' Margin='0,0,0,14'/>
    <TextBlock Text='Cor' Margin='0,0,0,4'/>
    <Slider x:Name='Matiz' Maximum='360' SmallChange='3' LargeChange='15' AutomationProperties.Name='Cor'/>
    <TextBlock Text='Intensidade da cor' Margin='0,12,0,4'/>
    <Slider x:Name='Intensidade' Maximum='100' SmallChange='2' LargeChange='10' AutomationProperties.Name='Intensidade da cor'/>
    <StackPanel Orientation='Horizontal' HorizontalAlignment='Right' Margin='0,20,0,0'>
      <Button Content='Cancelar' IsCancel='True' Background='Transparent' Margin='0,0,8,0'/>
      <Button x:Name='Usar' Content='Usar esta cor' IsDefault='True' Background='#FF0A5FC4' Foreground='White'/>
    </StackPanel>
  </StackPanel>
</Border>";
    }
}
