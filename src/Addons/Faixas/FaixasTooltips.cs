using System.Windows;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// As dicas, todas num lugar só. São o cartãozinho do Utilo, sem sombra, e somem assim que o mouse sai do controle
    /// (<see cref="Kit.FecharDicas"/>, chamada na raiz da tela).
    /// </summary>
    static class FaixasTooltips
    {
        static string Passo => Preferencias.NomeDoPasso(FaixasSettings.Valor.PassoMs);

        public static T Mudo<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Mudo (M)", "Cala só esta faixa. As outras continuam tocando. Ex.: ligue na Voz para cantar por cima da música.");
        public static T Solo<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Solo (S)", "Deixa tocando só esta faixa. Dá para ligar em mais de uma. Ex.: ligue no Baixo e na Bateria para ouvir só os dois.");
        public static T Baixar<T>(T el, string nome) where T : FrameworkElement => Kit.Dica(el, "Baixar só " + (nome == "Voz" ? "a Voz" : nome == "Bateria" ? "a Bateria" : "o " + nome).Replace("o Outros", "a faixa Outros"), "Salva esta faixa sozinha e inteira, como saiu da separação: sem os cortes, o volume, o tom e a velocidade da tela.");
        public static T Volume<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Volume da faixa", "De 0% a 125%. Arraste, ou gire a roda do mouse em cima para andar de 1 em 1. Dois cliques voltam para 100%.");
        public static T Ponteiro<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Ponto da música", "Arraste para ir a qualquer ponto. Clicar em qualquer lugar da régua também leva o ponteiro para lá.");

        public static T Exportar<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Exportar", "Salva o resultado no PC, em MP3 ou WAV.",
            "Mixagem atual: um arquivo só, igual ao que você está ouvindo, com mudos, solos, volumes, cortes, atrasos, tom e velocidade.",
            "Todas as faixas separadas: um arquivo inteiro para cada faixa, na pasta que você escolher.");
        public static T Repetir<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Repetir trecho A-B", "Repete um pedaço da música sem parar. Ex.: para treinar um refrão.",
            "O primeiro clique marca o começo (A) no ponto atual.", "O segundo marca o fim (B), e o trecho passa a repetir.", "O terceiro desliga.");
        public static T Tom<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Tom", "Deixa a música mais grave ou mais aguda sem mudar a velocidade, de -6 a +6 semitons. 0 st é o tom original. Ex.: -2 st abaixa um tom inteiro. A roda do mouse em cima do valor também muda.");
        public static T Velocidade<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Velocidade", "Deixa a música mais lenta ou mais rápida sem mudar o tom, de 0,50x a 1,50x. Ex.: 0,75x para aprender um solo. A roda do mouse em cima do valor também muda.");
        public static T Menos<T>(T el, string oque, string quanto) where T : FrameworkElement => Kit.Dica(el, "Diminuir " + oque, quanto + " a menos por clique.");
        public static T Mais<T>(T el, string oque, string quanto) where T : FrameworkElement => Kit.Dica(el, "Aumentar " + oque, quanto + " a mais por clique.");
        public static T Redefinir<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Reset", "Volta o tom para 0 st e a velocidade para 1,00x. Se alguma faixa foi cortada ou arrastada, pergunta se é para voltar isso também. Mudo, solo e volume ficam como estão.");
        public static T Duas<T>(T el) where T : FrameworkElement => Kit.Dica(el, "2 faixas", "Separa a música em Voz e Instrumental. É o mais rápido, bom para karaokê.");
        public static T Quatro<T>(T el) where T : FrameworkElement => Kit.Dica(el, "4 faixas", "Separa a música em Voz, Bateria, Baixo e Outros (guitarra, teclado e o resto). Demora mais.");

        public static T Inicio<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Ir para o início", "Volta para o começo da música.");
        public static T Tocar<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Tocar ou pausar", "Atalho: barra de espaço.");
        public static T Voltar<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Voltar " + Passo, "Atalho: seta para a esquerda. Segure para continuar voltando. O tamanho do passo muda em Configurações.");
        public static T Avancar<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Avançar " + Passo, "Atalho: seta para a direita. Segure para continuar avançando. O tamanho do passo muda em Configurações.");

        public static T PassoDoTempo<T>(T el, int ms) where T : FrameworkElement => Kit.Dica(el, Preferencias.NomeDoPasso(ms), ms switch
        {
            1 => "O mais fino: cada toque na seta anda um milésimo de segundo. Ex.: para achar o instante exato de uma batida.",
            10 => "Ajuste fino. Ex.: para acertar o começo de uma palavra.",
            100 => "O padrão: dez toques andam um segundo.",
            _ => "Um segundo por toque. Ex.: para passear pela música.",
        });
    }
}
