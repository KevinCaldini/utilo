using System;
using System.Threading;
using System.Threading.Tasks;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Extensão "Utilo Sound": mixer de áudio no espaço do usuário (WASAPI), sem driver próprio nem administrador.
    /// Microfones, programas e arquivos passam por efeitos e vão para as saídas e, pelo VB-CABLE (se instalado), para o
    /// microfone virtual. Parado de verdade: sem o painel aberto e sem nada roteado, não há linha nem aparelho aberto.
    /// </summary>
    public static class Entry
    {
        static UtiloSoundPopup _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "sound";
            Store.Load();
            NaBarraDeTarefas.Guardar();
            Motor.Mudou += Acertar;
            Motor.Ligar();
            // o que estava indo para o microfone virtual ou sendo monitorado continua valendo depois de reiniciar o PC
            Motor.Visivel = false;
            Motor.Aplicar(Store.Mesa);
            MidiaDoDeck.Acolher(Store.Leu);
        }

        public static void Stop()
        {
            _janela?.Encerrar();
            _janela = null;
            Motor.Mudou -= Acertar;
            Motor.Parar();
            Store.Flush();
        }

        /// <summary>
        /// O Windows disse quais aparelhos existem, também com o painel fechado: os "Padrão do Windows" guardados viram o aparelho
        /// de verdade, a primeira saída passa a ouvir o HI-FI Cable quando ele vira a saída do Windows, e os cabos novos ganham nome.
        /// </summary>
        static void Acertar()
        {
            GuiaDoCabo.Conferir();
            AcertarTaxas(Motor.Catalogo);
            if (!(Store.Mesa.FixarPadrao(Motor.Catalogo) | Store.Mesa.SoltarRepetidas() | Store.Mesa.LigarHiFi(Motor.Catalogo))) return;
            Motor.Aplicar(Store.Mesa);
            Store.Touch();
        }

        /// <summary>
        /// HI-FI Cable novo no PC (ou extensão recém-ligada) com alguma ponta fora de 48000 Hz: acerta as duas, uma vez só e sem
        /// pedir administrador. Se o Windows não deixar, fica o botão em Configurações.
        /// </summary>
        static void AcertarTaxas(Catalogo cat)
        {
            var m = Store.Mesa;
            if (cat.HiFi == null) { if (Motor.CatalogoLido && m.HiFiAcertado) { m.HiFiAcertado = false; Store.Touch(); } return; }
            if (m.HiFiAcertado || cat.HiFi is not { Entrada.Taxa: > 0, Saida.Taxa: > 0 }) return;
            m.HiFiAcertado = true; Store.Touch();
            if (cat.HiFiEm48) return;
            Task.Run(async () =>
            {
                try { await TaxaDoHiFi.Pedir(false, CancellationToken.None); Motor.Reler(); }
                catch (Exception ex) { Falha.Registrar(ex); }
            });
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho).</summary>
        public static void Launch() => (_janela ??= new UtiloSoundPopup()).Abrir();
    }
}
