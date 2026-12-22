using System;
using System.Windows;

namespace Utilo.Addons.ScrollSuave
{
    /// <summary>
    /// Extensão "Scroll Suave no Explorador": a roda do mouse no Explorador de Arquivos desliza com a mesma sensação das
    /// telas do Utilo (rápida no começo, freando no fim), em vez de saltar de 3 em 3 linhas. Roda por fora do Explorador
    /// (gancho do mouse do próprio Utilo); desligada, não deixa nada rodando.
    ///
    /// Não tem painel próprio, nem lugar no menu rápido da barra de tarefas: as opções ficam só dentro do Utilo, em
    /// Meus Apps (<see cref="Embed"/>). Por isso não há Launch/Open/Options aqui (o Utilo só põe no menu rápido, nos
    /// favoritos e no "Painel da bandeja" quem tem tela própria).
    /// </summary>
    public static class Entry
    {
        static Motor _motor;

        public static void Start(string dir)
        {
            Shell.LogName = "scrollsuave";
            Settings.Load();
            Aplicar();
            Shell.Log("ativo (" + (Settings.Current.Ligado ? "ligado" : "desligado") + ")");
        }

        public static void Stop()
        {
            Settings.Flush();
            Desligar();
        }

        /// <summary>Configurações dentro da tela da extensão no Utilo (Meus Apps).</summary>
        public static FrameworkElement Embed() => new ScrollView();

        /// <summary>Algo mudou nas opções: liga, desliga ou só passa os valores novos ao motor (sem refazer o gancho).</summary>
        public static void Aplicar()
        {
            var c = Settings.Current;
            if (!c.Ligado) { Desligar(); return; }
            var op = new Motor.Opcoes(c.Lista, c.Navegacao, c.Paineis, c.Distancia, c.Inercia, c.Acelerar, c.GanhoMax(), c.FotoLateral);
            if (_motor == null) _motor = new Motor(op);
            else _motor.Atualizar(op);
        }

        static void Desligar()
        {
            if (_motor == null) return;
            try { _motor.Dispose(); } catch (Exception ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            _motor = null;
        }
    }
}
