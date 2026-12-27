using System.Windows;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// As dicas, todas num lugar só. São o cartãozinho do Utilo, sem sombra, e somem assim que o mouse sai do controle
    /// (<see cref="Kit.FecharDicas"/>, chamada na raiz da tela).
    /// </summary>
    static class UtiloDocsTooltips
    {
        static T D<T>(T el, string t, string x, params string[] p) where T : FrameworkElement => Kit.Dica(el, t, x, p);

        public static T AbrirArquivo<T>(T el) where T : FrameworkElement => D(el, "Abrir arquivo", "Fotos (JPG, PNG, WebP, TIFF, BMP, HEIC) e PDFs escaneados. Dá para escolher vários de uma vez. Atalho: Ctrl+O.");
        public static T RemoverArquivo<T>(T el) where T : FrameworkElement => D(el, "Remover arquivo", "Fecha o arquivo atual para abrir outro. O original no computador não é apagado.");
        public static T LadoALado<T>(T el) where T : FrameworkElement => D(el, "Lado a lado", "A foto original e o resultado ao mesmo tempo. O zoom anda junto nos dois.");
        public static T SoOriginal<T>(T el) where T : FrameworkElement => D(el, "Original", "Só a foto como veio.");
        public static T SoResultado<T>(T el) where T : FrameworkElement => D(el, "Resultado", "Só a página pronta, como vai sair no arquivo.");
        public static T Alinhar<T>(T el) where T : FrameworkElement => D(el, "Alinhar", "Corrige a inclinação da foto e limpa a página. Arraste os quatro cantos azuis até as pontas do papel.");
        public static T Ocr<T>(T el) where T : FrameworkElement => D(el, "OCR", "Lê o texto da página para pesquisar, copiar e exportar. Também acha tabelas.");
        public static T Assinar<T>(T el) where T : FrameworkElement => D(el, "Assinar", "Põe a sua assinatura e a data em qualquer lugar da página.");
        public static T Texto<T>(T el) where T : FrameworkElement => D(el, "Texto", "O texto lido, para conferir e corrigir antes de exportar.");
        public static T Exportar<T>(T el) where T : FrameworkElement => D(el, "Exportar", "Salva o resultado no PC, na resolução inteira da foto. Atalho: Ctrl+S.");

        public static T Ajustar<T>(T el) where T : FrameworkElement => D(el, "Ajustar", "Mostra a página inteira. Atalho: Ctrl+0.");
        public static T Cem<T>(T el) where T : FrameworkElement => D(el, "100%", "Cada pixel da foto ocupa um pixel da tela. Atalho: Ctrl+1.");
        public static T Afastar<T>(T el) where T : FrameworkElement => D(el, "Afastar", "Ou Ctrl e a roda do mouse, em cima da página.");
        public static T Aproximar<T>(T el) where T : FrameworkElement => D(el, "Aproximar", "Ou Ctrl e a roda do mouse, em cima da página.", "Para andar pela página, arraste com o botão do meio do mouse ou segurando a barra de espaço.");
        public static T GirarEsquerda<T>(T el) where T : FrameworkElement => D(el, "Girar para a esquerda", "Um quarto de volta.");
        public static T GirarDireita<T>(T el) where T : FrameworkElement => D(el, "Girar para a direita", "Um quarto de volta.");

        public static T Detectar<T>(T el) where T : FrameworkElement => D(el, "Auto-detectar bordas", "Procura o papel na foto e põe os cantos sozinho. Se o papel e a mesa tiverem quase a mesma cor, ajuste os cantos à mão.");
        public static T FiltroOriginal<T>(T el) where T : FrameworkElement => D(el, "Original", "As cores da foto, sem mudar nada.");
        public static T FiltroDocumento<T>(T el) where T : FrameworkElement => D(el, "Documento", "Papel branco, sem sombra nem amarelado. Carimbos e canetas continuam coloridos.");
        public static T FiltroCinza<T>(T el) where T : FrameworkElement => D(el, "Cinza", "O mesmo papel limpo, em tons de cinza. Bom para fotos e desenhos no papel.");
        public static T FiltroContraste<T>(T el) where T : FrameworkElement => D(el, "Alto contraste", "Preto no branco, como uma fotocópia. Bom para letra apagada.");
        public static T Resetar<T>(T el) where T : FrameworkElement => D(el, "Resetar página", "Volta os cantos, o giro, o filtro e a luz para como a página abriu. As assinaturas ficam.");
        public static T EmTodas<T>(T el) where T : FrameworkElement => D(el, "Aplicar filtro em todas", "Usa o filtro, o brilho e o contraste desta página em todas. Os cantos de cada uma não mudam.");

        public static T Caixas<T>(T el) where T : FrameworkElement => D(el, "Mostrar caixas de texto", "Contorna cada palavra lida, em cima do resultado.");
        public static T Tabelas<T>(T el) where T : FrameworkElement => D(el, "Detectar tabelas", "Acha tabelas com ou sem riscos e pinta as células de azul. No Word elas viram tabelas de verdade.");
        public static T Juntas<T>(T el) where T : FrameworkElement => D(el, "Juntar as tabelas numa planilha só", "Vale para o Excel. Desligado, cada tabela fica numa planilha própria do mesmo arquivo.");
        public static T Guardar<T>(T el) where T : FrameworkElement => D(el, "Salvar assinatura neste PC", "Fica cifrada pelo Windows e só abre nesta conta, neste computador. Desmarcada, a assinatura some quando o Utilo fecha.");
        public static T Situacao<T>(T el, bool alinhada, bool lida, bool assinada, string nome) where T : FrameworkElement
        {
            var p = new System.Collections.Generic.List<string>();
            if (alinhada) p.Add("alinhada"); if (lida) p.Add("texto lido"); if (assinada) p.Add("assinada");
            return D(el, nome, p.Count == 0 ? "Ainda sem alterações." : char.ToUpper(string.Join(", ", p)[0]) + string.Join(", ", p)[1..] + ".");
        }
    }
}
