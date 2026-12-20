# Utilo — regras para quem mexe no código

Utilo é um hub WPF/.NET 10 para Windows 11 que carrega extensões (DLLs em `src/Addons`). Código compartilhado fica em
`src/Addons/Shared` e é linkado em cada `.csproj` de extensão e no `src/Utilo/Utilo.csproj`.

## Padrão visual (obrigatório em toda tela, nova ou existente)

- Visual nativo do Windows 11: fundo escuro Mica/Acrylic, cantos arredondados, borda fina e sutil, fonte Segoe UI Variable,
  ícones Segoe Fluent Icons alinhados e centralizados com o texto.
- Azul de acento só no item sob o mouse ou selecionado.
- Painéis sobem da barra de tarefas como os flyouts do sistema; animações rápidas e suaves.
- Navegação entre telas sempre com deslize (avançar: a atual sai para a esquerda e a nova entra pela direita; voltar: o inverso).
- Rolagem sempre com o `SmoothWheel` (barra fina, rola sem precisar clicar antes).
- Tooltips sempre no estilo personalizado (nunca a caixa branca padrão do Windows).
- Sistema fixo de margens, espaçamentos, fontes e cores. Interface em português, sem textos de dica desnecessários.

## Hover: transição suave obrigatória

Todo botão, linha de menu, botão de ícone, card, aba ou qualquer elemento clicável que muda a cor de fundo (Background/fill)
no hover, no pressionado ou ao ser selecionado **precisa animar essa cor** — ~150 ms, ease-out (desacelerando), na entrada e
na saída. Troca seca/instantânea de cor de hover é proibida.

Como fazer:

- **XAML (estilos/templates com gatilhos):** a borda cujo Background os gatilhos trocam deve ser `u:HoverBorder` em vez de
  `Border` (`xmlns:u="clr-namespace:Utilo.Addons"`). Os gatilhos continuam iguais; a `HoverBorder` anima sozinha.
  Em XAML montado por `XamlReader.Parse` dentro de string, use `xmlns:u='clr-namespace:Utilo.Addons;assembly=<NomeDoAssembly>'`
  (`ThemeKit.Load` já acrescenta o assembly sozinho nos dicionários de tema).
- **C# (MouseEnter/MouseLeave):** nunca `x.Background = cor;`. Use `global::Utilo.Addons.Hover.Fundo(x, cor);`.
- Implementação: `src/Addons/Shared/HoverBorder.cs` (`Hover.Duracao`, `CubicEase` EaseOut). Mude a duração só lá.

## Erros

- Nada de `catch { }` mudo. Registre com `global::Utilo.Addons.Falha.Registrar(ex)` (dedup por local, limite global; vai para
  `%LocalAppData%\Utilo\logs`). Prefira capturar o tipo de exceção esperado.

## Versões e lançamentos

- Não troque o número da versão nem publique release no GitHub antes do Kevin confirmar que testou e funcionou no PC dele.
- Toda versão lançada ganha notas de atualização (corrigido, adicionado, visual) no histórico do app (`CHANGELOG.md`) e no GitHub.
- Entrega de teste: instalador `.exe` (`./build.sh --teste NOME.exe`) na pasta Downloads do Kevin.
