using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Utilo.Addons.Copia
{
    /// <summary>Janela da cópia no estilo do Windows 11: progresso, pausar, cancelar, erros e conferência.</summary>
    public sealed class CopyWindow : Window
    {
        const string Ui = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' xmlns:u='clr-namespace:Utilo.Addons;assembly=Utilo.Copia' Margin='20,16,20,18'>
  <Grid.Resources>
    <Style x:Key='Pill' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='Focusable' Value='False'/><Setter Property='MinWidth' Value='96'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Button'>
          <u:HoverBorder x:Name='Bd' CornerRadius='8' Background='#14FFFFFF' BorderBrush='{DynamicResource Utilo.Borda.Cartao}' BorderThickness='1' Padding='12,5,12,6'>
            <ContentPresenter TextElement.Foreground='#F2F2F2' TextElement.FontSize='12' HorizontalAlignment='Center'/>
          </u:HoverBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#22FFFFFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
    <Style x:Key='Accent' TargetType='Button' BasedOn='{StaticResource Pill}'>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Button'>
          <u:HoverBorder x:Name='Bd' CornerRadius='8' Background='#4CC2FF' Padding='12,5,12,6'>
            <ContentPresenter TextElement.Foreground='#000000' TextElement.FontSize='12' HorizontalAlignment='Center'/>
          </u:HoverBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#62CBFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
    <Style TargetType='ScrollBar'>
      <Setter Property='Width' Value='12'/><Setter Property='MinWidth' Value='0'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Grid Background='Transparent'>
            <Track x:Name='PART_Track' IsDirectionReversed='True'>
              <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
                <Border CornerRadius='1.5' Background='#80FFFFFF' Width='3' HorizontalAlignment='Right' Margin='0,2,3,2'/>
              </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
  </Grid.Resources>
  <StackPanel>
    <Grid>
      <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
      <StackPanel>
        <TextBlock x:Name='Title' FontSize='14' FontWeight='SemiBold' Foreground='#F2F2F2' TextTrimming='CharacterEllipsis'/>
        <TextBlock x:Name='Sub' FontSize='12' Foreground='#A8A8A8' Margin='0,3,0,0' TextTrimming='CharacterEllipsis'/>
      </StackPanel>
      <Border x:Name='Engrenagem' Grid.Column='1' VerticalAlignment='Top' Margin='8,-5,-6,0'/>
    </Grid>

    <!-- arquivos que já existem -->
    <Border x:Name='ConflictBox' CornerRadius='8' Background='#0FFFFFFF' BorderBrush='{DynamicResource Utilo.Borda.Cartao}' BorderThickness='1' Padding='14,11,14,12' Margin='0,14,0,0' Visibility='Collapsed'>
      <StackPanel>
        <TextBlock x:Name='ConflictText' FontSize='13' Foreground='#F2F2F2' TextWrapping='Wrap'/>
        <WrapPanel Margin='0,10,0,0'>
          <Button x:Name='Replace' Content='Substituir' Style='{StaticResource Accent}' Margin='0,0,8,0'/>
          <Button x:Name='Skip' Content='Pular esses' Style='{StaticResource Pill}' Margin='0,0,8,0'/>
          <Button x:Name='Both' Content='Manter os dois' Style='{StaticResource Pill}'/>
        </WrapPanel>
      </StackPanel>
    </Border>

    <!-- progresso -->
    <StackPanel x:Name='ProgressBox' Margin='0,14,0,0'>
      <Grid>
        <TextBlock x:Name='Percent' FontSize='24' FontWeight='SemiBold' Foreground='#F2F2F2'/>
        <TextBlock x:Name='Speed' FontSize='12' Foreground='#A8A8A8' HorizontalAlignment='Right' VerticalAlignment='Bottom' Margin='0,0,0,4'/>
      </Grid>
      <Grid Height='4' Margin='0,8,0,0'>
        <Border CornerRadius='2' Background='#3E3E3E'/>
        <Border x:Name='Bar' CornerRadius='2' Background='#4CC2FF' HorizontalAlignment='Left' Width='0'/>
      </Grid>
      <TextBlock x:Name='Counts' FontSize='12' Foreground='#C8C8C8' Margin='0,8,0,0'/>
      <TextBlock x:Name='Current' FontSize='11.5' Foreground='#9C9C9C' Margin='0,3,0,0' TextTrimming='CharacterEllipsis'/>
    </StackPanel>

    <!-- erros -->
    <Border x:Name='ErrorBox' CornerRadius='8' Background='#0FFFFFFF' BorderBrush='{DynamicResource Utilo.Borda.Cartao}' BorderThickness='1' Margin='0,12,0,0' Visibility='Collapsed'>
      <ScrollViewer MaxHeight='160' VerticalScrollBarVisibility='Auto'>
        <StackPanel x:Name='ErrorList' Margin='12,8,12,8'/>
      </ScrollViewer>
    </Border>

    <StackPanel Orientation='Horizontal' HorizontalAlignment='Right' Margin='0,16,0,0'>
      <Button x:Name='OpenDest' Content='Abrir pasta' Style='{StaticResource Pill}' Margin='0,0,8,0' Visibility='Collapsed'/>
      <Button x:Name='Retry' Content='Tentar de novo' Style='{StaticResource Pill}' Margin='0,0,8,0' Visibility='Collapsed'/>
      <Button x:Name='PauseBtn' Content='Pausar' Style='{StaticResource Pill}' Margin='0,0,8,0'/>
      <Button x:Name='CancelBtn' Content='Cancelar' Style='{StaticResource Pill}'/>
    </StackPanel>
  </StackPanel>
</Grid>";

        public event Action<bool> Completed;
        readonly Grid _root;
        CopyJob _job;
        readonly string _dest;
        readonly DispatcherTimer _timer;
        readonly CultureInfo _pt = new("pt-BR");
        bool _done;
        long _lastBytes; DateTime _lastTime; double _speed;

        T F<T>(string n) where T : class => (T)_root.FindName(n);

        public CopyWindow(List<string> files, string dest, bool move, IntPtr near)
        {
            _dest = dest;
            Title = move ? "Movendo" : "Copiando";
            SmoothWheel.Attach(this);
            Width = 480;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Transparent;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(0), UseAeroCaptionButtons = false });
            _root = (Grid)XamlReader.Parse(Ui);
            Content = _root;
            _root.Opacity = 0;
            var engrenagem = Utilo.Addons.Aparencia.Icone();
            WindowChrome.SetIsHitTestVisibleInChrome(engrenagem, true);
            F<Border>("Engrenagem").Child = engrenagem;
            ContentRendered += (_, __) => Appear();
            foreach (var n in new[] { "Replace", "Skip", "Both", "OpenDest", "Retry", "PauseBtn", "CancelBtn" })
                WindowChrome.SetIsHitTestVisibleInChrome(F<Button>(n), true);

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                int on = Utilo.Addons.ThemeKit.Light ? 0 : 1, round = 2, mica = 2;
                DwmSetWindowAttribute(h, 20, ref on, 4);
                DwmSetWindowAttribute(h, 33, ref round, 4);
                if (DwmSetWindowAttribute(h, 38, ref mica, 4) != 0) Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
            };

            F<TextBlock>("Title").Text = (move ? "Movendo para " : "Copiando para ") + (Path.GetFileName(Path.TrimEndingDirectorySeparator(dest)) is { Length: > 0 } n2 ? n2 : dest);
            F<TextBlock>("Sub").Text = "Preparando a lista de arquivos...";
            F<Button>("PauseBtn").Click += (s, e) => TogglePause();
            F<Button>("CancelBtn").Click += (s, e) => { if (_done) Close(); else { _job?.Cancel(); F<Button>("CancelBtn").IsEnabled = false; } };
            F<Button>("OpenDest").Click += (s, e) => { try { Process.Start(new ProcessStartInfo(_dest) { UseShellExecute = true }); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } Close(); };
            F<Button>("Retry").Click += (s, e) => RetryFailed();
            Closing += (s, e) => { if (!_done && _job != null) { _job.Cancel(); } };

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (s, e) => Refresh();

            _job = new CopyJob();
            _ = Prepare(files, dest, move);
        }

        async Task Prepare(List<string> files, string dest, bool move)
        {
            _job = await Task.Run(() => CopyJob.Plan(files, dest, move));
            F<TextBlock>("Sub").Text = $"{_job.Items.Count.ToString("N0", _pt)} arquivos · {Size(_job.TotalBytes)}";
            int conflicts = await Task.Run(() => _job.Conflicts);
            if (conflicts > 0)
            {
                F<Border>("ConflictBox").Visibility = Visibility.Visible;
                F<StackPanel>("ProgressBox").Visibility = Visibility.Collapsed;
                F<Button>("PauseBtn").Visibility = Visibility.Collapsed;
                F<TextBlock>("ConflictText").Text = conflicts == 1 ? "1 arquivo já existe nesta pasta." : $"{conflicts.ToString("N0", _pt)} arquivos já existem nesta pasta.";
                F<Button>("Replace").Click += (s, e) => Begin(Conflict.Replace);
                F<Button>("Skip").Click += (s, e) => Begin(Conflict.Skip);
                F<Button>("Both").Click += (s, e) => Begin(Conflict.KeepBoth);
                return;
            }
            Begin(Conflict.Replace);
        }

        void Begin(Conflict c, IEnumerable<CopyItem> only = null)
        {
            _job.OnConflict = c;
            _done = false;
            F<Border>("ConflictBox").Visibility = Visibility.Collapsed;
            F<StackPanel>("ProgressBox").Visibility = Visibility.Visible;
            F<Button>("PauseBtn").Visibility = Visibility.Visible;
            F<Button>("Retry").Visibility = Visibility.Collapsed;
            F<Button>("OpenDest").Visibility = Visibility.Collapsed;
            F<Button>("CancelBtn").Content = "Cancelar";
            F<Button>("CancelBtn").IsEnabled = true;
            _lastBytes = _job.DoneBytes; _lastTime = DateTime.Now; _speed = 0;
            _timer.Start();
            var t = _job.RunAsync(only);
            t.ContinueWith(_ => Dispatcher.BeginInvoke(new Action(Finish)));
        }

        void TogglePause()
        {
            if (_job.Paused) { _job.Resume(); F<Button>("PauseBtn").Content = "Pausar"; }
            else { _job.Pause(); F<Button>("PauseBtn").Content = "Continuar"; }
            Refresh();
        }

        void Refresh()
        {
            double frac = _job.TotalBytes > 0 ? Math.Min(1, (double)_job.DoneBytes / _job.TotalBytes) : (_job.Items.Count == 0 ? 1 : (double)(_job.DoneFiles + _job.Failed) / _job.Items.Count);
            F<TextBlock>("Percent").Text = (frac * 100).ToString("0", _pt) + "%" + (_job.Paused ? "  ·  pausado" : "");
            var bar = F<Border>("Bar");
            bar.Width = Math.Max(0, ((FrameworkElement)bar.Parent).ActualWidth * frac);
            int processed = _job.DoneFiles + _job.Failed + _job.SkippedCount;
            F<TextBlock>("Counts").Text = $"{processed.ToString("N0", _pt)} de {_job.Items.Count.ToString("N0", _pt)} arquivos · {Size(_job.DoneBytes)} de {Size(_job.TotalBytes)}" + (_job.Failed > 0 ? $" · {_job.Failed} com erro" : "");
            F<TextBlock>("Current").Text = _job.Current != null ? Path.GetFileName(_job.Current) : "";

            var now = DateTime.Now;
            double secs = (now - _lastTime).TotalSeconds;
            if (secs >= 1 && !_job.Paused)
            {
                double inst = (_job.DoneBytes - _lastBytes) / secs;
                _speed = _speed == 0 ? inst : _speed * 0.7 + inst * 0.3;
                _lastBytes = _job.DoneBytes; _lastTime = now;
            }
            if (_job.Paused) F<TextBlock>("Speed").Text = "";
            else if (_speed > 1)
            {
                double left = (_job.TotalBytes - _job.DoneBytes) / _speed;
                F<TextBlock>("Speed").Text = $"{Size((long)_speed)}/s · {Remaining(left)}";
            }
        }

        void Finish()
        {
            _timer.Stop();
            Refresh();
            _done = true;
            bool cancelled = _job.Cancelled;
            int ok = _job.DoneFiles, failed = _job.Items.Count(i => i.Error != null);
            F<TextBlock>("Percent").Text = cancelled ? "Cancelado" : failed == 0 ? (_job.Verify && !_job.Move ? "Tudo copiado e conferido" : "Pronto") : "Terminou com erros";
            F<TextBlock>("Percent").FontSize = 18;
            F<TextBlock>("Speed").Text = "";
            F<TextBlock>("Current").Text = _job.SkippedCount > 0 ? $"{_job.SkippedCount.ToString("N0", _pt)} arquivos pulados porque já existiam." : "";
            F<Button>("PauseBtn").Visibility = Visibility.Collapsed;
            F<Button>("CancelBtn").Content = "Fechar";
            F<Button>("CancelBtn").IsEnabled = true;
            F<Button>("OpenDest").Visibility = Visibility.Visible;

            var list = F<StackPanel>("ErrorList");
            list.Children.Clear();
            foreach (var it in _job.Items.Where(i => i.Error != null).Take(300))
            {
                var row = new StackPanel { Margin = new Thickness(0, 3, 0, 3) };
                row.Children.Add(new TextBlock { Text = Path.GetFileName(it.Source), FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = it.Source });
                row.Children.Add(new TextBlock { Text = it.Error, FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x4C)), TextWrapping = TextWrapping.Wrap });
                list.Children.Add(row);
            }
            F<Border>("ErrorBox").Visibility = failed > 0 ? Visibility.Visible : Visibility.Collapsed;
            F<Button>("Retry").Visibility = failed > 0 || cancelled ? Visibility.Visible : Visibility.Collapsed;
            Completed?.Invoke(!cancelled && failed == 0);
        }

        void RetryFailed()
        {
            var again = _job.Items.Where(i => !i.Done).ToList();
            foreach (var i in again) { if (i.Error != null) { i.Error = null; _job.Failed--; _job.DoneBytes -= i.Size; } }
            _job.Reset();
            F<Border>("ErrorBox").Visibility = Visibility.Collapsed;
            F<TextBlock>("Percent").FontSize = 24;
            Begin(_job.OnConflict, again);
        }

        string Size(long b)
        {
            if (b < 1024) return b + " bytes";
            if (b < 1024 * 1024) return (b / 1024.0).ToString("0.#", _pt) + " KB";
            if (b < 1024L * 1024 * 1024) return (b / 1024.0 / 1024).ToString("0.#", _pt) + " MB";
            return (b / 1024.0 / 1024 / 1024).ToString("0.##", _pt) + " GB";
        }

        static string Remaining(double s)
        {
            if (double.IsNaN(s) || double.IsInfinity(s)) return "";
            if (s < 60) return "menos de 1 min";
            if (s < 3600) return $"cerca de {Math.Ceiling(s / 60)} min";
            return $"cerca de {Math.Floor(s / 3600)} h {Math.Ceiling(s % 3600 / 60)} min";
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

        // aparece como as janelas do Windows 11: sobe um pouco e clareia, rápido e suave
        void Appear()
        {
            var t = new System.Windows.Media.TranslateTransform(0, 12);
            _root.RenderTransform = t;
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            var d = TimeSpan.FromMilliseconds(220);
            _root.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, d) { EasingFunction = ease });
            t.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(12, 0, d) { EasingFunction = ease });
        }
    }
}
