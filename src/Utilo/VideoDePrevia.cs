using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Utilo
{
    /// <summary>
    /// O vídeo curto de uma extensão, sem som e em repetição, por cima da capa dela (Loja, carrossel e tela da extensão). O arquivo só é aberto em
    /// Tocar; Soltar fecha o arquivo e devolve o decodificador na hora, em vez de só pausar, e a capa volta a aparecer embaixo. Tocar depois
    /// disso abre de novo.
    /// </summary>
    sealed class VideoDePrevia : MediaElement
    {
        readonly string _fonte; int _vez;

        public VideoDePrevia(Addon a)
        {
            _fonte = a.VideoSource; LoadedBehavior = MediaState.Manual; UnloadedBehavior = MediaState.Close; IsMuted = true; Stretch = Stretch.UniformToFill; Opacity = 0;
            MediaEnded += (_, __) => { Position = TimeSpan.Zero; Play(); };
            MediaOpened += (_, __) => Surgir(1, 250);
            MediaFailed += (_, e) => Log.Write("vídeo " + a.Id + ": " + e.ErrorException?.Message);
        }

        public void Tocar()
        {
            _vez++;
            try
            {
                if (Source == null) Source = new Uri(_fonte); else if (HasVideo) Surgir(1, 150);
                Play();
            }
            catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
        }

        /// <param name="suave">A capa volta aos poucos, para quem ainda está à vista (o card que saiu do meio do carrossel).</param>
        public void Soltar(bool suave = false)
        {
            int vez = ++_vez;
            if (Source == null) return;
            if (!suave) { Fechar(); return; }
            Pause();
            Surgir(0, 250, () => { if (vez == _vez) Fechar(); });
        }

        void Surgir(double para, double ms, Action depois = null)
        {
            var a = new DoubleAnimation(para, TimeSpan.FromMilliseconds(ms));
            if (depois != null) a.Completed += (_, __) => depois();
            BeginAnimation(OpacityProperty, a);
        }

        void Fechar()
        {
            BeginAnimation(OpacityProperty, null);
            try { Stop(); Close(); } catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            Source = null;
        }
    }
}
