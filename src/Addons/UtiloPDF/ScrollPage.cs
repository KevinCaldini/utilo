using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;

namespace Utilo.Addons.Pdf
{
    /// <summary>Tudo o que rola no Utilo PDF: 8 px dos quatro lados por dentro da rolagem e o recorte arredondado também em cima.</summary>
    static class Rolavel
    {
        public static ScrollViewer De(FrameworkElement pagina)
        {
            pagina.Margin = new Thickness(Tokens.Respiro); RecorteArredondado.SetEmCima(pagina, true);
            return Peca.Rolagem(pagina);
        }
    }
}
