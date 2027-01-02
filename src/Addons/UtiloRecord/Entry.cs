using System.IO;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Extensão "Utilo Record": grava a tela, uma janela ou uma região. Quem grava é o Utilo.Record.Motor.exe, que só existe com a janela aberta,
    /// gravando ou com o replay ligado. Fora disso sobram os atalhos globais e, se a pessoa quiser, o ícone de gravador, que não custam nada parados.
    /// </summary>
    public static class Entry
    {
        static UtiloRecordWindow _janela;

        public static void Start(string dir)
        {
            Shell.LogName = "record";
            Escolhas.Load();
            NaBarraDeTarefas.Guardar();
            Suspensa.Borda = Tokens.Respiro;
            Camadas.Limpar();
            Motor.Recado += Avisar;
            Atalhos.Start();
            IconeNaTela.Start();
        }

        public static void Stop()
        {
            IconeNaTela.Stop();
            Atalhos.Stop();
            Motor.Recado -= Avisar;
            _janela?.Encerrar();
            _janela = null;
            Motor.Encerrar();
            Escolhas.Flush();
        }

        /// <summary>Com a janela fechada (gravando por um atalho), o recado vira um aviso curto na tela, que não sai na gravação.</summary>
        static void Avisar(string texto, bool problema, string arquivo)
        {
            if (_janela?.AVista == true) return;
            var m = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            ScreenToast.Show(texto, new System.Drawing.Point(m.Left + m.Width / 2, m.Bottom - 70), problema ? "\uE7BA" : arquivo != null ? "\uE73E" : Icone.Gravar, problema ? "#FCE100" : "#4CC2FF", foraDaGravacao: true);
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho) e pelo ícone fixado na barra de tarefas.</summary>
        public static void Launch() => (_janela ??= new UtiloRecordWindow()).Abrir();
    }
}
