using System.Windows;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>As dicas com título, todas num lugar só. Somem assim que o mouse sai do controle (<see cref="Kit.FecharDicas"/>, na raiz da tela).</summary>
    static class Dicas
    {
        static T D<T>(T el, string t, string x, params string[] p) where T : FrameworkElement => Kit.Dica(el, t, x, p);

        public static T Comparar<T>(T el) where T : FrameworkElement => D(el, "Antes e depois", "Clique para dividir a tela e arraste a linha. Segure o botão para ver a foto original inteira; solte para voltar.");
        public static T Automatico<T>(T el) where T : FrameworkElement => D(el, "Automático", "Mede a foto escolhida e acerta exposição, contraste, luzes, sombras e temperatura. Dá para desfazer.");
        public static T Avancado<T>(T el) where T : FrameworkElement => D(el, "Modo avançado", "Mostra o histograma, a cor por canal com curvas, detalhe e óptica, e as máscaras. Desligado, o que já foi feito com eles continua valendo.");
        public static T Remover<T>(T el) where T : FrameworkElement => D(el, "Remover arquivo", "Fecha o projeto para abrir outro. As fotos no computador não são apagadas.");
        public static T Versao<T>(T el) where T : FrameworkElement => D(el, "Salvar versão", "Guarda este momento das edições. Depois, um clique em Versões volta a ele.");
        public static T Molduras<T>(T el) where T : FrameworkElement => D(el, "Molduras", "As camadas do projeto. A primeira é a que fica por cima; arraste para mudar a ordem.");
        public static T Cadeado<T>(T el) where T : FrameworkElement => D(el, "Cadeado", "Fechado, a moldura não se move, não gira, não muda de tamanho e não é excluída. Cor e luz continuam editáveis.");
        public static T Guardar<T>(T el) where T : FrameworkElement => D(el, "Salvar como padrão", "Guarda os ajustes de agora com um nome, para usar em qualquer foto.");
        public static T Tarja<T>(T el) where T : FrameworkElement => D(el, "Tarja", "Cobre com uma cor. No arquivo exportado, o que está embaixo deixa de existir.");
        public static T Desfoque<T>(T el) where T : FrameworkElement => D(el, "Desfoque", "Embaça de vez. No arquivo exportado não há como voltar atrás. Para dados sensíveis, prefira a tarja.");
        public static T Pixelar<T>(T el) where T : FrameworkElement => D(el, "Pixelar", "Troca por quadrados grandes. No arquivo exportado não há como voltar atrás. Para dados sensíveis, prefira a tarja.");
        public static T Preciso<T>(T el) where T : FrameworkElement => D(el, "Preciso", "O melhor recorte, com fios de cabelo e beiradas finas. Feito para placa de vídeo; só no processador demora mais e usa uns 7 GB de memória.");
        public static T Leve<T>(T el) where T : FrameworkElement => D(el, "Leve", "Rápido também sem placa de vídeo. Pode perder detalhes finos na beirada.");
        public static T Borda<T>(T el) where T : FrameworkElement => D(el, "Suavizar borda", "Amacia o encontro do recorte com o fundo novo, sempre para dentro: nada do fundo antigo volta.");
        public static T Importar<T>(T el) where T : FrameworkElement => D(el, "Importar LUT", "Uma tabela de cores .cube, 1D ou 3D. Uma cópia fica guardada no Utilo.");
        public static T Vazar<T>(T el) where T : FrameworkElement => D(el, "Suavidade (Pena)", "Suaviza a transição da borda da máscara. Em 0 o corte é seco; quanto maior, mais aos poucos o efeito começa.");
        public static T Gps<T>(T el) where T : FrameworkElement => D(el, "Local da foto (GPS)", "Desligado, o arquivo sai sem o lugar onde a foto foi tirada, e o resto dos dados continua.");
        public static T Exif<T>(T el) where T : FrameworkElement => D(el, "Dados da câmera (EXIF)", "Câmera, lente, exposição e data. Desligado, o arquivo sai sem nenhum deles.");
        public static T Canvas<T>(T el) where T : FrameworkElement => D(el, "Manter o tamanho do projeto", "Ligado, cada arquivo sai do tamanho do projeto, com a moldura no lugar dela. Desligado, sai só a moldura.");
        public static T Proporcao<T>(T el) where T : FrameworkElement => D(el, "Manter a proporção", "Ligado, mudar a largura muda a altura junto.");
    }
}
