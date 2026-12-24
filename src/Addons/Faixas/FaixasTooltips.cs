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
        public static T Baixar<T>(T el, string nome) where T : FrameworkElement => Kit.Dica(el, "Baixar só " + (nome is "Voz" or "Bateria" or "Guitarra/Violão" ? "a " : nome == "Outros" ? "a faixa " : "o ") + nome, "Salva esta faixa sozinha e inteira, no volume escolhido aqui. Os cortes, o tom e a velocidade da tela não entram.");
        public static T Volume<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Volume da faixa", "100% é o som original. Acima disso, até 300% (cerca de +9,5 dB), ajuda a ouvir uma faixa baixinha.",
            "Arraste, ou gire a roda do mouse em cima.", "Dois cliques, aqui ou no número, voltam para 100%.", "Um limitador segura os picos, para o som não estourar. Muito volume também aumenta o chiado e as sobras das outras faixas.");
        public static T Ponteiro<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Ponto da música", "Arraste para ir a qualquer ponto. Clicar em qualquer lugar da régua também leva o ponteiro para lá.");

        public static T Exportar<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Exportar", "Salva o resultado no PC, em MP3 ou WAV.",
            "Mixagem atual: um arquivo só, igual ao que você está ouvindo, com mudos, solos, volumes, cortes, atrasos, tom e velocidade.",
            "Todas as faixas separadas: um arquivo inteiro para cada faixa, no volume dela, na pasta que você escolher.");
        public static T Repetir<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Repetir trecho A-B", "Repete um pedaço da música sem parar. Ex.: para treinar um refrão.",
            "O primeiro clique marca o começo (A) no ponto atual.", "O segundo marca o fim (B), e o trecho passa a repetir.", "O terceiro desliga.");
        public static T Tom<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Tom", "Deixa a música mais grave ou mais aguda sem mudar a velocidade, de -6 a +6 semitons. Ex.: -2 st abaixa um tom inteiro.",
            "Gire a roda do mouse em cima do valor para mudar de 1 em 1.", "Dois cliques voltam para 0 st, o tom original.");
        public static T Velocidade<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Velocidade", "Deixa a música mais lenta ou mais rápida sem mudar o tom, de 0,50x a 1,50x. Ex.: 0,75x para aprender um solo.",
            "Gire a roda do mouse em cima do valor para mudar de 0,05 em 0,05.", "Dois cliques voltam para 1,00x, a velocidade original.");
        public static T Redefinir<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Reset", "Volta o tom para 0 st e a velocidade para 1,00x. Se alguma faixa foi cortada ou arrastada, pergunta se é para voltar isso também. Mudo, solo e volume ficam como estão.");
        public static T Duas<T>(T el) where T : FrameworkElement => Kit.Dica(el, "2 faixas", "Separa a música em Voz e Instrumental. É o mais rápido, bom para karaokê.");
        public static T Quatro<T>(T el) where T : FrameworkElement => Kit.Dica(el, "4 faixas", "Separa a música em Voz, Bateria, Baixo e Outros (guitarra, teclado e o resto). Demora mais que 2 faixas.");
        public static T Seis<T>(T el) where T : FrameworkElement => Kit.Dica(el, "6 faixas", "Separa também a Guitarra/Violão e o Piano, cada um na sua faixa. Violino e outros instrumentos continuam em Outros.", "Em músicas muito cheias, a guitarra e o piano podem vazar um pouco um no outro.");
        public static T Remover<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Remover a música", "Tira a música do Utilo Faixas e volta para a tela inicial. O arquivo continua no seu PC.");

        public static T Automatico<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Automático", "Usa a placa de vídeo, com a música em pedaços pequenos para caber na memória dela. Se ela não der conta, continua sozinho no processador.");
        public static T Placa<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Placa de vídeo (GPU)", "O mais rápido. É normal o uso da placa ficar alto no Gerenciador de Tarefas enquanto separa. Se ela não der conta, o Utilo Faixas avisa em vez de trocar sozinho.");
        public static T Processador<T>(T el) where T : FrameworkElement => Kit.Dica(el, "Processador e RAM (CPU)", "Mais lento, mas não depende da memória nem do driver da placa de vídeo, que fica livre para jogos e vídeos.");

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
