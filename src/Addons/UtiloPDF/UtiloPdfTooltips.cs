using System.Windows;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// As dicas, todas num lugar só. São o cartãozinho do Utilo, sem sombra, e somem assim que o mouse sai do controle
    /// (<see cref="Kit.FecharDicas"/>, chamada na raiz da tela).
    /// </summary>
    static class UtiloPdfTooltips
    {
        static T D<T>(T el, string t, string x, params string[] p) where T : FrameworkElement => Kit.Dica(el, t, x, p);

        public static T Ferramenta<T>(T el, Tipo t) where T : FrameworkElement => t switch
        {
            Tipo.Lapis => D(el, "Lápis", "Desenha à mão livre. Em Opções dá para trocar o pincel: sólido, caligrafia, spray ou óleo."),
            Tipo.Retangulo => D(el, "Retângulo", "Arraste na página para desenhar. Segure Shift para sair um quadrado."),
            Tipo.Arredondado => D(el, "Retângulo arredondado", "Com o raio fixo, a curva dos cantos não muda quando você estica a caixa."),
            Tipo.Circulo => D(el, "Círculo", "Arraste na página para desenhar. Segure Shift para sair um círculo perfeito."),
            Tipo.Linha => D(el, "Linha", "Arraste de uma ponta à outra. Segure Shift para prender o ângulo. A seta fica em Opções."),
            Tipo.Tarja => D(el, "Tarja", "Apaga de verdade o que está embaixo. Ao salvar, a página tarjada vira imagem e nada do que foi coberto fica no arquivo, nem para copiar ou pesquisar."),
            Tipo.Texto => D(el, "Adicionar texto", "Clique na página e escreva. Dois cliques num texto pronto voltam a editar."),
            Tipo.Anotacao => D(el, "Anotação", "Um texto dentro de uma caixa com fundo e borda. A linha quebra sozinha."),
            Tipo.CampoTexto => D(el, "Input box", "Um campo de uma linha para quem receber o PDF preencher."),
            Tipo.CampoLista => D(el, "Dropdown", "Uma lista que abre e deixa escolher uma opção."),
            Tipo.CampoMarcar => D(el, "Caixa de seleção", "Liga e desliga, sem depender das outras."),
            Tipo.CampoOpcao => D(el, "Botão de opção", "Os do mesmo grupo se excluem: só um fica marcado."),
            Tipo.CampoArea => D(el, "Área de texto", "Um campo de várias linhas."),
            Tipo.CampoMultipla => D(el, "Lista múltipla", "Uma lista aberta em que dá para escolher vários itens."),
            Tipo.CampoData => D(el, "Campo de data", "Confere a data digitada nos programas que rodam os scripts do formulário, como o Acrobat e os navegadores."),
            _ => D(el, "Botão de ação", "Limpa o formulário, imprime ou abre um endereço."),
        };
        public static T Capturar<T>(T el) where T : FrameworkElement => D(el, "Capturar fonte", "Clique num texto do PDF para escrever com a fonte mais parecida, no mesmo tamanho e cor.");
        public static T GuardarAssinatura<T>(T el) where T : FrameworkElement => D(el, "Salvar assinatura neste PC", "Fica cifrada pelo Windows e só abre nesta conta, neste computador. Desmarcada, a assinatura some quando o Utilo fecha.");
        public static T Data<T>(T el) where T : FrameworkElement => D(el, "Pôr a data junto", "A data de hoje entra embaixo da assinatura, como um texto que dá para editar.");
        public static T Proteger<T>(T el) where T : FrameworkElement => D(el, "Proteger", "Senha para abrir e restrições de impressão e cópia, com cifra " + PdfSecurityService.Cifra + ". Vale a partir do próximo salvamento.");
        public static T Comprimir<T>(T el) where T : FrameworkElement => D(el, "Comprimir", "Diminui as imagens do PDF ao salvar. Textos e desenhos continuam nítidos.");
        public static T Fundo<T>(T el) where T : FrameworkElement => D(el, "Fundo / Marca d'água", "Papel timbrado atrás do conteúdo, ou um texto, imagem ou cor por cima dele.");
        public static T Trava<T>(T el) where T : FrameworkElement => D(el, "Raio fixo", "Ligado, esticar a caixa não muda a curva dos cantos. Desligado, o raio cresce junto com ela.");
        public static T GuardarPadrao<T>(T el) where T : FrameworkElement => D(el, "Salvar como padrão", "Guarda a aparência de agora com um nome, para usar de novo em qualquer documento.");
        public static T Remover<T>(T el) where T : FrameworkElement => D(el, "Remover arquivo", "Fechar e remover o arquivo atual para abrir outro. O PDF no computador não é apagado.");
        public static T Rascunho<T>(T el) where T : FrameworkElement => D(el, "Salvar rascunho", "Guarda este momento do documento. Depois, um clique volta a ele, e o que havia continua no Desfazer.");
        public static T Grupo<T>(T el) where T : FrameworkElement => D(el, "Grupo", "Botões com o mesmo grupo trabalham juntos: marcar um desmarca os outros.");
        public static T Olho<T>(T el) where T : FrameworkElement => D(el, "Visualizando", "É a página aberta no meio da tela. A barra azul é outra coisa: marca a página que você escolheu com um clique, e aí o Desfazer vale só para ela. Clique de novo para soltar.");
        public static T Cadeado<T>(T el) where T : FrameworkElement => D(el, "Cadeado", "Fechado, este objeto não se move, não muda de tamanho e não é excluído. Continua dando para clicar nele e trocar cor e texto.");
        public static T Obrigatorio<T>(T el) where T : FrameworkElement => D(el, "Obrigatório", "O programa de PDF destaca o campo e avisa quem preenche se ele ficar vazio na hora de enviar.");
        public static T SoLeitura<T>(T el) where T : FrameworkElement => D(el, "Somente leitura", "Quem abrir o PDF vê o valor, mas não consegue mudar.");
        public static T Imprime<T>(T el) where T : FrameworkElement => D(el, "Aparece ao imprimir", "Desligado, o botão funciona na tela e some do papel.");
        public static T Itens<T>(T el) where T : FrameworkElement => D(el, "Itens", "Um por linha, ou separados por ponto e vírgula.");
        public static T Dica<T>(T el) where T : FrameworkElement => D(el, "Dica do campo", "Aparece para quem preenche ao passar o mouse, e é o que os leitores de tela falam.");
    }
}
