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
- **A cor do meio do caminho** leva a transparência em conta (`Transicao`, no `HoverBorder.cs`). Nunca use a `ColorAnimation` do WPF entre um branco quase transparente e uma cor sólida: ela passa por um clarão
  (era a piscada das caixas de texto ao ganhar o foco).
- **Hover só pelo contorno:** `HoverBorder` com `AnimaBorda="True"` anima também o `BorderBrush`, no mesmo tempo (cores em "Bordas finas do Windows 11").
- **C# (MouseEnter/MouseLeave):** nunca `x.Background = cor;`. Use `global::Utilo.Addons.Hover.Fundo(x, cor);`.
- Implementação: `src/Addons/Shared/HoverBorder.cs` (`Hover.Duracao`, `CubicEase` EaseOut). Mude a duração só lá.

## Tema claro nas extensões (`AddonTheme`)

As telas das extensões são escritas nas cores do escuro, e o `AddonTheme` converte cada pincel no claro (`ThemeKit.ToLight`): janelas, listas e dicas abertas por elas
(`Popups`) e as opções mostradas dentro do Hub (`Parte`, chamada para todo `Embed()`).

- **Cor que é dado, não pele** (amostra, cor capturada, cor de uma nota ou pasta): `ThemeKit.Fixa(pincel)` no C# ou `Tag="cor-fixa"` no elemento do XAML (vale para tudo dentro dele). Sem isso o "Preto" vira
  branco e o Conta-gotas mostra uma cor que não é a capturada.
- **Pincel animado não é a cor original:** a `HoverBorder` e o `Hover.Fundo` guardam a cor pedida (`Hover.Fonte`), e é ela que o `AddonTheme` converte. Guardar a cor do pincel no meio do caminho deixava
  botões com o azul do tema claro depois de voltar ao escuro.
- **Hover no C#:** passe sempre a cor do escuro; quem converte é o Utilo. Janela com tema próprio (Sound, Faixas, Docs, PDF, Fotos, Dispositivos, Brilho e Tela) põe nos recursos dela `Utilo.TemaProprio` e o Utilo não mexe.
- O tema que vale é `ThemeKit.Light` (a escolha desta extensão ou, sem uma, a do Utilo), nunca `ThemeKit.SystemLight()`, a não ser quando o assunto é o próprio Windows (cursores, barra de tarefas).
- Mudou o conversor ou uma tela, confira escuro, claro e escuro de novo: a primeira e a última imagem têm de ser iguais.

## Pre-Update & Pre-Feature Regression Checklist (obrigatório, sempre)

**Antes de dar por pronto QUALQUER módulo novo, correção ou atualização, o Claude confere os cinco itens abaixo, um por um, e diz no relatório o que conferiu e como.** Vale também para mudança pequena: a
rolagem já piorou duas vezes por causa de código que não tinha nada a ver com rolagem. Item que não deu para conferir é dito como não conferido, nunca dado por certo.

1. **Rolagem lisa em todo menu e popup.** Sem `ScrollViewer` dentro de `ScrollViewer` à toa, sem `OpacityMask`, `VisualBrush` ou desenho pelo processador (`SoftwareOnly`), sem atraso no `PreviewMouseWheel`: o
   primeiro clique da roda já move a lista. Nada pesado em `LayoutUpdated`, `ScrollChanged` ou `CompositionTarget.Rendering` (veja "Rolagem: o que não pode voltar").
2. **Sombra zero** em todo popup, lista suspensa, menu e dica.
3. **Cantos de 8 px, respiro interno de 8 px iguais nos quatro lados e recorte arredondado** do que rola (`RecorteArredondado`) intactos. Nunca tire um deles para esconder lentidão: conserte a causa. (Só o
   Utilo Sound segue com 12 dos lados, como diz a seção dele.)
4. **Escuro, Claro e Automático** (`AppsUseLightTheme`: 1 é claro, 0 é escuro) trocam na hora, com a janela aberta, sem nenhum texto, borda ou ícone preso na cor do tema antigo.
5. **Nenhum ícone quebrado:** nada de quadradinho `[]`, `?` ou glifo sem mapa na fonte. Abra também as dicas: dica montada com um elemento fixa a fonte e a cor dela.

### Rolagem: o que não pode voltar

- **`LayoutUpdated` do WPF avisa todas as janelas, não só a que mudou**, e rolar refaz o layout a cada quadro. Era a causa do engasgo de dez/2026: cada painel já aberto ouvia o aviso e varria a própria árvore
  inteira (`AddonTheme`), também escondido, a cada quadro; com 8 painéis abertos, um quadro custava de 3 a 5 vezes mais. Hoje ouve **um só** por todas (`AddonTheme.MudouLayout`), só varre as janelas à vista e
  espera a rolagem acabar. Código novo nunca põe trabalho em `LayoutUpdated`; se for inevitável, sai na primeira linha quando `Rolagem.Atual` não é nulo.
- **Nada de `BitmapCache` para rolar** (saiu da `SmoothWheel`): a cada giro a placa pintava a página inteira numa imagem antes do primeiro quadro, também o que estava fora da vista, e pintava de novo ao soltá-la no fim. O
  registro mostrava 30 a 36 ms parados em todo giro, com 7 ms de média: era a rolagem "travada". A lista anda em pixels inteiros pelo `ScrollToVerticalOffset`, e a fração vai num
  `TranslateTransform` do conteúdo, zerado ao parar: só em pixels inteiros, a freada do fim vinha aos degraus (medido). O destino não é arredondado, porque o touchpad manda passos de menos de 1 px.
- **`Rolagem`** (`HoverBorder.cs`) diz, para o processo inteiro, que lista está rolando. O `Hover.Pausado` sai dela.
- **Durante a rolagem, o mouse para numa tampa vazia** (`RecorteArredondado.Tampado`). Nunca ligue e desligue `IsHitTestVisible` no conteúdo: o WPF passa por cada elemento dele, e numa lista cheia o primeiro
  clique da roda atrasava.
- **Lista virtualizada:** as linhas que nascem rolando são convertidas para o tema no mesmo layout, antes de aparecer.
- **Confira com números:** o registro traz "rolagem: N quadros, X ms cada, o pior Y ms" no primeiro giro de cada extensão e quando engasga. Compare antes e depois, com vários painéis já abertos, no escuro e no claro.

## Tema e engrenagem em todo menu (obrigatório)

**Todo menu, painel, janela e popup do Utilo e das extensões, novo ou existente, tem a engrenagem de Configurações, e nela o seletor de tema com as três opções, sempre nesta ordem e com estes nomes:**

| Opção | O que faz |
|---|---|
| **Automático** | segue o Windows (`AppsUseLightTheme`, em `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`): **1 é claro, 0 é escuro**. Nunca o contrário, e muda na hora quando o Windows muda |
| **Escuro** | sempre escuro |
| **Claro** | sempre claro |

- **Uma escolha por extensão**, valendo para todas as janelas dela (`ThemeKit.Choice`, `ThemeKit.Light`). Quem guarda é o Utilo (`Settings.TemasDasJanelas`), nunca a extensão. Escolher o mesmo que o Utilo volta a
  segui-lo. A tela da extensão em Meus Apps mostra a mesma linha **Tema** (`LinhaDoTema`), e o tema do próprio Utilo fica nas Configurações dele.
- **Troca com tudo aberto:** cor central por `DynamicResource` (`Utilo.Borda.*`) e o resto pelo `AddonTheme` ou pelo tema da própria janela. Nenhum texto, borda ou ícone pode ficar na cor do tema antigo, nem
  numa lista ou janelinha aberta. O contorno de fora também conta: quando o tema da janela não é o do Utilo, o `AddonTheme.Contornos` leva as bordas certas junto.
- **Peças prontas** (`src/Addons/Shared/Aparencia.cs`), nunca outro seletor desenhado à mão:
  - painel da barra que não tinha configurações: `PainelComConfiguracoes` (a tela desliza para a página de Configurações) e `PainelComConfiguracoes.Engrenagem` no cabeçalho;
  - tela de configurações que já existe: a seção **Aparência** em primeiro lugar (`Aparencia.Secao` ou `Aparencia.Primeira`);
  - janela grande com gaveta (Sound, Faixas, Docs, PDF, Fotos, RGB, Synth, Gamepad, Record): o cartão Aparência no alto da gaveta;
  - janela pequena, cartão ou menu: `Aparencia.Icone`, a engrenagem que abre uma janelinha com o seletor e, se houver, as outras ações.
- **Janela sem classe própria** (`new Window`) diz de quem é: `janela.Resources["Utilo.Dona"] = ThemeKit.Dona`. Sem isso ela segue o tema do Utilo, não o da extensão.
- **Menu rápido da bandeja** (`TrayLauncher`, a grade de ícones): **sem engrenagem e sem faixa embaixo**, porque o Kevin pediu. É só para abrir as extensões, e segue o tema do Utilo.
- **Sem engrenagem, de propósito**, porque duram um instante ou não têm onde clicar: avisos (atualização, lembrete, prazo de nota, recado de atalho), menu do botão direito, dicas, listas suspensas, a lupa e a
  escolha de área na tela, a Tela de Descanso e os efeitos por cima da área de trabalho. Eles seguem o tema de quem os abriu.
- Tela nova: confira escuro, claro e escuro de novo **sem fechar a janela**, e o Automático com o Windows nos dois modos.

## Interruptores: só o próprio interruptor (regra global, obrigatória)

**Em todos os módulos do Utilo, o interruptor (liga/desliga) SÓ responde ao clique em cima dele mesmo.** Nunca deixe a linha inteira, o texto da opção, o espaço vazio nem o cartão em volta ligar ou desligar
um interruptor: a pessoa muda sem querer algo que só foi ler.

- Na linha de opção, quem recebe o clique é só o `CheckBox` da chave (36 a 40 px por 18 a 20): nada de `MouseLeftButtonUp` na linha, `Label` com `Target`, texto dentro do `Content` da chave, nem mãozinha ou
  hover na linha. O "i" de explicação continua sendo dele mesmo.
- Chave com ícone e texto no mesmo modelo (`ChaveDeModo`, o "Modo avançado"): fundo, ícone e texto com `IsHitTestVisible="False"`; só o desenho da chave reage, e o hover aparece só nela.
- **Uma exceção, pedida pelo Kevin: Atalhos do menu rápido** (`QuickMenuOrder.cs`, nas Configurações). A linha inteira clareia com o mouse (150 ms) e tem a mãozinha antes das setas, porque ali se muda a ordem. O clique na linha
  continua sem fazer nada, e só a chave liga e desliga. Mãozinha e setas passam pelo mesmo `Mover`; arrastando, a vaga azul mostra onde a linha cai, as vizinhas abrem espaço e a página rola perto da beirada.
  - **Lista / Grade** (`QuickMenuGrid.cs`; `Settings.TrayGrade`): só no **Personalizado**. A Grade é o menu rápido em tamanho maior, com os atalhos ligados na Lista, e as contas são as do próprio menu (`GradeDoMenu`, em
    `QuickMenuSlots.cs`: o primeiro da Lista fica embaixo, à esquerda). As setas, com o mouse em cima, **trocam** o ícone com o vizinho e mais nada; sem vizinho, a seta não aparece. **Arrastar** empurra os outros em cascata.
    As duas vistas gravam a mesma `TrayOrdem`, e um atalho desligado guarda o lugar dele. Mexeu nas contas: `dotnet run --project tools/loja/confere.csproj`.
- Peças prontas, que já fazem isto: `Peca.Interruptor` (Docs, PDF, Fotos, RGB, Synth e Gamepad), `PecasDoPainel.Chave` e os estilos `Switch` e `HubSwitch`. Linha nova usa uma delas.
- **Não é interruptor** e continua valendo na linha toda: item de lista para escolher ou marcar (`LinhaMarcar`), aba, botão e linha que abre outra tela. Nesta, a chave dentro da linha não abre a tela, e a linha não mexe na chave.
- Tela nova ou mexida: clique no texto, no espaço vazio e no cartão, e confira que nada muda; depois clique na chave.

## Barra azul lateral: só no selecionado

- A barrinha azul à esquerda (`Mark` nos estilos `Row`/`ListRow`) marca **só** o item selecionado/ativo (página atual,
  item escolhido pelo teclado). No hover a linha só clareia o fundo (animado, `HoverBorder`), **sem** barra azul.
- Em C#, o mesmo: `MouseEnter` muda o fundo com `Hover.Fundo`, nunca mostra a marca; a marca acompanha a seleção.

## Regra dos 8 px: a borda de todo menu (obrigatória)

Todo menu, painel, janela, gaveta e popup do Utilo tem **8 px iguais dos quatro lados** entre a borda de fora e os cartões ou grupos
de dentro, e **8 px entre os cartões** vizinhos. É a medida padrão de borda interna, `padding` e calha de todo módulo novo.

- **Simetria:** `esquerda == direita` e `em cima == embaixo`, sempre 8. O total da esquerda é igual ao da direita **com ou sem barra de
  rolagem**: a barra flutua dentro dos 8 px da direita e nunca reserva coluna nem empurra o conteúdo.
- **Como fazer:** `Tokens.Respiro` (8), `Tokens.Pagina8` (`8,0,8,8`) na página que rola e o estilo **`OverlayScroll8`** (`Theme.xaml`), que é o
  `OverlayScroll` com a barra fina centrada numa faixa de 8 px. O `RecorteArredondado` lê a margem lateral da página e refaz sozinho o respiro
  de baixo, então o último cartão também para a 8 px da borda.
- **Uma camada só:** os 8 px são a **soma** de tudo entre a borda e o cartão (margem da página + `Padding` do painel + margem do cartão). Não
  some duas camadas de 8.
- **Não confunda com o risco de 1 px** (`BorderThickness="1"`, borda fina de cartão, janela e popup): aquele é um traço, este é espaço. O traço
  continua com 1 px.
- **Não confunda com o raio:** o canto também é 8 (veja "Cantos de 8 px"), mas é outra conta. Os 8 px daqui são distância, não curva.
- **Hover e selecionado não mudam a conta:** a barra azul do selecionado fica por cima do cartão, sem reservar coluna; no hover só o fundo muda,
  animado e sem barra (nas gavetas e em Camadas do Utilo PDF, só o contorno).
- **Onde ainda há 12:** só no **Utilo Sound** (veja "Simetria lateral"). Todos os outros, também os painéis da direita, passaram para 8 em jan/2027, com o
  **Utilo Gamepad** como referência.

## Ícone de ação: 14 px em todo lugar (obrigatório)

**Todo ícone genérico** (engrenagem, resetar, voltar, mais, fechar de cartão, fixar, lixeira, lápis, tocar, seta de abrir) tem **14 px** (`Tokens.Icone`), dentro de um botão de **28 px** nos painéis
(32 na barra de cima das janelas grandes), com 2 px entre vizinhos. Era 11, 12, 13 ou 15, conforme a tela.

- **No cabeçalho:** margem `Tokens.Cabecalho` (`14,14,10,10`); o último botão leva `Tokens.BotaoDaPonta`, e o fundo do hover dele termina na linha dos cartões, a 8 px da borda. A engrenagem é sempre
  `Aparencia.Icone` ou `PainelComConfiguracoes.Engrenagem`, que não recebem tamanho.
- **Um desenho só** (`Simbolo` e `IconeDeAcao`, em `Tokens.cs`): todo ícone genérico sai de uma constante de `Simbolo` (o glifo da Segoe Fluent Icons) desenhada por `IconeDeAcao`, também no XAML:
  `<u:IconeDeAcao Text="{x:Static u:Simbolo.Engrenagem}"/>`. **Nunca** um `Path` desenhado à mão, nem o código do glifo escrito na tela. A engrenagem é uma: a de **6 dentes**, a mesma do Windows. Fixar é `Fixar` solto e `Fixado`
  (cheio, azul) preso; Buscar, Voltar, Lixeira, Lápis, Recarregar, Desfazer, Copiar e Abrir seguem o mesmo caminho. Só a engrenagem do Microfone é vetor (`MicIcon`), também de 6 dentes, porque imita o ícone cheio da barra.
- **Uma cor só:** parado `#D0D0D0` (`Simbolo.Cor`), com o mouse `#FFFFFF` (`Simbolo.CorNoMouse`), em 150 ms. O `IconeDeAcao` herda a cor do botão: não escreva outra. A lixeira é a exceção, igual em todo lugar: fica vermelha com o
  mouse (`#FF99A4` sobre `#26FF99A4`), pelos estilos `DeleteButton`, `TrashAction` (só aparece com o mouse na linha) e `BotaoPerigo` (janelas grandes).
- **O padrão do `IconeDeAcao` vem de um estilo**, nunca do construtor: valor escrito no construtor vence o que um `ControlTemplate` ou `DataTemplate` pede, e a lupa da pesquisa ia parar no meio da caixa.
- **Ficam de fora:** Minimizar e Fechar da janela (10, o do Windows), o ícone de Loja do cabeçalho (18), o ícone grande de tela vazia e o que é desenho, não ação.

## Cantos de 8 px (obrigatório)

**Tudo tem raio 8** (menos o vídeo da Loja, 24: veja "Loja") (`Tokens.Raio`, `SemMoldura.Raio`): janela, painel, menu, lista, popup, dica, aviso, cartão, botão, campo, linha de lista e o recorte do que rola. O canto antigo de 4 px não existe mais.

- **Ficam menores, de propósito**, porque com 8 virariam pílula torta: selos e etiquetas de até 22 px de altura, bolinhas, caixinha de marcar (3), barra azul do selecionado (1,5), trilho do controle
  deslizante (2), barra de rolagem (3), barras de progresso e de nível, amostras de cor pequenas, os botões dentro de um grupo (6, por dentro do contorno de 8) e o ícone do Microfone, que imita o botão da
  barra do Windows (4).
- **Curva dentro de curva:** quem encosta por dentro numa borda de 1 px usa 7. Raio que é dado da pessoa (objeto do PDF, moldura, aparelho) não entra na regra.

## Bordas finas do Windows 11 (`Bordas`, obrigatório)

Toda borda do Utilo e das extensões tem **1 px** e é quase imperceptível: branco (no escuro) ou preto (no claro) bem translúcido, nunca cinza opaco nem branco forte. As cores moram num lugar só,
`src/Addons/Shared/Bordas.cs`, e valem para o Hub, os painéis da barra, os popups e todas as extensões. Junto com elas continuam valendo os **cantos de 8 px**, os **8 px de respiro**, o recorte
arredondado do que rola e a **sombra zero**: a borda fina é o que separa um popup do fundo, então não compense com sombra nem com traço mais grosso.

| Recurso (`Utilo.Borda.*`) | Para quê | Escuro | Claro |
|---|---|---|---|
| `Janela` | contorno de fora: janela, painel, menu, lista, dica, aviso, popup, pergunta | `#1AFFFFFF` | `#18000000` |
| `Cartao` | contorno parado do que fica dentro: cartão, linha, botão, campo, etiqueta | `#12FFFFFF` | `#10000000` |
| `Divisor` | risco entre partes | `#10FFFFFF` | `#0E000000` |
| `Tracejada` | lugar vazio ou de soltar ("Criar dispositivo", Prateleira, Docs, Faixas) | `#2AFFFFFF` | `#28000000` |
| `Destaque` | contorno com o mouse em cima (150 ms, ease-out) e anel em volta de uma amostra de cor | `#2CFFFFFF` | `#26000000` |
| `Controle` | só chave, caixinha e bolinha **desligadas**: sem fundo, o contorno é tudo o que se vê delas (o mesmo do Windows) | `#8BFFFFFF` | `#72000000` |
| `Escolhida` | selecionado, ativo e foco | `#4CC2FF` | `#005FB8` |

- **XAML:** `BorderBrush="{DynamicResource Utilo.Borda.Cartao}"`, também nos gatilhos e nos estilos lidos como texto. Nunca `StaticResource` nem a cor escrita ali.
- **C#:** `Borda = Bordas.Cartao` (contorno de um `Border`), `Risco = Bordas.Divisor` (a peça de 1 px que faz a linha) e `Contorno = Bordas.Tracejada` (traço de uma forma). Na família do Utilo Sound,
  `Cores.Pintar(x, Border.BorderBrushProperty, Bordas.Cartao)`. Quem desenha à mão usa `Bordas.Cor(...)` e redesenha quando o tema muda.
- **Hover que clareia o contorno:** `HoverBorder` com `AnimaBorda`, trocando de `Cartao` para `Destaque`. O pincel animado entra na leitura do valor (`HoverBorder.Ler`), nunca com `SetCurrentValue` por
  cima do recurso: assim o WPF guardava a cor do tema antigo, e o contorno ficava preso depois de trocar o tema. O mesmo vale para fundo que vem de recurso (`FundoPorRecurso`, que o `Cores.Pintar` liga).
- **Troca de tema:** `App.ApplyTheme` chama `Bordas.Aplicar`, que troca o dicionário nos recursos do programa; cada borda acompanha na hora. Os pincéis são `ThemeKit.Fixa`, então o `AddonTheme` não os
  converte. Janela com tema próprio (Dispositivos, Brilho e Tela) põe `Bordas.DoTema` nos recursos dela.
- **Ficam de fora:** o azul do escolhido, o vermelho e o amarelo de aviso, a etiqueta colorida (a cor dela em `0x2A`), o papel e os aparelhos desenhados, o que fica sempre no escuro (vidro na área de
  trabalho, ícone da pasta das Caixas) e o risco que é desenho de ícone. Anel do escolhido numa amostra de cor pode ter 2 px.
- Mexeu em borda: confira escuro, claro e escuro de novo, com a janela aberta. Nenhum contorno pode sobrar branco no claro nem preto no escuro.

## Respiro e recorte embaixo das listas (`RecorteArredondado`)

- Toda rolagem de painel/extensão usa o estilo `OverlayScroll` (`Theme.xaml` e `FlyoutWindow.xaml`), que embrulha o
  `ScrollContentPresenter` em `u:RecorteArredondado` (`src/Addons/Shared/Recorte.cs`).
  **Nunca** monte um `ScrollViewer` sem um desses estilos nem com modelo próprio.
- O `RecorteArredondado` faz sozinho, a cada mudança de tamanho:
  - **área visível arredondada** (`RectangleGeometry` com raio 8, o dos cartões) recuada nas laterais pela margem da
    página (lida do `Margin` do conteúdo, ou do `Padding` de uma `Border` que embrulha a página) e embaixo pela mesma
    medida: o cartão que passa da borda some numa curva, nunca num corte reto;
  - **respiro de baixo igual ao das laterais:** ajusta a margem de baixo da página (descontando a margem do último
    cartão) para o fim da rolagem parar no recorte, com o mesmo espaço das laterais.
- **Quando tudo cabe não há recorte nenhum:** ele só existe com o que rolar. A lista que cabe aparece inteira, com 8 px dos quatro lados.
- **A última linha conta até o fim dela** (`Sobra`): o respiro de dentro de uma linha clicável, transparente quando parada, não é sobra. Contado assim, a margem de baixo ia a zero e o recorte comia o pé das letras
  ("Nunca — O pedal é ignorado"). Linha de lista nova é `HoverBorder`, `ButtonBase` ou `ListBoxItem`, ou uma `Border` com fundo e canto.
- Por isso a página dentro da rolagem só precisa de margem lateral (`8,0,8,…`); o valor de baixo é refeito sozinho.
  `Border.CornerRadius` e `ClipToBounds` **não** arredondam o que rola (cortam reto) — não use como substituto.
- A barra fina fica **centrada** na faixa de 8 px da direita (mesma folga dos dois lados do cartão). Não ponha
  margem de baixo extra embaixo de lista nem em cima de rodapé ("Mostrar mais" usa só `0,0,0,12`): o respiro é um só.
- Controle que usa a roda sozinho (`SmoothWheel.SetOwnWheel`, ex.: seletor min:seg) só fica com a roda quando a página
  não está rolando (450 ms desde o último clique); no meio de um giro, a página continua rolando por cima dele.
- Enquanto a `SmoothWheel` rola (`Rolagem.Atual`), `Hover.Pausado` faz as cores de hover trocarem direto (seria uma
  animação de cor por linha que passa debaixo do mouse).

## Simetria lateral (conferida pixel a pixel, dez/2026)

A distância da borda da janela até a borda do cartão é **8 px dos dois lados** (veja "Regra dos 8 px"), com ou sem barra de rolagem:

| Camada | Esquerda | Direita |
|---|---|---|
| Janela (`PanelWindow`, borda do DWM por dentro) | 0 | 0 |
| `ScrollViewer` (`OverlayScroll8`): conteúdo ocupa a largura toda; a barra (faixa de 8 px) fica **por cima**, sem reservar coluna | 0 | 0 (barra flutua dentro da margem da direita) |
| Página / `ItemsPresenter` (`Tokens.Pagina`, `Padding` da `PlainList`) | 8 | 8 |
| `GroupItem` (lista agrupada) | **0** (estilo implícito no `Theme.xaml`; o padrão do WPF põe 5) | 0 |
| Cartão `ListRow`/`Row` (margem) | 0 | 0 |
| **Total até o cartão** | **8** | **8** |
| Conteúdo dentro do cartão (`ListRow`/`Row` `12,9,12,9`; `Card` `14,11,14,12`) | 12 ou 14 | igual à esquerda |

- Era: listas agrupadas (Histórico do PC, Área de transferência, Notas) 12 + 5 = 17 à esquerda contra 12 à direita (o
  `GroupItem` padrão do WPF recua os itens 5 px), e o texto dentro das linhas 12 à esquerda contra 8/10 à direita.
- Nunca use `GroupStyle` com `ContainerStyle` próprio que recue os itens; nunca dê margem/padding lateral diferente dos
  dois lados numa camada de página, lista ou cartão. A marca azul do selecionado fica **por cima** do cartão
  (`Margin="-1,0,0,0"`), não reserva coluna.
- **Utilo Sound, Modo avançado:** a página começa rente às abas (`FimDasAbas`, 46) e tem margem `12,0,20,0` (`Pagina.AteABorda`): 12 px das abas ao cartão e 12 px do
  cartão ao risco da barra de rolagem. Antes eram 18 e 4 (o recuo das abas somava com a margem da página, e a barra ficava dentro dos 12 da direita). O Modo
  Simples não rola e continua em 12 e 12 até a borda da janela.
- O cabeçalho (`14,14,10,10`): o ícone da esquerda fica na linha dos títulos de seção (14) e o botão da direita tem 7 px de folga própria em volta do
  glifo, então ícone e glifo ficam a 15 px de cada borda.

## Sombra zero: menus e popups (regra global, obrigatória)

Vale para **todo** menu, lista suspensa, menu do botão direito, dica, aviso, seletor e popup do Utilo e das extensões, novo ou existente,
nos dois temas. Nenhum deles tem sombra, e nada do Utilo escurece a barra de tarefas. O que separa o popup do fundo é a borda de 1 px.

- **Proibido em popup:** `DropShadowEffect`, `HasDropShadow="True"`, `SystemDropShadowChrome` (o menu e a dica padrão do WPF), `CS_DROPSHADOW`,
  `DWMNCRP_ENABLED` e margem transparente em volta só para caber uma sombra.
- **Menu do botão direito:** sempre `MenuDeContexto.Abrir` (`src/Addons/Shared/MenuDeContexto.cs`), nunca `ContextMenu`. Ele abre no ponteiro e fecha
  com clique fora, Esc, roda, rolagem ou perda de foco. O de Recortar/Copiar/Colar das caixas de texto também é ele (`VestirCaixasDeTexto`, chamado
  uma vez no `App.OnStartup`): o que o WPF traz é branco e com sombra.
- **Popup curto** (não rola): `AllowsTransparency` com a `Border` arredondada, dentro de `SemSombra.Vestir(popup)`. Janela transparente não ganha
  sombra do Windows.
- **Popup que rola:** opaco, com `RenderKit.Opaco(popup, raio)`. Transparente, o WPF copia a lista inteira da placa para a memória a cada quadro.
  Ele tira a moldura do DWM (e com ela a sombra), recorta os cantos com uma região e só mostra a janela já desenhada.
- **Janela própria que faz papel de popup** (menu da bandeja, avisos): `SemSombra.Menu(hwnd)` no `SourceInitialized`.
- **Painel de vidro** (todos os da barra, Notas, Microfone, Prateleira, Espiar, pasta das Caixas): cantos de 8 px, desfoque de verdade e **sombra zero**, com `SemMoldura` + `Vidro` (`src/Addons/Shared`), já dentro
  da `PanelWindow`. O Windows não dá os três na mesma janela: o canto de 8 px do DWM traz a sombra pesada, o de 4 px ainda deixa a pequena, e o acrílico vem da mesma moldura que a sombra. Então a janela não tem
  moldura (`WindowStyle.None`, transparente por pixel, desenha a própria curva e o risco de 1 px) e quem desfoca é outra, vazia e colada logo atrás (classe `UtiloVidro`, `HostBackdropBrush` do compositor
  recortado na curva). As duas andam no mesmo aviso de mudança de lugar. Sem transparência no Windows, na economia de bateria ou sem placa, o fundo é o sólido, com os mesmos cantos.
  Janela nova com `Vidro`: `WindowStyle.None`, sem `WindowChrome` e sem `AllowsTransparency`; para sumir na hora, `Vidro.Esconder`.
- **Nunca por cima da barra:** `SemSombra.Painel(janela, cantos)` em toda janela que possa ficar "sempre por cima". O Windows põe a janela acima da barra a cada ativação (clique, volta do foco, lista que
  fecha). A correção é feita dentro do próprio `WM_WINDOWPOSCHANGING`, antes de qualquer quadro. Nunca posicione com `HWND_TOPMOST` puro: use `SemSombra.Barra(hwnd)`.
- **Quem ainda tem a sombra do Windows:** só as janelas de aplicativo de verdade (Hub, Cópia confiável, Picture-in-Picture, paleta do Conta-gotas) e o **Utilo Sound**, o **Utilo Faixas** e o **Utilo Docs**
  (`Tokens.CantosGrandes`, 2), porque o Kevin escolheu assim. Medido no PC dele, o fundo cai de 230 para 130 na borda. Se ele pedir estas três sem sombra, o caminho é o do Utilo PDF, abaixo.
- **Utilo PDF: cantos de 8 px, tom do Mica e sombra zero** (`new PanelWindow(solta, semMoldura: true)` + `src/Addons/Shared/MicaProprio.cs`), acoplado e solto. O Windows não dá os três juntos,
  medido no PC do Kevin sobre fundo branco (255): canto de 8 px do DWM, 104 na borda e 243 a 60 px; canto de 4 px, 229 na borda e 255 a 20 px; `NCRENDERING_POLICY` desligado e borda sem cor não mudam
  nada; recortar com `SetWindowRgn` tira a sombra, mas o Mica vira cinza chapado e o fundo dele ignora o recorte (canto reto). Então a janela não tem moldura nenhuma: `WindowStyle.None`, transparência
  por pixel (`DwmEnableBlurBehindWindow` com região vazia, sem janela em camadas), e a `PanelWindow` desenha a curva de 8 px e o risco de 1 px. O `MicaProprio` faz a conta do Mica: papel de parede com
  desfoque de 120 px, matiz dele com luminosidade fixa (32 no escuro, 243 no claro), misturado ao cinza em 20 % e 50 %; diferença para o Mica de verdade de no máximo 1 em 255. O papel de parede é lido
  fora da linha da interface e guardado; troca de papel de parede ou de monitor refaz. O que chega aos cantos da janela (barra de cima, véu das perguntas, gaveta) tem de acompanhar a curva. Pelo
  processador, sem transparência, os cantos saem de um recorte.
- **Animação de minimizar numa janela sem moldura:** o DWM só anima o minimizar e o restaurar de quem tem `WS_CAPTION` (medido no PC do Kevin: 0 quadros no meio do caminho sem, 11 em uns 140 ms com, igual ao
  Utilo Faixas). Mas uma janela dessas **parada na tela** com `WS_CAPTION` ganha a moldura cinza do Windows 7, com os botões antigos: a `DefWindowProc` a pinta por cima do conteúdo em vários avisos (mouse, foco,
  título, janela de abrir arquivo), não só no `WM_NCPAINT`. Então o estilo é passageiro (`SemMoldura.Legenda`): entra logo antes de minimizar (`PanelWindow.Minimizar` ou `WM_SYSCOMMAND`) e sai 400 ms depois
  da volta. Minimize sempre por `Minimizar()`, nunca mudando o `WindowState` direto nem com `Hide`. O `SemBarraDeTitulo` ainda responde `WM_NCHITTEST` com `HTCLIENT`, `WM_NCPAINT` com 0, `WM_NCACTIVATE` com 1 sem
  chamar a `DefWindowProc`, e `WM_NCCALCSIZE` com a janela inteira. A sombra é zero: não há área de moldura e o canto do DWM é o 1 (`DONOTROUND`).

## Painéis da direita: o padrão é a Prévia de Dispositivos (obrigatório)

Todo painel ou popup de configurações que abre na **direita** da tela, subindo da barra, tem o mesmo tamanho, as mesmas medidas e as mesmas peças da **Prévia de
Dispositivos**. Não vale para as janelas grandes do centro (Sound, Faixas, Fotos, Docs, PDF, RGB e Record), que têm regras próprias.

| O quê | Medida |
|---|---|
| Janela | `PanelWindow`: 460 px de largura e **altura fixa de 680** (`ShowSliding(Tokens.AlturaDoPainel)`). Nunca cresce nem encolhe com o conteúdo: o que não cabe rola, e o que sobra fica vazio. Só diminui se a tela for mais baixa que isso |
| Cabeçalho | margem `14,14,10,10` (`Tokens.Cabecalho`). Tela principal: ícone da Loja, título e engrenagem à direita. Tela de dentro: seta de voltar e título, sem engrenagem |
| Página | margem `8,0,8,24` (`Tokens.Pagina`), estilo `OverlayScroll8` com `RecorteArredondado.EmCima`: 8 px iguais dos dois lados, com ou sem barra |
| Seção | título de 12 px seminegrito e fraco, margem `6,12,0,8`, e um cartão embaixo com tudo daquele assunto |
| Cartão | estilo `Card`: padding `14,11,14,12`, raio 8, borda `Bordas.Cartao`, sem sombra |
| Linha de opção | 38 px de altura mínima: ícone de 15 numa coluna de 28, texto de 13, "i" de explicação logo depois do texto e o controle na ponta direita |
| Controles | chave; escolha lado a lado de 28 px de altura, com o escolhido em azul; botão com ícone à esquerda e o texto da ação |

- **Peças prontas:** `PecasDoPainel` (`src/Addons/Shared`): `Secao`, `Cartao`, `Linha`, `Explica`, `Chave`, `Escolha` e `Botao`. Painel novo monta a tela com elas e não desenha outra versão. Extensão com
  tema próprio põe as cores dela em `PecasDoPainel.Cor`.
- **Explicação** fica no "i", nunca num parágrafo embaixo da opção. Texto solto só para um limite que a pessoa precisa saber antes de usar.
- **Texto da dica:** herda a fonte e a cor do controle dono. Dica montada com um elemento (`TextBlock`, painel) fixa `FontFamily`, `FontSize` e `Foreground`; num ícone, sem isso, sai uma fila de quadrados azuis. O "i" não
  troca o cursor.
- **Navegação:** entre a principal e as de dentro, o deslize de sempre. A altura não muda na troca.
- **Já seguem:** Prévia de Dispositivos, Brilho e Tela e Desligar PC. Um painel da direita mais antigo passa para este padrão quando for mexido, inteiro de uma vez.

## Painéis da barra de tarefas: tokens visuais únicos

Referência aprovada: **Atalhos de texto, Notas, Prateleira e Conta-gotas**. Todo painel que sobe da barra usa
`PanelWindow` (`src/Addons/Shared/PanelWindow.cs`) e os valores de `src/Addons/Shared/Tokens.cs` (os mesmos do `Theme.xaml`).
Nenhum painel inventa fundo, cartão ou borda própria; nenhum painel da barra usa `MicaWindow` (Mica tinge de azul pelo
papel de parede — era o tom diferente do Tempo Reverso).

**Exceção pedida pelo Kevin: Utilo Sound** é uma mesa grande e usa o Mica de verdade, no tom do Reavo, com
`new PanelWindow(solta, mica: true)`. O Windows só tinge o Mica em janela com `WS_CAPTION` e ativa: sem a barra de título
ele cai num cinza chapado (`#202020`). Por isso a `PanelWindow` com `mica` mantém `WS_CAPTION` (sem `WS_SYSMENU`, que
desenha o X do Windows por cima), desliga o título que o Windows escreve em preto por trás do cabeçalho
(`SetWindowThemeAttribute`, `WTNCA_NODRAWCAPTION`) e responde `WM_NCACTIVATE` sempre como ativa. Tamanho: 60 % da largura e 75 % da altura
da área de trabalho, preso ou solto, em qualquer DPI (`SoundView.Ajustar` faz a escala do conteúdo). Só nela, o cartão tem
padding 16. A borda e os cantos da janela são os do Windows (`Tokens.CantosGrandes`, 8 px): uma borda própria por dentro, com
raio maior que o do recorte do DWM, deixa um canto quadrado sobrando atrás do arredondado.
Cores: o Sound cuida do próprio tema (`Cores.cs`). A tela é escrita nas cores escuras e pintada por recurso
(`Cores.Pintar`), cada cor com o seu par claro; trocar o tema troca os recursos, inclusive nas páginas fora da tela. A
janela se apresenta ao Utilo com o recurso `Utilo.TemaProprio` (uma `Action` chamada quando o tema muda), e o conversor
geral (`AddonTheme`) não mexe nela. Não use `ThemeKit.Map` nem pincel fixo no Sound.
Controle que se desenha sozinho (`OnRender`, `Cores.Da`): a propriedade presa em `TemaDaVez` é `object` com padrão **nulo**,
nunca `bool`. Página guardada fora da janela perde o recurso e volta ao padrão; com `false` (= escuro) ela se pintava de
claro, e na volta ao escuro o valor "não mudava": o texto dos dials ficava preto. Confira também `Cores.Claro` ao desenhar.
**Nomes dos cabos no Windows** (`NomesDoCabo`, em `src/Addons/Shared`), só o nome do aparelho, sem tocar no driver:

| Aparelho | Nome | Papel |
|---|---|---|
| CABLE Output (Gravação) | **Utilo Sound - Entrada** | o microfone que se escolhe no Discord e nos jogos |
| CABLE Input (Reprodução) | **Utilo Sound - Não usar** | ponte interna, onde o Utilo toca a voz: sempre **ativa** no Windows, escondida nas listas do Sound |
| CABLE In 16ch (Reprodução) | **Utilo Sound 16CH - Não usar** | desativada com `SetEndpointVisibility`; o nome novo só entra se não der para desativar |
| HI-FI Cable Input (Reprodução) | **Utilo Sound - Saída** | a saída padrão do PC |
| HI-FI Cable Output (Gravação) | **Utilo Sound - Não usar** | de onde o Utilo ouve o PC (não é microfone): sempre **ativa**, escondida nas listas do Sound |

Dois aparelhos têm o **mesmo nome** "Utilo Sound - Não usar": nunca escolha um aparelho pelo nome da lista. Quem é quem sai da placa
(`PKEY_DeviceInterface_FriendlyName`), do sentido (reprodução ou captura) e, na 16ch, do tipo gravado no `.inf` (`NomesDoCabo.Eh16`).
Nunca troque CABLE Input com CABLE Output. A troca roda sempre em outro processo (`Utilo.exe --nomes-do-cabo`), porque a interface
usada não é documentada; os nomes de antes ficam em `HKCU\Software\Utilo\NomesOriginais` e voltam, junto com a 16ch, no `--limpar`.
Não existe apelido editável para cartão ou aparelho (o Kevin não quer). A única exceção, pedida por ele, é o título do Stream Deck Virtual.
**COM do som** (`SomDoWindows`, `WindowsAudio.cs` em Shared): crie o enumerador e o IPolicyConfig só por `SomDoWindows.Enumerador()` e
`Politica()` (ou `Activator.CreateInstance`), nunca com `new` numa classe `[ComImport]`: o enumerador é um só por processo, e duas classes
diferentes para ele dão `InvalidCastException`. Foi o que impediu a 16ch de ser desativada.
**48000 Hz** (`TaxaDoHiFi`, `Utilo.exe --hifi-48000`): só no HI-FI Cable, com `IPolicyConfig::SetDeviceFormat` (4º método), sempre a partir
de uma cópia do formato do próprio aparelho. Sozinho, uma vez por HI-FI Cable novo e sem administrador; o UAC só no clique do botão.
**Saúde e registro dos cabos** (`CableHealth.cs`): na linha de controle, só com rota ativa. Ponta interna muda volta para 100%; "Entrada" e
"Saída" mudas só avisam no cartão. O registro (`cabos: …`) descreve as pontas dos dois cabos e só repete o que mudou.
**Chamadas não calam a voz**: toda saída do Utilo pede `SetDuckingPreference(true)`, porque um programa que abre o microfone virtual conta
como chamada, e o som que o Windows abaixaria é a própria voz, tocada no cabo.
Dicas: o WPF deixa a dica aberta enquanto o mouse estiver entre o controle e ela; `Kit.FecharDicas(raiz)` fecha na hora em que
o mouse sai do controle. Toda lista ou janela nova do Sound chama essa função na raiz.
O botão **Tutorial**, ao lado de Modo avançado, abre `installer/videos/sound-tutorial.mp4` dentro da janela; os botões com texto do
cabeçalho têm a mesma altura (`AlturaDoCabecalho`, no `SoundTheme.xaml`). Nomes na tela: **Dispositivo de Entrada**, **Entrada Virtual** e **Dispositivo de Saída**.
"Todo o áudio do computador" nunca volta para a saída padrão, e o microfone Bluetooth só abre quando o som dele vai para
algum lugar (abri-lo só pelo medidor derruba o fone para o som de chamada).
As listas de aparelho não têm "Padrão do Windows", só "Nenhum" e os aparelhos de verdade (`Mesa.FixarPadrao` converte quem tinha
o padrão salvo). A saída "Alto-falantes" de um microfone USB é a saída de fone dele: não esconda.
**HI-FI Cable** (`Catalogo.HiFi`, `Canal.OuvirHiFi`): leva o som do PC por um cabo separado da voz. "Saída do PC (HI-FI Cable)" no
Monitorar é **uma** captura para todas as saídas que a marcam (fonte `"hifi"` do `Motor`), sem limite de cartões, solta quando ninguém
marca. Ela nunca vai para uma ponta de cabo. Quando a saída padrão (geral ou só a de chamadas) vira o HI-FI Cable, `Mesa.LigarHiFi` marca
toda saída com aparelho de verdade e nada em Monitorar (pelo menos a primeira), uma vez por troca; saída criada depois já nasce marcada. O HI-FI Cable não converte taxas: a captura usa o formato nativo, e
`Catalogo.TaxasDiferentes` avisa no cartão e em Configurações quando as duas pontas não batem (48000 Hz, por exemplo). Ele não conta
como microfone virtual (`Cabos`) e ninguém precisa abrir o ASIO Bridge.
**Travessia do cabo** (`CableBridge.cs`): só quando a saída padrão é a **CABLE Input** (quem escolheu à mão ou vem de versão antiga). O
motor leva o som ao primeiro Dispositivo de Saída com aparelho de verdade e aos que marcaram "Todo o áudio do PC", também com o painel
fechado. Nunca para uma ponta do cabo, e nunca ouvindo a CABLE Output enquanto o próprio Utilo toca no cabo (a voz voltaria ao fone):
nesse caso ouve programa por programa. Com a mesa parada fica só o aviso do Windows de troca da saída padrão registrado (`Vigiar`), sem
linha nem timer. É também a única situação em que o aviso "Voz dobrada" aparece, e só em microfone com o Utilo Sound ligado.
Microfone sempre em modo compartilhado e com o bloco comum de 10 ms: pedir blocos curtos (`IAudioClient3`) muda o ritmo do
aparelho para todos os programas que gravam dele. O Utilo Sound nunca mexe no mudo do microfone nem troca um padrão do Windows por
conta própria: só pelo clique nos botões da gaveta Configurações.
**Vazamento zero no cabo**: `Motor.Calar` fecha as ligações com o cabo na própria linha da interface, no clique que desliga o botão
Utilo Sound, sem esperar a linha de controle; ligação que está fechando (`Elo.Fechando`) nunca é reaproveitada. Depois que o Utilo
para de tocar no cabo, a travessia ainda ouve programa por programa por 600 ms: o fim da voz fica guardado no cabo e voltaria no S1.
**Todo o áudio do PC (WASAPI)** (`Canal.OuvirPc`): a alternativa sem HI-FI Cable (e a única em ARM64). Uma escuta só para todas as
saídas, aberta apenas enquanto alguma estiver marcada, nunca na própria saída padrão (`QuerOPc`), e sem somar o programa que já vem
nela. Com a CABLE Input como padrão, quem leva o som é a travessia, que deixa a voz de fora; com o HI-FI Cable, é a captura dele.
**Gavetas**: Gravador e Configurações herdam de `Gaveta` (`Drawer.cs`) e abrem só por `SoundView.Abrir`, que fecha a outra.
**Padrões do Windows** (`WindowsDefaults.cs`, `AparelhoPadrao` em Shared): cada botão troca os **três** papéis juntos (`eConsole`,
`eMultimedia`, `eCommunications`). Só `Ponta()` escolhe o aparelho: CABLE Output para o microfone, HI-FI Cable Input para a saída.
Sem o HI-FI Cable a saída **não muda** (nunca vai para a CABLE Input): a gaveta explica e oferece a instalação. "Restaurar padrão
anterior" guarda e devolve os seis papéis (três de entrada e três de saída) um por um, nunca um cabo; confere lendo de novo, porque a
interface não é documentada e pode falhar.
**Programa da Entrada Virtual** (`ProgramCatalog.cs`): guardado pelo caminho inteiro (`ProgramaCaminho`), continua escolhido quando fecha.
Quem toca costuma ser um processo ajudante (WebView2, Electron): `Catalogo.Dono` sobe até o programa que a pessoa conhece, e a captura é
sempre do processo de cima com `INCLUDE_TARGET_PROCESS_TREE`. A procura (1,4 s) só roda com um cartão desses em uso.
O texto de uma dica herda fonte e cor do controle dono: monte sempre com `Kit.Dica`/`Kit.Explicar`, que fixam as duas.
**Limitador** de −24 a +20 dB: acima de 0 o som passa de 1,0 em ponto flutuante, então quem converte para inteiro tem de cortar antes
(`Formato.ParaAparelho`), senão a amostra dá a volta. Cabo e Gravador ficam sempre com o teto comum (−0,5 dB).
**Um aparelho por saída** (`Mesa.PorSaida`, `DonoDaSaida`, `SoltarRepetidas`): cada Dispositivo de Saída só vê na lista os aparelhos livres
e o seu. Escolha sempre por `PorSaida`, nunca gravando `AparelhoId` direto. Cartão desligado pelo Modo Simples não prende aparelho: se a S1
escolher o dele, ele vai para "Nenhum". Repetida em configuração antiga fica com o cartão de número menor.
**Modo avançado desligado** (`Mesa.Avancado`, `Mesa.Ativo`): só E1, EV1 e S1 funcionam e aparecem. O Stream Deck Virtual inteiro (aba, EDV1, EDV2…, Favoritos e
Monitorar) só existe no Modo avançado; desligar com a aba dele aberta volta para os Favoritos. Os outros nem entram no plano do `Motor`: sem
aparelho aberto, sem cabo, sem Solo, sem captura do HI-FI ou do PC por causa deles. Nada é apagado, e tudo volta ao ligar (a música fica
pausada). Regra nova que olhe os cartões usa `Mesa.Ativos`, não `De`, a não ser que cuide do que está guardado.
**Listas suspensas** (`DropdownList.cs`): a `Suspensa` curta é transparente e a que rola (mais de 330 px, ou `Comprida`) é opaca, as duas sem sombra e com raio 8.
A lista de programas abre com o último resultado guardado, só é refeita se algo mudou e espera a roda parar; a de
músicas mostra 30 por vez em volta da atual.
**Stream Deck Virtual** (EDV1, EDV2…; `DeckModel.cs`, `DeckCard.cs`, `DeckGrid.cs`, `DeckEditor.cs`, `DeckImages.cs`): para o `Motor` é uma fonte de
arquivo igual à do mini-player, então dial, equalizador, Mono, Solo, Mudo, Utilo Sound, Monitorar e Gravador são os mesmos; nunca abra um caminho de
som à parte. Quem lista "tudo o que faz som" usa `Mesa.TiposDeFonte`/`Mesa.Fontes`. A grade é sempre par, de 2 a 24, e as linhas saem da tabela
`GradeDoDeck.Linhas`; diminuir só esconde, e os 24 botões continuam em `Canal.Botoes`. O clique num lugar **vazio** abre o editor direto; o botão direito só
abre o `MenuDeContexto` (**Editar** e **Limpar botão**) em quem já foi configurado, nunca o editor direto. O `EditorDoBotao` abre **dentro** do lado direito
do cartão, nunca em janela. O clique num botão configurado sem áudio só mostra um recado. Os dials do deck ficam no meio da altura (sem `Embaixo`).
**Arquivos do deck** (`DeckMedia.cs`): áudio e imagem são **copiados** para `%AppData%\Utilo\Sound\StreamDeck\Audio` e `\Images`, com o nome
`<16 letras do SHA-256>_<nome>.ext`; o original nunca é mexido. Na tela vale o nome original (`BotaoDoDeck.AudioNome`, `ImagemNome`), nunca o do disco. Cópia nova
só por `MidiaDoDeck.GuardarAudio`/`GuardarImagem`, seguida de `Chegou`; largar um arquivo, só por `MidiaDoDeck.Soltar`, que confere todos os botões de todos os
decks (escondidos também) e espera o player fechar o arquivo. `Acolher` traz os caminhos de fora na abertura e varre o que sobrou. Arquivo que sumiu continua no
botão, com um sinal de atenção.
**Rascunho do editor** (`DeckEditor.cs`): o editor nunca mexe no botão guardado antes de **Concluir**. `_salvo` é o guardado e `_b` o rascunho, os dois `BotaoDoDeck`
(comparação por valor: desfazer à mão volta a "sem mudança"). Sem mudança só aparece **Sair**; com mudança, **Descartar alterações** e **Concluir**. O Esc só sai sem
mudança. As cópias novas ficam reservadas em `_novos` e, ao sair, `Chegou` + `Soltar` apagam as que nenhum botão usa. Testar toca o arquivo do rascunho por
`SoundView.TocarArquivo` e, ao sair, o player volta ao botão de antes. Painel escondido com rascunho aberto: ele espera a volta.
**Organizar** (lápis no cabeçalho do deck, `SetasDoBotao`): setas que trocam o botão com o vizinho (`GradeDoDeck.Vizinho` diz quem é, ou 0 na borda; vale para as
linhas desiguais de 14 e 22). A troca é só do `Numero` (`Canal.TrocarBotoes`): nenhum arquivo é copiado nem apagado, e o som que toca continua. Com o modo ligado, a
grade de baixo não recebe o mouse.
**Cor do botão** (`PadColor.cs`, `ColorPicker.cs`): `BotaoDoDeck.Cor`, `"#RRGGBB"` ou nulo (padrão). São 16 prontas e o seletor livre (saturação e brilho, matiz, R, G, B e
Hex), dentro do editor. Sem imagem, a letra é a mais legível das duas (`CorDoBotao.Letra`: branca ou `#1A1A1A`, nunca abaixo de 4,1:1); com imagem vale a faixa
escura com letra branca, e a cor aparece atrás das imagens com transparência.
`Motor.Terminou` leva a `Vez` do som: o
fim atrasado do botão anterior não pode parar o novo. A S1 ouve o EDV1 desde a criação, e um deck não conta como "algo marcado" em `Mesa.Vazia`.
**Supressor** (`NoiseSuppressor.cs`): RNNoise 0.2 oficial, no processador (`terceiros/rnnoise`: fonte original, licença BSD e
`construir.sh`, que o `build.sh` chama; a `rnnoise.dll` não vai para o Git e sai no pacote da extensão junto da licença). Ordem do microfone: Mono,
Supressor, Noise Gate, Comp, ganho. O modelo pede 480 quadros a 48000 Hz e atrasa 960: o som original é atrasado igual antes da mistura, senão a
voz fica oca. Outras taxas passam por `Racional`. Em 0 % nada é processado. O modelo nasce na linha de controle (`Fonte.Ajustar`), nunca na de áudio.
**Barra de tarefas** (`TaskbarIdentity.cs`): o Sound tem identidade própria (`Utilo.Sound`), com ícone, nome e comando de reabertura na
janela; o atalho fixado chama `Utilo.exe --open-utilo-sound`, que passa o pedido ao Utilo aberto ou abre o Utilo já na mesa. O ícone
sai do desenho do catálogo (`node tools/icones/extensao.js sound src/Addons/Sound/Assets/utilo-sound.ico`; mudou lá, gere de novo)
e é copiado para `%LocalAppData%\Utilo\assets\utilo-sound.ico`, porque o Explorador só lê arquivo de verdade. Não mande `WM_SETICON`
nem troque o título de uma janela `WS_POPUP` (a acoplada): o WindowChrome do WPF estoura uma conta.

**Utilo Faixas** (`src/Addons/Faixas`): extensão separada do Sound. Usa as peças de tela dele por link no `.csproj` (`Cores`, `SoundKit`, `DropdownList`,
`Drawer`, `SeekBar`, `TaskbarIdentity`), nunca o motor de som, e não precisa de cabo virtual. O Utilo Docs usa as mesmas (e a `NoticeBar` do Faixas): quem
  mexer nelas compila as **nove** extensões (também o Utilo PDF, o Utilo Fotos, o Utilo RGB, o Utilo Synth, o Utilo Gamepad e o Utilo Record).
- **Janela** (`UtiloFaixasWindow`): sempre centralizada acima da barra, 66 % da largura e 75 % da altura da área de trabalho, sem redimensionar. Mica e cantos
  de 8 px (`Tokens.CantosGrandes`), como no Utilo Sound: o Kevin pediu, com a sombra de janela que vem junto. Escondida, pausa a música; a separação em andamento continua.
- **Áudio** (`FaixasMixer`, `FaixasAudioEngine`): 48000 Hz estéreo. Nada de memória nova, disco ou WPF na linha do áudio. A última faixa é sempre o original
  menos as outras, então a soma das faixas devolve a música. Volume por faixa de 0 a 300% (`VolumeSlider`: o 100% fica no meio da barra); a soma passa sempre
  pelo `Limitador`, tocando e exportando.
- **Motor** (`Motor/`, `WorkerProcess`): a separação roda no `Utilo.Faixas.Motor.exe`, nunca no processo do Utilo. Motivo: o Utilo se reabre sozinho quando passa de
  3 GB, e uma falha nativa do driver derrubaria tudo. O ONNX Runtime só é referenciado no projeto do motor. Fala por linhas na saída (`P`, `E`, `L`, `R`, `F`); a
  entrada fechada encerra o processo. Morreu sem dizer `F`: no Automático recomeça no processador; nos outros, aviso com "Tentar novamente (modo CPU)".
- **Recorte do modelo** (`Motor/ModelCut.cs`): os HT-Demucs em ONNX trazem a transformada de volta desenrolada, com mais de 3 GB de tabelas (era o `8007000E` da
  DirectML e a memória que reabria o Utilo). O recorte tira essa parte na memória e o `Separator.cs` faz as transformadas. Os nomes dos três tensores são
  destes arquivos: trocou o modelo, confira de novo contra o original.
- **Onde roda** (`Preferencias.Motor`): `auto` (a placa e, se falhar, o processador), `gpu` (só a placa, com aviso se falhar) e `cpu`. 2 faixas tenta a placa com e sem
  fusão de operações. O registro diz placa, memória dela, tamanho do pedaço, quem rodou e o motivo de cada troca.
- **HT-Demucs nunca com a fusão da DirectML** (`Separador`, `funde: false`, que é `ep.dml.disable_graph_fusion`): com ela a placa responde **sem erro** e devolve ruído de até
  100000 no lugar de som de até 1 (RTX 3050, ORT 1.24.4; nível de otimização e metacomandos não mudam nada). Sem ela bate com o processador (erro 0,0001), no mesmo tempo. "Rodou na
  placa" não prova nada: confira os números contra o processador. Por isso `Demucs.Bate` confere, a cada pedaço, se a soma das faixas é a música, antes de gravar.
- **Versão do cache** (`StemSeparationService.Versao`), por modo: mudou o som de um modo, suba a dele. As pastas da versão antiga são apagadas na separação seguinte.
- **Edição não destrutiva**: corte e deslocamento só existem em `FaixasModel`; os arquivos das faixas nunca mudam. Exportar uma faixa leva a faixa inteira, no
  volume dela; exportar a mixagem leva o que se ouve (sem a repetição A-B).
- **Avanço das setas**: só 1, 10, 100 ou 1000 ms (`Preferencias.Passos`). A posição é contada em amostras, nunca em segundos arredondados.
- **Modelos** (`ModelDownloadService`): nunca no pacote, no instalador ou no Git. Baixam no pedido, com SHA-256 conferido, para `%LocalAppData%\Utilo\Faixas\Modelos`;
  o cache das separações fica ao lado, em `Cache`. São três: 2, 4 e 6 faixas (`Modos`). Só uma separação por vez (`StemSeparationService`).
- **Pacotes**: NAudio e NVorbis na mesma versão do Sound (as duas vivem no mesmo processo). O alvo `PacoteEnxuto` tira a DirectML de depuração e põe as licenças;
  trocou a versão de um pacote, troque o caminho lá e o `LICENCAS.txt`.
- **Barra de tarefas**: identidade `Utilo.Faixas`, `--open-utilo-faixas` (tabela `Fixaveis` do `App.xaml.cs`), ícone de
  `node tools/icones/extensao.js faixas src/Addons/Faixas/Assets/utilo-faixas.ico`.

**Utilo Docs** (`src/Addons/UtiloDocs`, `Utilo.Docs.dll`): resgata documentos fotografados ou escaneados (alinhar, limpar, OCR, assinar, exportar). É separado do
Utilo Foto e do futuro Utilo PDF: nada de edição de imagem em geral nem de formulários de PDF aqui. Tudo roda no PC: sem internet, Python ou administrador.
- **Janela** (`UtiloDocsWindow`): 76 % da largura e 75 % da altura da área de trabalho, centralizada em cima da barra, sem redimensionar, Mica e cantos de 8 px como no Sound.
  Usa por link as peças do Sound (`Cores`, `SoundKit`, `DropdownList`, `Drawer`, `SeekBar`, `Tutorial`, `TaskbarIdentity`) e a `NoticeBar` do Faixas. Todas as margens são 8.
- **Hover em C#:** `Hover.Fundo` recebe um `Brush` e só vale em `Border` comum. Numa `HoverBorder` ele estoura (ela já se anima sozinha).
- **Página** (`DocumentPageModel`): a foto nunca muda. Cantos, giro, filtro, luz, selos e texto são só valores; `DocumentPipeline` refaz o resultado pequeno para a tela e o
  `ExportService` refaz da foto inteira, uma página por vez. Escondida, a janela solta as imagens e guarda os modelos; OCR e exportação em andamento terminam.
- **Remover arquivo** (`UtiloDocsView.RemoverArquivo`): solta o arquivo da página à vista e volta à tela de abrir; a janela nunca fecha. Com vários arquivos, pergunta se é só ele ou todos. Só avisa que
  algo se perde se `Pagina.PorExportar` for verdadeiro: o estado de agora (`Retrato`) comparado com o de quando a página abriu ou foi exportada. As bordas achadas sozinhas não contam. Não há botão
  "Abrir pasta" (o Kevin tirou); uma pasta arrastada para a janela continua abrindo.
- **Ordem:** abrir (`DocumentLoader`, com EXIF, PDF por `Windows.Data.Pdf` e HEIC só com o codec do Windows), endireitar (`PerspectiveService`), limpar (`EnhanceService`), ler, assinar. O OCR
  é sempre da página já endireitada, com os riscos das tabelas apagados antes.
- **OCR** (`IOcrProvider`, `WindowsOcrService`): pt-BR, depois qualquer português, depois inglês com a faixa que ensina a instalar o idioma. Nunca instala nada.
- **Tabelas** (`TableDetectionService`): primeiro pelos riscos, depois pelo alinhamento das palavras. Letra grossa também vira traço comprido: um risco vale pelo comprimento coberto,
  nunca pela soma dos pedaços (criava linhas vazias na planilha).
- **Assinaturas** (`SignatureService`): só desenhadas, digitadas ou importadas, nunca inventadas. As guardadas ficam em `%AppData%\Utilo\UtiloDocs\signatures\<id>.sig`, cifradas com DPAPI
  (`CurrentUser`) e gravadas com `.tmp` e troca. As outras só existem na memória. O aviso de que não substitui o certificado digital não sai da tela.
- **Exportar** (`ExportService`, `PdfWriter`, `WordWriter`, `SheetWriter`): sempre num `.tmp` que só toma o lugar do arquivo no fim; nunca por cima de um original aberto. O texto do PDF é
  invisível, por cima da imagem.
- **DLL nativa** (`Nativas`, em `NativeLibraries.cs`): o OpenCvSharp só procura a `OpenCvSharpExtern.dll` na pasta do Utilo e no System32, e a extensão mora em outra. `Nativas.Preparar`
  aponta para a pasta da extensão. Extensão nova com DLL nativa: teste carregada por `Assembly.LoadFrom` de outra pasta, como o Utilo faz, nunca só com tudo ao lado do `.exe`.
- **Pacotes:** `OpenCvSharp4` e `OpenCvSharp4.runtime.win.slim` (a `OpenCvSharpExtern.dll` tem 56 MB, 14 no pacote) e `DocumentFormat.OpenXml`. Licenças em `LICENCAS.txt`. No Windows N, o
  OpenCV precisa do Pacote de Recursos de Mídia.
- **Barra de tarefas:** identidade `Utilo.Docs`, `--open-utilo-docs` (tabela `Fixaveis` do `App.xaml.cs`), ícone `src/Addons/UtiloDocs/Assets/utilo-docs.ico`, copiado para
  `%LocalAppData%\Utilo\assets\utilo-docs.ico`.

**Utilo PDF** (`src/Addons/UtiloPDF`, `Utilo.PDF.dll`): desenha, anota, tarja, monta formulários, organiza páginas e exporta PDF. É separado do Utilo Docs (sem OCR e sem endireitar
foto aqui) e do Utilo Foto. Tudo no PC: sem internet, Python ou administrador. Usa por link as peças do Sound, a `NoticeBar` do Faixas e a `InspectorDrawer`/`SignatureDialog` do Docs.
- **Janela** (`UtiloPdfWindow`): 76 % da largura e a altura toda da área de trabalho menos o vão da `PanelWindow` em cima e embaixo, centralizada, sem redimensionar e sem Maximizar. Cantos de 8 px sem sombra
  (veja "Sombra zero"). Três colunas (documento e páginas | página | opções e gavetas) com 8 px na borda e entre os cartões. À direita do cabeçalho só Fixar, Soltar, Minimizar e Fechar; Tutorial e a engrenagem ficam à esquerda.
- **Estado** (`PdfModels.cs`): `Estado`, `Folha` e `Item` são registros que nunca mudam. Desfazer, refazer e os rascunhos guardam referências; os bytes dos PDFs ficam uma vez só na `PdfDocumentSession`.
  "Sujo" é o atual ser outro objeto que o salvo. Posições em frações da página (0 a 1) e medidas em pontos; "px" nas Configurações é só como a tela mostra.
- **Régua da folha** (`Folha.Regua`): um escaneado pode dizer que tem um metro de largura. Fora da faixa do A5 ao A3, o lado menor da página conta como o de um A4: é a régua da tela, das letras e das medidas
  (`W`, `H`). O arquivo sai do tamanho que veio: o `PdfExportService` e o `PdfFormFieldService` multiplicam por ela (letra e borda dos campos também).
- **Repetidos** (`PdfCompressionService.Juntar`): roda em todo salvamento, também sem compressão. O mesmo PDF aberto duas vezes não leva as imagens em dobro.
- **Desfazer** (`EditHistory.cs`): cada passo sabe em que pedaços mexeu (objeto, lugar na pilha, página, ordem, nome). Com um objeto escolhido desfaz só o dele; com uma página marcada, só o dela; sem nada, tudo.
  Criar conta como mudança do objeto. Mexer em outra coisa solta a escolha. Toda mudança nova passa por `Fazer` com o `dono`.
- **Olho e barra azul** (`PagesPanel`): `FolhaId` é a página à vista (olho) e `Marcada` a escolhida com um clique (barra azul); nenhuma nasce marcada. O clique de novo solta. Quem pediu uma página fica nela até
  rolar (`_pedida`): era a página maior vizinha que roubava a escolha.
- **Camadas** (`LayersPanel.cs`): a pilha de verdade da página, a de cima primeiro. Campo de formulário fica sempre por cima dos desenhos (`Folha.Faixa`), como em todo leitor de PDF.
  Cada linha traz o objeto em miniatura (`LayerPreview`): cor, borda, forma e letra de verdade, pelo mesmo `Desenho`, refeita quando algo que se vê muda. Nunca um ícone genérico por tipo.
- **Hover pelo contorno** nos títulos das gavetas e nas linhas de Camadas: só a borda clareia (`Bordas.Cartao` para `Bordas.Destaque`, `HoverBorder` com `AnimaBorda="True"`). Fundo de hover ali riscava a borda. O
  fundo mais claro e a barra azul são só da camada escolhida (estilo `LinhaDeCamada`).
- **Tudo o que rola** passa por `Rolavel.De` (`ScrollPage.cs`): 8 px dos quatro lados **por dentro** da rolagem e recorte arredondado também em cima (`RecorteArredondado.EmCima`). O cabeçalho de cima da
  rolagem não tem margem de baixo: os 8 px já estão dentro.
- **Ações do documento:** desfazer e refazer quadrados (só ícone) e Salvar no resto; embaixo, **Remover arquivo** na largura toda; com mudanças, Descartar alterações entra numa terceira linha. Não há botão Sair. Refazer é
  Ctrl+Y e Ctrl+Shift+Z. Com o foco numa caixa das opções que não tem nada a voltar, os dois valem para o documento.
- **Remover arquivo** (`UtiloPdfView.Remover`): sempre à vista e no mesmo lugar, apagado sem documento. Solta o documento e volta à tela de abrir, com a janela aberta. **Sempre pergunta**, com ou sem mudanças
  (`InnerDialog.Cuidado`: o foco e o Enter começam no Cancelar). Pergunta nova em que o sim perde trabalho usa a mesma.
- **Rascunhos vazio**: desenho de 96 px e a frase embaixo, os dois no meio da área (`DocumentPanel.Nenhum`).
- **Largura e Altura** (e todo par de medidas): duas colunas iguais com 8 px no meio, da mesma ponta à outra que as listas do cartão, com a unidade dentro da caixa, à direita.
- **Rotação da imagem de fundo** (`Fundo.Giro`): de -360° a 360°, zero no meio, positivo no sentido do relógio. O tamanho é refeito com a imagem já girada (`PdfWatermarkService.Lugar`): "Ajustar sem cortar" nunca
  corta e "Preencher" nunca deixa canto vazio. O `Fundo.Angulo` é só do texto e gira para o outro lado.
- **Cadeado** (`Item.Preso`): não arrasta, não estica, não sai com Delete; continua clicável e com cor e texto editáveis. O botão fica no cartão de ações do objeto, na ponta direita, para todos os tipos.
- **Shift**: sem ele, esticar é livre; com ele, proporcional (quadrado em caixa, opção e círculo). No texto, sem Shift muda a largura e com Shift a letra.
- **Arrastar no vazio** (ou num objeto travado) anda pela página; Espaço e botão do meio também.
- **Divisor da direita** (`SplitColumn`): mínimo de 128 px de cada lado, proporção guardada. A coluna da esquerda é fixa.
- **Botão de ação** não imprime (`/F` sem o bit de valor 4), a não ser com "Aparece ao imprimir" ligado. Nada dele vai para o conteúdo da página.
- **Ida e volta dos campos** (`PdfFormReader.cs`): um PDF salvo aqui e aberto de novo devolve os campos como objetos (chave própria `/UtiloPDF` no campo; os das primeiras versões são reconhecidos pela
  aparência) e os tira do original. Sem isso, o campo antigo ficava embaixo do novo: o de baixo continuava imprimindo e a letra saía dobrada. Salvar duas vezes dá o mesmo arquivo na tela, sem campo repetido.
- **Listas no Chrome**: a letra nunca passa da caixa (`Desenho.Corpo`, a mesma na tela e no arquivo) e as linhas usam a medida do leitor (1,117 do corpo), para nada andar ao clicar. Página gigante sai no
  tamanho normal com `/UserUnit`: a setinha e a barra do leitor têm 13 pontos fixos e sumiam nela. O leitor do Chrome só abre o dropdown pela setinha.
- **Um desenho só** (`Desenho.De`, em `ItemDrawing.cs`): a tela, as miniaturas, a prévia e o arquivo saem dos mesmos pedaços. Ferramenta nova entra ali, nunca em dois lugares.
- **Tarja** (`PdfRedactionService`): a página tarjada vira imagem a 250 dpi com a barra queimada, e a original dela não é copiada para o arquivo. Nunca troque por um retângulo por cima. Mexeu aqui, confira
  com o PdfPig e no arquivo aberto que o texto não existe mais. As outras páginas continuam vetoriais.
- **Setas trocam, arrastar desloca** (`Estado.TrocarLugar` e `Estado.Mover`): são duas contas diferentes, de propósito.
- **pdfium**: um documento por vez na linha dela (`lock (Pdfium.Vez)`); a `pdfium.dll` é achada na pasta da extensão. Escondida, a janela devolve a memória com `SoltarNativos`.
- **PDFsharp travado na `[6.2.4]`**, a última MIT: da 6.5 em diante a licença é AGPL. Nunca subir. Cifra AES de 256 bits (PDF 2.0, revisão 6).
- **Fontes**: só as 14 padrão do PDF, sem embutir nada (`Base14`). O raio dos cantos é sempre em pontos, limitado à metade do lado menor; esticar não o distorce.
- **Guardado em** `%AppData%\Utilo\UtiloPDF`: `config.json`, `presets.json`, `signatures\*.sig` e `drafts\*.utilodraft` (os dois últimos com DPAPI, `CurrentUser`). Senha de PDF nunca vai para o disco. Os
  rascunhos somem ao salvar, descartar ou remover o documento.
- **Barra de tarefas:** identidade `Utilo.PDF`, `--open-utilo-pdf` (tabela `Fixaveis` do `App.xaml.cs`), ícone de `node tools/icones/extensao.js pdf src/Addons/UtiloPDF/Assets/utilo-pdf.ico`.

**Utilo Fotos** (`src/Addons/UtiloFotos`, `Utilo.Fotos.dll`): edita fotos em camadas, sem mexer no original. Tudo no PC: sem internet (menos o download dos módulos de IA), Python ou administrador. Usa por link as
peças do Sound, a `NoticeBar` do Faixas, a `InspectorDrawer` do Docs e a `InlineName`/`ScrollPage` do PDF. A camada chama-se **Moldura** na tela. Não há lista de arquivos nem edição em lote.
- **Janela** (`UtiloFotosWindow`): 76 % da largura e 96 % da altura da área de trabalho, centralizada, metade da sobra em cima e metade embaixo (`PanelWindow.Vao`), sem redimensionar e sem Maximizar. Cantos de 8 px
  sem sombra e `MicaProprio`, como no Utilo PDF. Colunas fixas de 272 e 312; divisor só na da direita (mínimo de 128 px de cada lado).
- **Motor** (arquivos da raiz, sem WPF: rodam num projeto de teste comum): `Composicao` e `Camada` são registros que nunca mudam (`PhotoModels`), então versão e desfazer guardam referências, nunca imagens. `Compositor`
  desenha por faixas em ponto flutuante; a tela usa os níveis reduzidos de cada foto (`Imagem.Niveis`) e a exportação refaz do original. As contas são as mesmas nos dois casos. SkiaSharp só abre, grava e escreve texto.
- **Fotos abertas** (`ImageStore`): cópia crua em `%LocalAppData%\Utilo\Fotos\Sessoes`, com teto de memória. O arquivo da pessoa nunca é regravado sem pergunta. Sessão que sobrou de uma queda é apagada na abertura.
- **Desfazer** (`EditHistory`): com uma Moldura escolhida desfaz só o dela; sem nada escolhido, o do projeto. Mudança passa por `Mudar`/`Reformar` (dono é a camada) ou `Historico.Fazer`/`Trocar` (projeto). A mesma chave em
  sequência é um passo só, e `Regua.Largou` fecha o passo.
- **Tela segue a foto** (`Reformar`): recortar ou virar a foto que cobre o projeto inteiro recorta e vira o projeto, em pixels inteiros. Moldura menor não mexe nele.
- **Censura** (`CensorMap`): tarja, desfoque e pixelar entram antes de qualquer conta de vizinhança (nitidez, clareza, redução). Dois originais que só diferem embaixo dela dão o mesmo arquivo; mexeu na ordem, confira isso.
- **Shift**: sem ele, esticar é livre; com ele, proporcional. Cadeado: não move, não gira, não estica e não é excluída. O ícone é sempre o último à direita e nunca vai no título das Opções.
- **IA** (`IA/`, `Motor/`): roda no `Utilo.Fotos.Motor.exe`, um processo por trabalho; ele acaba e a memória volta. Fala por linhas, como o motor do Faixas, e usa a `OnnxNative.cs` dele. DirectML sempre com
  `ep.dml.disable_graph_fusion` e cada resultado conferido (`Rede.Rodar`); recusou ou devolveu ruído, o Automático passa para o processador e a tela diz. Módulos em `ModelDownloadService`: endereço de versão fixa,
  tamanho e SHA-256 (só MIT, Apache ou BSD), em `%LocalAppData%\Utilo\Fotos\Modelos`; nunca no pacote, no instalador ou no Git. Trocou o modelo: confira nomes, faixa de entrada e de saída (a LaMa devolve de 0 a 255).
- **Fundo** (`Trabalhos.Recortar`, `BackgroundEdge.cs`): BiRefNet Lite no modo Preciso (1024 px, mais uma segunda passada só em volta da pessoa) e IS-Net no Leve; a beirada é refeita na resolução da foto. O mapa
  é um só por foto e modo, e serve aos três usos (`UsoDoFundo`: desfocar, remover, trocar); intensidade e borda são só números da `Camada`. A cor do fundo antigo sai do cabelo na hora de desenhar (`Franja`), e
  o desfoque pesa cada pixel pelo mapa, senão a pessoa vaza para o fundo e vira halo. Trocar o fundo cria uma Moldura de verdade embaixo (`Camada.FundoDe`), que acompanha a foto (`Composicao.Seguir`).
- **Placa de vídeo** (`IA/Aparelho.cs`): a mesma pergunta decide o aviso da gaveta e das Configurações e o modo que nasce escolhido. No processador o modelo de 16 bits é convertido para 32 na memória
  (`FloatModel`) e só roda com 7,5 GB livres; sem isso, passa para o Leve e a tela diz.
- **Apagador** (`Trabalhos.Apagar`): LaMa de 32 bits em janelas em volta do que foi pintado, sempre na resolução da foto. A DirectML recusa as contas de matriz
  em 5 dimensões dela (`80070057`): o `LamaModel` as refaz em 4 na memória, com o mesmo resultado (diferença de no máximo 1 em 255). Módulo trocado por um melhor: o antigo continua valendo até o novo chegar (`Velhos`).
- **Escolha** (`Vizinha`): excluir escolhe a Moldura vizinha; "Opções — Projeto" só no clique no vazio. A primeira foto de um projeto vazio faz a tela do tamanho dela, em (0,0).
- **Recorte** (`CropDrawer.cs`, `Proporcao`): preso numa proporção, os dois lados são múltiplos exatos dela em pixels inteiros (`EmPixels`), e a pílula na foto mostra o que vai sair.
- **Censura na tela:** enquanto o traço é feito ele fica tingido de azul (`Cobertura`) e some ao soltar; "Mostrar área censurada" mantém. Só na tela, nunca no arquivo.
- **Prévias das máscaras** (`MaskPreviews.cs`): 2 s com o mouse parado; a cena é desenhada em vetores e só existe com o cartão aberto. Sair, clicar, rolar ou esconder fecha na hora.
- **RAW e HEIC** (`WindowsCodecs`): só com o codec do Windows; sem ele, a mensagem diz qual instalar.
- **Exportar** (`PhotoExportService`): imagem única ou um arquivo por Moldura (`01_Nome.png`, a de cima primeiro, sem passar por cima de nada), sempre por `.tmp`. A foto separada sai na
  resolução dela, não na do projeto; PNG sem perda e JPG em 95 de fábrica. EXIF e GPS são duas escolhas, e o GPS começa desligado.
- **Barra de tarefas:** identidade `Utilo.Fotos`, `--open-utilo-fotos` (tabela `Fixaveis` do `App.xaml.cs`), ícone de `node tools/icones/extensao.js fotos src/Addons/UtiloFotos/Assets/utilo-fotos.ico`.

**Utilo RGB** (`src/Addons/UtiloRGB`, `Utilo.RGB.dll`, id `rgb`): as luzes do PC pelo OpenRGB. Nunca fale direto com driver, SMBus ou USB: tudo passa pelo servidor dele, em `localhost:6742`. O OpenRGB é GPL e fica
fora do Utilo: o `OpenRgbClient` foi escrito a partir do protocolo, nenhum código dele entra aqui, e nem ele nem o PawnIO vão no pacote.
- **Botão Instalar** (`OpenRgbInstaller`): baixa a versão oficial fixa do OpenRGB, o PawnIO (só se faltar) e o Visual C++ da Microsoft (só se faltar; o `.msi` não o traz). Baixa e confere **tudo antes** de rodar o
  primeiro: SHA-256 fixo ou assinatura da Microsoft (`PacoteBaixado`, em Shared, o mesmo do `CaboVirtual`), com o arquivo travado. Só no clique, um pedido do Windows por programa. Sem o PawnIO as outras luzes
  funcionam. Subiu a versão do OpenRGB: troque endereço, espelho e SHA-256 juntos e confira os nomes dos recursos do `.msi`.
- **Memória RAM sem pedir de novo** (`src/Utilo/OpenRgbAdmin.cs`): só um programa de administrador fala com ela. "Ativar memória RAM" cria, com **um** pedido do Windows, uma tarefa do Agendador com privilégio alto
  (`HighestAvailable`) que abre o OpenRGB e mais nada; depois o Utilo comum só manda a tarefa rodar (`OpenRgbApp.AbrirQuieto`), ao abrir com uma luz em uso ou com a janela. **O Utilo nunca roda elevado.** A tarefa
  não pode servir de atalho para outro programa virar administrador: só aceita o `OpenRGB.exe` de Arquivos de Programas, usa as configurações de `C:\Program Files\Utilo\OpenRGB` (`--config`, porque ele carrega
  plugins dessa pasta) e a conta não consegue mudá-la. Mudou a tarefa: suba `Versao`. O desinstalador apaga as duas coisas. A extensão pede por `Utilo.OpenRgbAdmin` (AppDomain); sem ele (Utilo antigo), vale o jeito de antes.
- **O OpenRGB acha as peças aos poucos**, e a memória pode vir por último: o motor escuta por mais 45 s depois de ele abrir (`VemMaisPecas`), para nenhuma ficar sem a luz em uso.
- **A memória que falta ao ligar o PC** (`RgbEffectEngine.BuscarRam`): mesmo como serviço do Windows (já administrador), o OpenRGB pode procurar antes de o barramento da memória responder, e não tenta de novo.
  O motor pede outra procura sozinho aos 4, 8, 15 e 30 s, só onde a memória já apareceu (`Preferencias.ViuRam`) e com o OpenRGB alcançando a memória; onde ela nunca apareceu, uma vez só na vida, porque cada
  procura apaga as luzes por um instante. Achou: a luz em uso é mandada de novo, sem gravar na peça.
- **Janela** (`UtiloRgbWindow`): a do Utilo Faixas (66 % por 75 %, Mica, sem redimensionar). **Uma** barra só em cima: engrenagem e Tutorial | ícone e nome no centro da janela | Fixar, Soltar, Minimizar e Fechar, com 2 px entre eles. Sem
  Maximizar e sem Modo avançado. A escala do conteúdo é a de `UtiloRgbView.Ajustar` (mínimo de 1060 x 690).
- **Início** (`HomePage`, `PresetCard`): os dez cartões fecham a grade em quatro linhas (2, 3, 3 e 2), largos e baixos, com 8 px entre eles. Clicar aplica; o contorno azul e "Em uso" dizem qual está nas luzes. O texto
  fica sobre um escurecido embaixo, igual nos dois temas, porque a cena é sempre escura.
- **Editar módulo** (o lápis do cartão, `UtiloRgbView.Editar`): leva o efeito inteiro para o Personalizado e abre a página dele. Nunca cria perfil nem mexe nas luzes; se havia um trabalho lá, o recado tem Desfazer. O lápis é
  **irmão** da área clicável, nunca filho (veja "Antibugs"). Um efeito do Início ganha cartão no Modo Simples enquanto estiver à vista (`SimplePanel.Trazido`).
- **Cenas dos efeitos** (`PresetScenes`, com as peças de `SceneKit`): desenhadas em vetores no tamanho em que aparecem, nunca numa imagem pequena esticada. Efeito novo ganha a cena dele. Quem anima é a `LivePreview`, no compasso do
  `RelogioDasCenas`: ele só existe com uma cena à vista e para com a janela minimizada ou escondida e com o Tutorial por cima.
- **Barra lateral** (`RgbSidebarControl`): só ícones, nunca abre nem rola; a altura de cada item é calculada já contando os 6 perfis (`Preferencias.MaximoDePerfis`). O ponto azul diz de onde veio a luz em uso.
- **Motor** (`RgbEffectEngine`): uma linha só, que existe enquanto há o que fazer (janela aberta, luz para aplicar ou efeito andando) e depois solta a conexão. 40 quadros por segundo no USB, uns 16 no barramento lento
  (memória e placa de vídeo), nada criado por quadro. Quadro igual ao anterior não vai. Prévia da tela e luz de verdade usam a mesma conta (`Tocador`), os mesmos lugares (`Lugares`) e o mesmo relógio (`Agora`).
- **Quem anima:** o efeito da própria peça vale quando ela inteira tem uma luz só (os modos do OpenRGB são por aparelho, não por zona); dividida, cada zona é pintada quadro a quadro com o efeito parecido.
- **Memória da peça:** só o clique em Aplicar grava nela (`Aceita.SalvaPedindo`), 300 ms depois de trocar o modo: o servidor grava na hora e troca numa linha à parte, e sem a espera guardava a luz de antes.
- **Peças** (`PcMap`): o que tem nome de conector (D_LED, LED_C, JRGB, ARGB…) é saída; o resto da placa é luz dela. Placa só com saídas (a B550M AORUS ELITE do Kevin) mostra todas elas em Placa-mãe. O número de LEDs de
  uma saída de 5 V é a pessoa quem diz, guardado por aparelho e zona. Sem resposta ainda, vale 16 (`Preferencias.LedsDeInicio`), sempre com o aviso na tela; o 0 que a pessoa escreveu continua 0.
- **Ajuda da caixa de LEDs** (`LedCountHelp`, `LedCountDemo`): a explicação, em tópicos alinhados à esquerda e com o botão no centro, abre embaixo da caixa com o mouse ou o foco, e "Ver exemplo" mostra a demonstração em vetores (número menor, certo e maior), que só anima à vista.
- **Janelas por dentro** (`FloatingCard`): véu, X, Esc e clique fora. Pergunta ou exemplo novo desta extensão herda dela.
- **Cor do botão do perfil** (`ProfileColors`): sai das cores que o perfil manda para as peças (uma cor, degradê de até cinco, arco-íris no modo sem cor), com a letra que se lê melhor. Nunca uma cor sorteada.
- **Personalizado e perfis** (`RgbProfileStorage`): o Personalizado só volta ao começo ao ser salvo num perfil (`SaveProfileDialog`; vazio ou sem nome vira "Perfil N"; Cancelar e Esc não mexem em nada). No perfil, o que muda fica em `Rascunho` até "Salvar no perfil". Os nomes de `Movimento` estão no disco: não renomeie.
- **Início com o Windows:** a extensão pede ao Utilo por `Utilo.InicioComWindows` (`App.xaml.cs`), nunca mexe no registro. **Não** entra em `Dormentes`: a luz em uso volta sozinha.
- **Teste sem peças:** o OpenRGB compilado com o `DebugController` descrevendo a placa e as memórias.
- **Barra de tarefas:** identidade `Utilo.RGB`, `--open-utilo-rgb` (tabela `Fixaveis` do `App.xaml.cs`), ícone de `node tools/icones/extensao.js rgb src/Addons/UtiloRGB/Assets/utilo-rgb.ico`.
- **Ícone:** uma ventoinha de três luzes. Com o mouse em cima ela gira e as pás passam pelas três cores (`VentoinhaNoIcone`, no Utilo); ao sair, freia até o desenho parado. Conta com a ordem das camadas do catálogo: pás em 2, 3 e 4.

**Utilo Record** (`src/Addons/UtiloRecord`, `Utilo.Record.dll`, id `record`): grava a tela, uma janela ou uma região, com webcam, som do PC e microfone. Usa por link as peças do Sound, a `NoticeBar` do Faixas e a
`InspectorDrawer` do Docs. Tudo no PC: sem internet (menos o x264, no clique) e sem administrador.
- **Janela** (`UtiloRecordWindow`): 63 % da largura e 78,75 % da altura da área de trabalho (a do Utilo Sound mais 5 % em cada lado, porque o Kevin pediu), Mica, sem redimensionar. Barra de cima: **engrenagem primeiro** e Modo
  avançado | nome | **Tutorial, Fixar, Soltar, Minimizar e Fechar**, com 2 px entre eles (o Kevin quis o Tutorial à direita, colado no Fixar; só aqui). Corpo em **65 e 35, nunca 70 e 30** (`UtiloRecordView`). À esquerda, o `Palco` (veja abaixo), com a prévia, as cenas e a barra com o
  tempo, Pausar, Parar e Foto no meio exato. À direita, o painel e, no Modo avançado, a **barra vertical de ícones** na beirada (`PainelDeControle`, `BotaoDoTrilho`), com o nome da aba na dica e o mesmo ícone ao lado do título. Nunca abas na
  horizontal. Trocar de aba desliza sempre da direita para a esquerda: `Folhas.Trocar` mede a página fora da vista e só depois anda. Medida já em movimento, ela parecia trocar num salto.
- **Os dois modos** (`Palco`, em `Stage.cs`; `CartaoDasCenas`, em `ScenesBar.cs`): no simples, só as três cenas prontas numa barra em cima da prévia, sem Editar, Nova cena nem cena da pessoa. No Modo avançado a prévia sobe
  para o alto e o cartão Cenas desce e ocupa o resto da altura, numa animação só (320 ms). Durante ela não se pede ao motor outra medida de prévia (`Palco.Andando`). `Cenas.Modo` troca uma cena da pessoa pela pronta
  parecida ao desligar, e devolve ao ligar; gravando, não troca, e a webcam nunca acende por causa disso.
- **Cartão Cenas** (`PainelDeCenas`, em `ScenesPanel.cs`): Pílulas (todas da largura do nome mais comprido), Grade e Lista (`Ajustes.VistaDasCenas`); nada passa da borda, o que não cabe desce.
  No cabeçalho só ícones, com o nome e o que fazem na dica: vistas, Editar (lápis), Definir atalhos (teclado, abre a aba Saída já nos atalhos) e Nova cena (+). As ações são irmãs da área
  clicável, nunca um botão dentro de outro. Arrastar para ordenar só em Editar. Clicar numa cena abre a aba Cenas. Excluir sempre pergunta (`QuestionDialog`): cena da pessoa acaba; uma das prontas só fica `Escondida` no
  Modo avançado, e volta em "Restaurar prontas". A última à vista não sai.
- **Nada pesado no clique:** as páginas do Modo avançado são montadas um cartão por vez com a interface parada (`Adiantar`, `Pagina.Montar`) e ficam guardadas em `Folhas`; montadas no clique, prendiam o mouse por 300 ms. A
  lista de janelas abre do que já foi lido (`Janelas.Ultimas`) e se atualiza por fora.
- **Clique numa cena** (`PainelDeCenas`): o cartão prende o mouse ao apertar, para o arraste, e com o mouse preso `IsMouseOver` dos itens é **sempre falso**. Se o clique valeu, diz a posição do ponteiro
  (`GetPosition` dentro do item), nunca `IsMouseOver`. Mexeu aqui: confira com um mouse de verdade nas três vistas; chamar o método direto não prova nada.
- **Prévia** (`PreviewSurface.cs`, `Motor/Preview.cs`): nunca passa pela linha da interface. O motor desenha no **tamanho exato em pixels** da área (`Superficie`, até 4K), numa redução só e nítida (`PsEixo`), em 4
  texturas divididas entre os processos; uma linha própria as abre (D3D9Ex, `D3DImage`, `HostVisual`) e mostra no ritmo do monitor. A placa recusou: a mesma linha usa a memória dividida (`PelaMemoria`). O motor desenha quando a
  captura avisa (`Tela.Nova`) e pede ao Windows para não ser posto na economia de energia (`SemEconomia`). Escondida, a janela solta tudo. "Uso agora", nas Configurações, mostra por onde ela vem, quantas por segundo e o atraso.
  O `RenderTargetBitmap` não enxerga essa superfície: foto da janela em teste precisa pôr a imagem no `_fundo` da `Previa`.
- **Cenas** (`Cena`, `Origem`, `Area`, no `Contract.cs`): cada uma guarda a fonte (tela, janela ou região), o lugar da tela e o da webcam, o fundo, os **efeitos** (cursor, clique e zoom), a transição de entrada e o atalho global (`cena:<id>`). No modo simples os efeitos mudam nas três prontas juntas (`Cenas.Efeito`). As três prontas
  mudam de fonte juntas em "O que gravar"; na aba Cenas, só a escolhida. Com fontes diferentes, ou a tela menor que a imagem, o vídeo sai do tamanho do monitor (`QuadroLivre`). `Versao` 4 lê os arquivos da 1, da 2 e da 3 (`Migrar`, `MigrarEfeitos`, `MigrarPonto`).
  "Cena anterior" e "Próxima cena" seguem a ordem da tela (`Ajustes.AVista`).
- **A webcam não fecha ao trocar de cena:** enquanto o interruptor está ligado e alguma cena a usa, a captura fica aberta (`Compositor`). Reabrir demora segundos e falha com o aparelho ainda ocupado. Só o interruptor liga e
  desliga (`Pecas.Chave`), nunca o clique no nome.
- **Enquadrar** (`CamZoom`, `CamX`, `CamY`): dois cliques na webcam, o menu dela ou o botão. As máscaras saem de `Formas.Todas`; as orgânicas têm a mesma conta em `Formas.Raio` (miniatura) e em `Forma`, no `Shaders.cs`: mudou
  uma, mude a outra. O lugar da webcam tem sempre a proporção da máscara (`Cena.LugarDaCam`).
- **Resolução** (`Plano.Medida`): 2K e 4K valem em qualquer monitor; uma fonte menor é ampliada na placa (curva cúbica, `Aumentar`, no `Shaders.cs`), sem deformar. Só a escolha da pessoa amplia; as qualidades prontas nunca. O "p"
  é sempre o lado menor. `Kbps` 0 é a taxa automática, que acompanha tamanho e quadros por segundo.
- **Transição Suave** (`PsTroca`): mistura, amacia, escurece um pouco e assenta. Só a mistura não se via entre cenas quase iguais.
- **Cores de fundo** (`ParteDoFundo`, em `SceneBackground.cs`): oito prontas e a roda na ponta; as salvas (`CoresDeFundo`, até 18) na linha de baixo, nas mesmas colunas. A prévia acompanha a escolha, e nada fica guardado antes de "Salvar cor".
- **Ícone de gravador** (`Ajustes.IconeDeGravador`, um só para todas as cenas; `IconeNaTela`, em `ScreenIcon.cs`): fica no **monitor de verdade**, no canto de cima à direita (10 × 10 px, a 24 das bordas, sem piscar), no
  monitor da cena de agora. Quadrado azul parado, círculo vermelho gravando, duas barras cinza em pausa. É só para quem grava: **nunca** na prévia nem no vídeo (o Kevin pediu), então o motor não o desenha, e a janelinha
  fica fora da captura (`Janelas.Esconder`). Ela não pega mouse nem foco. Aparece com o Utilo Record aberto ou gravando; fechado e sem gravar, ou desligado, não sobra janela nem gancho.
- **Atalho da webcam** (`Cenas.AlternarWebcam`, `Ajustes.CamOculta`): esconde a imagem, a máscara e a moldura juntas (`Compositor._camSe`, 180 ms) e **não fecha a câmera nem troca de cena**: em "Só Cam" fica o fundo, nunca a tela.
  Ao sumir, pede um quadro-chave (`CamSaiu`): sem ele, o codificador do processador deixava riscos da moldura no lugar. Não fica guardado entre uma abertura e outra. Quem desliga a câmera de verdade é o interruptor.
- **Desfoque** é medido dentro da tela gravada e anda com ela.
- **Dois processos:** a tela (`Utilo.Record.dll`) só mostra e pede; quem captura, mistura e grava é o `Utilo.Record.Motor.exe` (`Motor/`). Falha do driver de vídeo derruba só ele: a tela o reabre e recupera o arquivo que estava
  no meio. Conversa por linhas de JSON; a imagem da prévia e os níveis vêm por memória compartilhada (`Mural`, lida pelo `FrameReader`). A entrada fechada faz o motor terminar o arquivo e sair.
- **Dormente:** o motor só existe com a janela à vista, gravando ou com o replay ligado, e acaba 8 s depois. Prévia, medidores e relógio só com a janela à vista (`UtiloRecordView.Olhar`). **Não** entra em `Dormentes`: os atalhos globais
  valem com tudo fechado.
- **Captura** (`Motor/`): WGC e, se ele recusar, DXGI. Um relógio só (QPC) para imagem e som; o som é encaixado nele, então não há deriva. Quadro atrasado repete o anterior: o vídeo nunca corre nem anda devagar.
  O `Closed` do WGC não chega ao motor (não há fila de mensagens lá): janela fechada e monitor desligado são conferidos a cada quadro (`TelaWgc.Atualizar`).
- **Codificador:** cada um só entra na lista depois de gravar 12 quadros de verdade (`Probe`), e também alguns em 4K e em 2K a 60 por segundo (`Testado.Ate`); fica guardado por placa e versão do driver em `codificadores.json`. Mudou o jeito de abrir um codificador, suba o número no fim da `Chave`.
  Se nenhum abrir no tamanho pedido, a gravação começa em 2K ou 1080p e avisa (`Recorder.Comecar`).
- **Arquivo:** grava sempre em MKV, que sobrevive a uma queda; "MP4 ao parar" só troca a embalagem, confere e então apaga o MKV. Disco quase cheio, janela fechada ou webcam solta: termina o arquivo e avisa.
- **Uma imagem só:** prévia, foto e gravação saem do mesmo `Compositor`. Efeito novo entra nele, nunca só na tela. Texto vira imagem na tela (`Camadas.Desenhar`), e o motor o trata como qualquer PNG.
- **FFmpeg** (`terceiros/ffmpeg/baixar.sh`): versão fixa, LGPL, conferida por SHA-256, fora do Git. O x264 é GPL: nunca no pacote, só no clique (`X264Pack`), numa pasta à parte. Subiu a versão: troque os dois e o `FFmpeg.AutoGen`.
- **A própria janela** não sai na gravação (`Janelas.Esconder`), nem o aviso curto (`ScreenToast`, `foraDaGravacao`).
- **Teste sem gravar nada de ninguém:** `Fonte`, `Mic` e `Saida` em `"teste"` e `Webcam` em `"teste:<arquivo>"`.
- **Ícone:** com o mouse em cima, no menu rápido, o ponto vermelho pulsa com um brilho leve e a lente cresce um pouco (`PontoNoIcone`, no Utilo); ao sair, assenta, e nenhuma animação fica ligada. Conta com a ordem das camadas do catálogo.
- **Barra de tarefas:** identidade `Utilo.Record`, `--open-utilo-record` (tabela `Fixaveis` do `App.xaml.cs`), ícone de `node tools/icones/extensao.js record src/Addons/UtiloRecord/Assets/utilo-record.ico`.

**Utilo Synth** (`src/Addons/Synth`, `Utilo.Synth.dll`, id `synth`): teclado MIDI com um piano que já vem pronto, SoundFont, plugins VST3 e gravador. Separado do Utilo Sound: usa por link as peças de tela dele, a
`NoticeBar` do Faixas e a `InspectorDrawer` do Docs, nunca o motor de som de lá.
- **Janela** (`UtiloSynthWindow`): 60 % da largura e 75 % da altura da área de trabalho (a mesma do Utilo Sound), centralizada acima da barra, Mica, sem redimensionar. A escala é a de `UtiloSynthView.Ajustar` (mínimo de 1040 x 696). Nasce no Modo
  Simples e lembra a última escolha. Nos cartões (`Card`), 12 px da borda ao conteúdo e entre um assunto e outro, 8 px entre as peças do mesmo assunto; o Toque fica em cima do Gravar e tocar, na coluna da direita. O **Modo avançado** acrescenta o cartão Instrumento, o Toque (força, pedal e transposição) e o Bloco de som. No Simples toca sempre o piano do Utilo; o que foi escolhido no avançado fica guardado.
- **Entrada e saída só MIDI** (`MidiInputService`, `MidiOutputService`, `MidiNative`): as listas vêm do WinMM (`midiInGetDevCaps`, `midiOutGetDevCaps`), que não conhece microfone; o sintetizador do Windows fica de fora. Nunca liste aparelho de som ali. Quem entra ou sai chega pelo `WM_DEVICECHANGE` da janela
  (300 ms, e de novo 1,2 s depois, porque o driver demora). Sem escolha, vale o primeiro teclado; o escolhido que saiu volta sozinho. O aviso do driver só põe a nota numa fila: nada de WPF, disco ou memória nova nele.
- **Quem é o teclado** (`DeviceIdentity.cs`): a chave guardada nunca é o número da porta do WinMM. Do endereço dela (`DRV_QUERYDEVICEINTERFACE`, o mesmo texto do `DeviceInformation.Id`) o Utilo sobe até o aparelho USB: com número de
  série, `VID&PID\série`, que vale em qualquer porta USB; sem ele (o número que o Windows inventa tem `&`), modelo e porta, e o apelido só passa para outra porta quando não há dúvida. Um projeto do Windows Runtime daria o mesmo
  texto e somaria 25 MB. O apelido (`Apelidos`) aparece sempre com o nome de fábrica junto: "Meu Yamaha — Digital Piano-1".
- **Entrada (MIDI) e Saída MIDI** (`DeviceCards.cs`): o estado ("Pronto para tocar • Pedal ativo") fica na linha do título, à direita, ao lado da bolinha; nunca embaixo da lista. A Saída MIDI tem o mesmo cabeçalho e, ao lado
  da lista, o botão **Mudo** (`PianoMudo`). Mudo é na porta (`PortaAberta.Muda`), por onde passam a tela e o Reprodutor: ao ligar, vão CC 64 = 0, o soltar de cada nota que saiu daqui e o CC 123 (soltar todas), em cada canal
  usado; depois **nada** sai, e o piano continua escolhido e com a porta aberta.
- **Som** (`AudioLine.cs`): WASAPI compartilhado, por evento, na linha "Pro Audio". Com "Baixa latência", o `IAudioClient3` pede o período mais perto do bloco; se o driver não deixa, o modo comum de 10 ms (quase todo driver só
  aceita isso, também com o bloco em 32). Bluetooth usa sempre o comum, com mais reserva. Faltou som três vezes seguidas: a reserva cresce sozinha. Nessa linha nada é criado, nada espera a interface e nada vai ao disco. (O
  bloco curto é só da **saída**: o microfone do Sound continua sem ele.)
- **Saída exclusiva** (só no Modo avançado, desligada de fábrica; cala os outros programas): de 32 a 512. **Quem dá o ritmo é o relógio do Utilo** (`PeloRelogio`, `CreateWaitableTimerEx` de alta resolução, a cada 1 ms), nunca o
  aviso do driver. Motivo, medido no PC do Kevin: a saída que ele usa (um cabo virtual) só avisa a cada 5 ou 10 ms, seja qual for o bloco pedido; no modo por avisos, abaixo de 480 quadros chegava só metade deles, e o aparelho
  repetia o pedaço antigo. Era o picote e a nota "tocada três vezes": as notas nunca foram mandadas de novo, quem se repetia era o som. Uma reserva curta (o bloco e mais 3,3 ms) é reposta em blocos inteiros, e cada bloco tira da
  fila, uma vez só, as teclas que chegaram. Reserva que acabou cresce 1 ms; aparelho que se perdeu depois de um engasgo recomeça na mesma ligação.
  - Se o aparelho não aceitar o relógio, vale o modo por avisos, com o alinhamento do driver (`AUDCLNT_E_BUFFER_SIZE_NOT_ALIGNED`), e aí `OutputCard.Limitar` apaga só os tamanhos abaixo do mínimo dele (`MenorBloco`) e o "i"
    explica. Recusada de vez (o Windows não deixa, ou outro programa a usa), volta ao comum e a tela diz por quê.
  - **Cabo virtual: o Utilo toca direto no aparelho de verdade** (`OutputDevices.PorTras`, `EstadoDoSom.Direto`). O cabo prende de 75 a 80 ms por dentro, seja qual for o bloco (medido no PC do Kevin: 512 por avisos,
    68 a 78 ms; 32 pelo relógio, 90 a 98). Da tecla ao fim da fila do Windows, com o Utilo Sound no meio: 172 ms pelo cabo, 55 ms direto. Era por isso que 32 parecia mais lento que 512, e nenhum bloco menor resolve. Quem sabe qual é o aparelho são as saídas do Utilo Sound que levam o som do PC, lidas do `config.json` dele
    (só leitura). Vale quando a saída é a padrão do Windows ou com a Saída exclusiva; quem escolheu o cabo na lista, sem exclusiva, toca nele. Se o aparelho não abrir, volta ao cabo. A tela nunca fala do Utilo Sound. A caixa Bluetooth ainda soma o atraso do rádio (100 a 250 ms), que nenhum programa mede nem tira: o estado diz "+ Bluetooth".
  - No modo comum, o bloco é escrito o mais tarde que dá dentro do período do Windows: as teclas que chegam no meio ainda entram nele. A explicação da Saída exclusiva fica só no "i", ao lado do nome. Mexeu nesta linha: meça de novo
    num cabo virtual e numa saída de verdade, contando as falhas, as emendas do som e as notas mandadas e recebidas. O Wine não tem modo exclusivo.
- **Abrir, trocar e fechar** é sempre na `Serie` do `SynthEngine` (uma linha de fundo, um passo de cada vez). A interface diz o que quer e lê o `EstadoDoSom`, que nunca muda depois de criado.
- **Piano** (`Assets/utilo-piano.sf2`, 12 MB, no pacote da extensão): sai do FluidR3 (MIT) por `tools/piano/enxugar.py`, com sete timbres; quem toca é o MeltySynth (MIT). Biblioteca grande nunca entra no pacote nem no instalador.
- **Plugins** (`Vst/`, em C++; `VstVoice`, `Vst3HostService`): rodam no `Utilo.Synth.Vst.exe`, nunca no processo do Utilo. Som e notas passam por memória dividida e dois eventos. Travou ou caiu: volta o piano, com aviso, e
  o Utilo continua. A procura roda em outro processo, só nas pastas VST3 padrão (e na que a pessoa acrescentar), e o resultado fica guardado. O `.exe` não vai para o Git: sai de `terceiros/vst3/construir.sh`, que o `build.sh` chama. Só os
  cabeçalhos `pluginterfaces` (MIT) são da Steinberg.
- **Plugin ou som que não aparece na lista** nunca é pulado calado: o motivo fica no registro ("vst: ficou de fora: …", "splice: … de fora: …") e, no plugin, na própria lista ("Ficaram de fora"). Procurar de novo joga fora a lista guardada
  e lê tudo do disco: as pastas VST3 do sistema (também a de 32 bits), a da pessoa e `VST3_PATH`. Som do Splice: um `.zpreset` sem o `.zmulti` de mesmo nome também vale (os da Spitfire terminam em `_Pedal_Down` e `_Pedal_Up`).
- **Som e instrumento do Splice são nomes diferentes** (`PluginSounds.PatchesDe`, `ComOutroSom`): o `a_name` do estado é o **instrumento** (`.zmulti`), não o som (`.zpreset`), e maiúsculas contam. `LABS_STRINGS_LONG`
  toca `LABS_Strings_Long_Ensemble`; pedido pelo nome do som, o Splice aceita, mostra o nome e fica **mudo**. Sinal de mudo: o estado volta sem `i_dynamics` e `i_reverb`. Um piano com par `_Pedal_Up` e `_Pedal_Down` são dois
  `<ARTIC>` com `t_type` 4 (CC), `t_cc` 64, e só o primeiro com `a_active` 2 (medido: com os dois ativos eles tocam juntos).
- **Moldes** (`LayerRack.Aprender`, `<classe>-<som>.molde`): há instrumentos cujo nome por dentro o arquivo não revela (Intimate Grand Piano, Expressive Strings; 2.296 nomes tentados). A linha pede "Escolha este som uma vez na
  janela do plugin"; escolhido, o estado do plugin fica guardado e daí em diante o som abre pela lista. "Aparece na lista" ou "em uso" não prova que toca: meça o nível.
- **O som em uso no plugin** (`Vst/Sons.cpp`, `PluginSounds.cs`): a lista de programas do VST3, quando há. O Splice não tem uma, mas o estado que ele entrega a qualquer programa traz em XML o nome do som, a dinâmica e a
  reverberação, e trocar o nome ali troca o som. A biblioteca é lida só pelos **nomes** dos arquivos, nas pastas do `INSTRUMENT.locations`: o conteúdo é cifrado e nunca é aberto, e os arquivos de acesso dele nunca são tocados.
  Nos sons que têm o controle `Dynamics`, os números desse estado **não** são os dos controles: nunca os mostre como valor de Dinâmica ou Reverberação (era o "0.00" parado na tela).
  Formato que mudou ou plugin que não conta nada: a tela mostra só o nome do plugin, sem erro. O ícone de abrir a tela (`PluginWindowButton`) segue o que o programa do plugin diz (`janela 1`, `janela 0`), nunca o clique.
- **Vários timbres** (`SoundLayers.cs`, `LayerRack.cs`, `InstrumentCard.cs`): até `MaximoDeSons` tocam juntos com a mesma tecla. O `Conjunto` lê uma lista que nunca muda, e entrar ou sair troca a lista inteira, com rampa de 10 ms. Cada
  plugin é um programa à parte: todos são avisados primeiro e só depois o som de cada um é esperado. Cada timbre tem o próprio arquivo de estado (`Instrumento.Estado`): dois sons do mesmo plugin não se misturam. A lista "Som" marca e
  desmarca; embaixo dela, o lápis escolhe qual timbre os botões mudam (`Preferencias.Editando`) e a lixeira só tira. As três abas dizem de onde vem a lista, sem mudar o que toca. Um timbre que falha não cala os outros.
- **Mudo de cada timbre** (`Instrumento.Mudo`, `Voz.Mudo`, `LayerRack.Calar`): o alto-falante na linha cala só aquele timbre, em 10 ms, sem tirá-lo da lista nem mexer nos botões dele. Ele continua recebendo as notas e o pedal, então
  volta no ponto certo. Fica guardado, e vale também no vídeo tutorial.
- **Botões do som** (`SoundKnobs.cs`, com o `DialBase` e o `CircleDialControl` do Sound): Dinâmica, Reverberação e Ganho em círculos, com o valor dentro e o nome 8 px embaixo, girados em volta do centro como os dials grandes do Sound (`EmVolta`, `DialBase.GirarEmVolta`); Panorama e Afinação empilhados à direita. Ficam em cima do Som.
  O que o plugin tem é dele; o que não tem é do Utilo (`Voz`), nunca os dois juntos. O cartão é dividido ao meio: na metade esquerda, quatro círculos de 72 px em duas linhas (Dinâmica e Reverberação; Ganho e Pedal ativo);
  na direita, Panorama ao lado da linha de cima e Afinação ao lado da de baixo. Nunca embaixo dos círculos. A roda do mouse gira o círculo e não passa adiante.
- **Pedal ativo** (`Instrumento.Pedal`, `Voz.Passar`): de 0,5 a 8 s, ou Ilimitado, um por timbre. Com tempo, o instrumento (plugin ou `.sf2`) **nunca** vê o CC 64: a `Voz` segura o soltar de cada nota com a própria contagem, feita em
  amostras na linha do som, e manda um soltar comum quando ela acaba, então a nota morre no ritmo do instrumento, nunca cortada. Ilimitado manda o pedal como veio. Não dependa de um controle do plugin para isso.
  - **O tempo é de cada timbre:** mudar o de um som no mudo, ou de um que morre sozinho antes, não se ouve se outro continua em Ilimitado (foi o "não muda nada" de jan/2027: 3,0 s no Pizzicato calado, com o piano em Ilimitado). Por isso calar o
    timbre em edição passa os botões para um que toca, e a mudança diferente da dos outros mostra um recado com "Usar em todos".
  - **Pedal desconhecido** (`Tocador.SemNoticia`): piano ligado com o pé no pedal nunca avisa. Com um tempo escolhido e o modo "Do teclado", a contagem vale assim mesmo, até o primeiro aviso. Em Ilimitado nada é inventado. O som do alto-falante do próprio piano não passa por aqui.
- **Níveis de força** (`NiveisDeForca`, o botão ao lado de "Força das teclas"): três pontos (Baixa 32, Média 64, Alta 104) em % da força máxima, ligados por retas, depois da curva escolhida. De fábrica 11, 47 e 85, porque o teclado do Kevin
  quase nunca manda menos de 40. Nulo na configuração é o de fábrica. O piso de volume de um som do Splice é do próprio som (Soft Piano: 27 dB entre a força 1 e a 127, e só 10 com a Dinâmica em 50 %): nunca o force baixando o ganho.
- **SoundFont aberto** (`NomesDoSf2.Guardar`): copiado para `%AppData%\Utilo\Synth\SoundFonts`, e o Utilo usa a cópia. O mesmo conteúdo (tamanho e SHA-256) nunca entra duas vezes, e o original nunca é mexido.
- **Som com problema:** o "i" laranja na linha do timbre de plugin traz o passo a passo de reinstalar, e o botão de recarregar tenta de novo todos os que falharam.
- **Vão entre ícones vizinhos** (`Card.Vao`): 2 px em todo lugar, o mesmo de Minimizar e Fechar: engrenagem e Modo avançado, Tutorial e Fixar, os dois botões ao lado da lista de plugins e os três da linha de um timbre. Ícone solto ao lado de um rótulo
  (Força das teclas, tocar do editor) usa `BotaoDeIcone` (`SoundTheme.xaml`), que tem fundo parado. Tocar e pausar são vetores (`Icone.TocarOuPausar`), nunca glifo num `BotaoLargo`: a margem dele corta o desenho.
- **Controles do plugin** (`Plugin::LerProgramas`, `LayerRack.Ligar`): os parâmetros de tocar que o plugin mostra pelo nome (`IEditController`) ligam-se aos botões do som. Valem nos dois
  sentidos: arrastar faz `setParamNormalized` e põe o valor na fila do próximo `process`; o que o plugin muda (na janela dele, por exemplo) volta pelo relógio de 50 ms (`ContarValores`). No Splice, a roda e o pedal de expressão do teclado mudam o som sem mexer no controle: a barra fica onde estava. Dois cliques: valor de
  fábrica do plugin. A lista muda com o som (`kParamTitlesChanged`): o Splice só dá nome aos controles que aquele som tem, e barra sem função nunca aparece. Ordem para o plugin sai sempre de uma linha de fundo (`VstVoice`).
  - **Som antigo do Splice (LABS, como o Soft Piano):** ele não mostra a dinâmica, e o controle da reverberação que mostra **não muda o som** (medido). Quem muda são os ajustes `i_dynamics` e `i_reverb` do estado (`ComAjuste`, `Plugin::PorAjustes`),
    só quando o som não tem o controle `Dynamics`. Guardar o estado leva uns 6 ms e cala o que está soando: espera a mão parar (120 ms) e as teclas subirem (no máximo 0,6 s), e devolve o pedal. Nunca o faça a cada passo da barra.
- **Splice INSTRUMENT e LABS:** nunca baixar, copiar ou empacotar. O Utilo só abre a página oficial (`Externo`) e carrega o `.vst3` que a pessoa instalou. O mesmo vale para os drivers da Yamaha, Casio, Roland e Korg.
- **Teclas da tela no piano** (`LivePiano.cs`): `SynthEngine.Tocar` é só da tela e toca no PC e na Saída MIDI; o que chega do teclado entra por `Receber` e **nunca** é mandado de volta. Assim não há eco, e o que um piano
  repetir em até 300 ms é ignorado (`Eco`). O pedal só vai para o piano junto de uma nota da tela. Ao fechar, solta as notas uma a uma: nada de `midiOutReset`, que cortaria a sustentação do próprio piano.
- **Pedal** (CC 64; `Playing.cs`): três estados, apertado, solto e **desconhecido**. O piano só avisa quando o pedal se mexe: ligado com o pé nele, fica sustentando sozinho, invertido, e o PC não tem como saber. Por isso existe
  `ModoDoPedal.JaAtivo` ("Já ativo"), e o primeiro aviso ao contrário mostra um recado que oferece a troca. A gravação nasce com o pedal que já vale, e trocar de saída ou de instrumento o devolve.
- **Gravador** (`MidiRecorderService`): grava depois do pedal, com a cauda inteira das notas, e o fim some em 60 ms. As mensagens guardam a hora em que chegaram, não a do bloco, e a ordem no mesmo instante é mantida. Fechando,
  o pedal volta a zero.
- **Arquivos da gravação:** o que sai do instrumento vai para um anel e outra linha grava o WAV; as notas saem num `.mid` ao lado. Tudo em `%LocalAppData%\Utilo\Synth\Gravacoes`. O MP3 é o do Windows
  (Media Foundation), só ao salvar. Apagar manda para a Lixeira.
- **Reprodutor** (`MidiPlayer`, `MidiFile.Abrir`, `PlayerPage`): toca .mid no instrumento, no piano (saída MIDI) ou nos dois, numa linha própria que manda cada nota na hora. A bateria (canal 10) e as trocas de timbre não são
  mandadas. Pausar, pular, parar e fechar soltam as notas e o pedal. A porta do piano é a mesma das teclas da tela (`MidiOutputService.Dividir`). O que vem do arquivo entra por outra fila (`_doArquivo`), sem passar pela força, pelo pedal e pela transposição.
- **Vídeo tutorial** (terceira aba de Gravar e tocar; `LessonPage`, `LessonVideo`): cria um .mp4 de 1920 x 1080, 60 quadros, de uma gravação ou de qualquer .mid. Não é o Tutorial do app.
  - **Mãos escolhidas** (`HandEditor`, `HandOverrides`): "Editar mãos (Cores)" abre as notas caindo, sem a partitura. Três ferramentas: Selecionar, Alternar (troca a mão) e Adicionar (o clique numa tecla do piano cria uma nota de 1 s em cima dela; de novo, empilha). A nota é o número dela na ordem em que são tocadas; só o que difere do automático é guardado, em
    `%AppData%\Utilo\Synth\maos`, preso ao conteúdo do .mid (SHA-256). Prévia, editor e vídeo leem a música por um lugar só, `LessonVideo.Ler`: nunca leia por fora dele, senão as mãos somem do .mp4.
  - **Nunca duas notas da mesma tecla uma por cima da outra** (`Licao.Livre`, 20 ms de respiro): vale ao criar, mover, esticar e voltar ao original. Lugar novo para nota sai sempre dali.
  - **Posição e tela são duas coisas:** `_s` é onde a música está; `_olho` e `_alvo`, o que se vê. A roda só mexe na tela (também com uma nota na mão), e Tocar volta para `_s`.
  - **Cartão da nota** (`NoteCard`): mão, tempo e força, com o original ao lado e a volta só daquela parte, e o Excluir. Na beirada oposta à da nota, a 8 px. **Notas mudadas** (`ChangesPanel`): o antes e o depois de cada uma e o × que a desfaz.
  - **Velocidade** (`Edicoes.Velocidade`, `Musica.NaVelocidade`): vale no editor e no vídeo, som e imagem. Só as da lista, que dão pontos inteiros por quadro. Um segundo da música tem sempre 240 pontos de altura.
  - **Perguntas** (`Question`): Restaurar sempre, Voltar com algo a perder e Aplicar e voltar, que fica apagado sem mudança (`BotaoDeAplicar`).
  - **Notas excluídas, movidas, encurtadas, estendidas, criadas e com outra força** (`Edicoes`, no mesmo arquivo das mãos): o .mid nunca muda. `Licao.Soar` refaz as mensagens sem as excluídas, com as criadas e com os tempos e as forças novos, e é dela que saem o som do editor e o do vídeo; a partitura e as
    notas caindo usam as mesmas notas. O soltar de uma nota encurtada leva a marca `Mensagem.DeVez`: ela acaba também com o pedal apertado. Só no editor, o cinza mostra o tamanho original e a linha azul tracejada, onde a nota acabava.
  - **Som do editor** (`SynthEngine.AbrirAParte`): os escolhidos em Sons, num conjunto à parte, aberto com o editor e fechado com ele. Os timbres da tela não são trocados nem mudados, e a música do editor nunca passa por eles.
  - **Sem partitura** (`Preferencias.VideoComPartitura`, `LessonRenderer` com `partitura: false`): as notas nascem na beirada de cima, e a espera do começo (`Antes`) cresce junto.
  - **Música** (`Lesson.cs`): mãos por pista ou canal (a mais aguda é a direita) e, sem isso, divididas no dó central; tom do arquivo ou o que mais combina com as notas. O que foi gravado aqui não tem andamento de verdade: `Pulsacao` acha os
    tempos pelas notas. A partitura (`LessonScore`) é simplificada: semicolcheias e tercinas, uma voz por mão. Os sinais vêm da Bravura (`MusicGlyphs.cs`, gerado por `tools/synth/glifos.py`), nunca de uma fonte instalada.
  - **Quadros** (`LessonRenderer`): peças desenhadas uma vez e juntadas em cada quadro, que só depende do número dele. As notas andam 4 px inteiros por quadro, senão a queda treme. Fundo cinza quase preto (`#202327`), nunca `#000000` nem
    Mica: as teclas pretas têm de aparecer. Azul é a mão direita e laranja a esquerda.
  - **Som** (`LessonSound`): os mesmos sintetizadores, fora do tempo real, abertos à parte (`LayerRack.Avulso`, com uma cópia do estado do plugin). O que está tocando não é mexido.
  - **Arquivo** (`VideoFile`): H.264 e AAC pela Media Foundation do Windows, direto pela tabela COM; a placa codifica e, se recusar, o processador. Nada de FFmpeg no pacote. Sai num `.criando.mp4` que só toma o nome certo no fim.
- **Dorme de verdade:** escondida ou fechada e sem gravar nem tocar música, solta teclado, saída e programa de plugin. Gravando, tocando ou criando um vídeo, continua até parar. Está em `Dormentes`.
- **Tutorial:** guia ilustrado em vetores dentro da janela (`Guide.cs`, `GuideScenes.cs`), não um vídeo. O do Splice usa a mesma peça.
- **Barra de tarefas:** identidade `Utilo.Synth`, `--open-utilo-synth` (tabela `Fixaveis` do `App.xaml.cs`), ícone de `node tools/icones/extensao.js synth src/Addons/Synth/Assets/utilo-synth.ico`, copiado para
  `%LocalAppData%\Utilo\assets\utilo-synth.ico`.

**Utilo Gamepad** (`src/Addons/UtiloGamepad`, `Utilo.Gamepad.dll`, id `gamepad`): o controle desenhado na tela, ao vivo, com perfis. **Nunca instala driver**, só APIs comuns do Windows. Por isso o jogo continua lendo o
controle original: o Utilo soma teclas, cliques e mídia (`SendInput`), e as zonas mortas e a curva só valem nele. As telas dizem isso; não prometa trocar um botão por outro botão nem esconder o controle do jogo.
- **Janela** (`UtiloGamepadWindow`): a do Utilo Sound (60 % por 75 %, Mica, sem redimensionar). Uma barra só em cima: engrenagem, Tutorial e perfil | ícone e nome | Fixar, Soltar, Minimizar e Fechar. O cartão da direita
  (`ConfigCard`) está sempre aberto, com as abas na beirada. Usa por link as peças do Sound, a `NoticeBar` do Faixas, a `InspectorDrawer` do Docs e o tema do RGB (`ItemDaBarra`).
- **Desenho** (`ControllerShapes`, `ControllerArt`, `ControllerCanvasControl`): vetores de 640 x 460, um `Desenho` por família. A mesma forma (`Zonas`) desenha o botão, acende quando ele é apertado e recebe o mouse. Hover e
  escolhido em 150 ms. As cores são as do aparelho e não mudam com o tema.
- **Leitura** (`GamepadInputService`, `GamepadSources`): uma linha só dele, que existe com a janela à vista ou com um perfil que tenha trabalho (`Fundo`); sem isso não sobra linha, relógio nem aviso. XInput para Xbox e
  compatíveis (ordinais 100, botão Guia, e 108, modelo); HID para o resto, sempre compartilhado. Aparelho com `IG_` no caminho já está no XInput e é pulado no HID. Ligar e desligar chega por `CM_Register_Notification`.
- **Relatórios** (`PadReports`, `GenericPad`): PlayStation e Switch Pro à mão; os comuns pela lista SDL_GameControllerDB (só as linhas do Windows). São só bytes: mexeu neles ou nas contas (`StickMath`), rode
  `dotnet run --project tools/gamepad/confere.csproj`.
- **Bluetooth do PlayStation:** o relatório completo (bateria, painel de toque) só começa depois de uma escrita, e ela faz jogos antigos (DirectInput) pararem de ler o controle. O Utilo nunca escreve sozinho: só ao testar a
  vibração ou com uma cor de luz guardada no perfil.
- **Perfis** (`GamepadProfileStore`, `%AppData%\Utilo\Gamepad\config.json`): o controle é o modelo (VID e PID). Ao conectar: o dono do modelo, o último escolhido para ele, um da família, o genérico. Um modelo tem um dono só.
  Os nomes de `Botao` estão no disco: não renomeie. O serviço só vê um `Plano`, que nunca muda depois de criado.
- **Remapeamento** (`Remapper`): toda tecla que desce sobe, também ao trocar de perfil, desligar o controle ou parar. Com a janela do Utilo Gamepad em uso nada é enviado. Programa aberto como administrador recusa as teclas.
- **Demonstração** (`DemoSource`): o mesmo caminho de uma leitura de verdade, sem gravar nada no controle. Desliga quando um controle é ligado e ao fechar a janela.
- **Não** entra em `Dormentes`: os perfis valem com a janela fechada. **Tutorial:** guia ilustrado (`Guide.cs`).
- **Ícone:** com o mouse em cima, o controle vira de um lado para o outro e os quatro botões são apertados em volta, cada um acendendo na cor dele (`ControleNoIcone`, no Utilo); ao sair, volta ao desenho parado. Conta com a ordem das camadas do catálogo.
- **Barra de tarefas:** identidade `Utilo.Gamepad`, `--open-utilo-gamepad` (tabela `Fixaveis` do `App.xaml.cs`), ícone de `node tools/icones/extensao.js gamepad src/Addons/UtiloGamepad/Assets/utilo-gamepad.ico`.

**Brilho e Tela** (`src/Addons/BrilhoTela`, `Utilo.BrilhoTela.dll`, id `brilho`): brilho, temperatura de cor e entrada de cada monitor, com atalhos globais. É um painel comum da barra, à direita, e não uma janela
centralizada. Segue o padrão da Prévia de Dispositivos (veja "Painéis da direita"), com altura fixa. O desenho do tema é dele (`Tema.cs`), e a escolha é a de sempre (veja "Tema e engrenagem em todo menu").
- **Linha por monitor** (`Fila.cs`): toda conversa DDC/CI passa por ela, nunca pela linha da interface. Pedidos do mesmo controle se juntam (vale o último, que sempre chega), com 50 ms entre escritas. A linha nasce no
  primeiro pedido e, 8 s depois do último, solta o monitor (`DestroyPhysicalMonitors`) e acaba. Controle novo entra por `Central`, que é quem pede à fila.
- **Entradas** (`Capacidades.cs`): só as que o monitor informa no texto de capacidades (VCP 0x60). Sem ele, um aviso discreto; nunca um botão inventado. O texto demora segundos para chegar, então fica guardado no `config.json`.
- **Identidade da tela** (`Telas.cs`): fabricante, modelo e série do EDID, nunca `\\.\DISPLAY1`, que muda ao trocar o cabo. `WM_DISPLAYCHANGE` e a volta da suspensão refazem tudo depois de 900 ms (`Central.TelasMudaram`).
- **Plano B** (`PorSoftware.cs`): sem DDC/CI, a rampa de cor da placa, multiplicada pela calibração que já estava lá, e um véu transparente para o que o Windows recusa (menos de 50 %) ou em HDR. Parou a extensão: volta tudo.
  A tela do notebook usa o brilho do próprio Windows.
- **Padrão** é o valor que o monitor tinha antes do Utilo mexer (guardado na primeira leitura), não um número fixo. Restaurar pergunta sempre.
- **Clique no cartão** abre as configurações da tela; os controles marcam o clique como tratado. Controle novo no cartão entra dentro de `controles`.
- **Próxima entrada e Entrada anterior** (`Central.Andar`): dois atalhos, um para cada lado, na ordem dos botões do cartão, e os dois dão a volta. Sem saber a entrada atual, o de avançar começa na
  primeira e o de voltar na última.
- **Atalhos** (`Atalhos.cs`): **uma combinação, uma ação só**, contando todas as telas, também as desligadas (`Atalhos.Dono`). A repetida não entra: a própria caixa mostra "Atalho já utilizado — Samsung Odyssey G5
  (HDMI 1)" e continua gravando (`Capturador.Aviso`), nunca uma janela separada. Some com uma combinação livre; Esc e clique fora devolvem o atalho de antes. Configuração antiga com repetidos fica com o primeiro
  (`Config.Acertar`). Não entra em `Dormentes`: os atalhos e a cor por software valem com o painel fechado.
- **Ícone** (`Ui.cs`): com o mouse em cima, a tela escurece com o sol recolhido, depois ele abre, os raios giram e a luz toma a tela; repete até o mouse sair. Nunca um pulinho.
- **Teste sem monitor:** `Telas.Listar` e `Telas.Ligar` são trocáveis por telas falsas.

**Desligar PC** (`src/Addons/DesligarPC`, `Utilo.DesligarPC.dll`, id `desligar`): desliga o PC em dias da semana, pela escala de trabalho ou num timer. É um painel da direita, nas cores do escuro (quem converte é o `AddonTheme`).
- **Contas** (`Agenda.cs`, sem relógio nem tela): na escala por **horas**, o turno k começa em data + Início do turno + k x (trabalho + descanso), e o PC desliga sempre à mesma distância do começo. Por **dias**, desliga
  em cada dia de trabalho do ciclo; "Desligar às" antes do Início do turno vale para o dia seguinte. De 1 a 720 horas ou de 1 a 30 dias, nunca zero. Mexeu aqui: confira contra a conta feita por força bruta.
- **Timer:** no máximo 30 dias exatos (`Agenda.Limitar`): com 30 em Dias, o resto vira zero e trava. Andando, guarda o instante em UTC; pausado, o que falta.
- **Um relógio só** (`Vigia.cs`), marcado para o próximo aviso e refeito ao voltar da suspensão ou mudar a hora. Sem nada agendado, nem ele existe. Horário perdido há mais de 1 minuto não vale: ligar o PC de manhã
  nunca o desliga pelo horário da noite. O que já foi tratado fica em `Config.Resolvido`, gravado **antes** de desligar.
- **Aviso** (`Aviso.cs`): 60 s antes, no canto de baixo, sem tomar o foco e sem sombra, com Adiar 10 min e Cancelar. PC que dormiu no meio do minuto refaz a conta em vez de desligar.
- **Desligar** (`Desligamento.cs`): `shutdown.exe /s /t 0` pelo caminho inteiro do System32, fora da linha da interface. O `/f` só com "Fechar programas que impedirem", que nasce desligada.
- **Editor** (`PaginaDoPerfil.cs`): tudo num rascunho; o perfil só muda no Salvar. **Ícones** (`Desenhos.cs`): 56, em vetor (Lucide, licença em `LICENCAS.txt`), nunca glifo de fonte. **Cores** (`Paleta.cs`): 9 prontas e a livre.
- **Não** entra em `Dormentes`: os horários valem com o painel fechado.

**Teletexto** (`src/Addons/Teletexto`, `Utilo.Teletexto.dll`, id `teletexto`): roteiros em pastas, editor por linhas e um teleprompter que a captura de tela não vê. O nome é só **Teletexto**, sem "Utilo" na frente. Painel da
direita (460 x 680, 8 px por dentro), sempre preso à barra: sem Fixar, Soltar, Minimizar nem Fechar (o Kevin tirou), e sem roteiros fixados, só favoritos. Usa por link a `Peca`, a `Pergunta`, a `Paleta` e o `SeletorDeCor` do Desligar PC e a `TaskbarIdentity` do Sound: quem mexer neles compila as duas.
- **Teleprompter invisível** (`CaptureShield`, `TeletextoOverlayWindow`): `SetWindowDisplayAffinity` com `WDA_EXCLUDEFROMCAPTURE` (ou `WDA_MONITOR`) **antes** de a janela aparecer, e o valor é lido de volta. Se o Windows
  recusar, pergunta antes de abrir. A proteção é por janela: **nunca** abra dica, lista, menu ou `Popup` a partir dele, porque seriam outra janela, e essa apareceria na gravação. Recado e opções são desenhados dentro dele.
- **Cabeçalho:** só a engrenagem e, ao lado, Grade ou Lista (`Ajustes.Grade`, no `config.json`; vale para todas as listas). Na Lista, a data fica na ponta direita e dá lugar aos botões com o mouse em cima.
- **Data** é a da criação (`Roteiro.Criado`), nunca a da última mudança. Roteiro de antes, sem ela, usa a data da pasta dele no disco.
- **Roteiro novo é um rascunho** (`TeletextoEditorView`, `TeletextoStore.Salvar`): não cria pasta nem arquivo antes do Salvar. Sem mudança, aparece só **Voltar**; com mudança, **Cancelar** (pergunta) e **Salvar**.
  Iniciar só existe depois de salvo. Painel escondido guarda o rascunho; fechar o Utilo o perde. Roteiro já salvo continua se guardando sozinho.
- **Play e Iniciar** abrem o teleprompter já andando, sem passar pelo editor.
- **Arrastar para uma pasta** (`DragToFolder`): o lugar que vai receber ganha o azul, e a etiqueta junto do mouse diz "Mover para “Pasta”".
- **Margem dos números** (`LineGutter`): a largura sai do maior número e só cresce quando há uma velocidade escrita. Número e texto dividem a mesma linha de base. O hover cobre a linha inteira, também a de duas alturas.
- **Linha** é o parágrafo. Velocidade e destaque são das linhas (`Marca`), nunca do texto. "Só estas linhas" volta sozinho à velocidade de antes na linha seguinte; "Daqui em diante" vai até a próxima marcada.
- **Cartão da linha** (`LinePopup`): 12 px por dentro, raio 8. Abre para baixo e, sem espaço, para cima, e nunca cobre as abas: o lugar sai de `ContasDoCartao.Lugar`, uma conta pura.
- **Imagens** (`TeletextoStore`): copiadas para a pasta do roteiro em `%AppData%\Utilo\Teletexto`. No documento, a imagem só guarda o nome (`Tag`) e a largura, e quem põe a figura é um estilo (`ScriptDocument.ComImagens`): com a
  fonte nela mesma, desfazer e colar falhavam, porque o WPF escreve o documento em XAML.
- **Modo inteligente** (`VoiceActivityService`, `VoiceDetector`): só contas no processador (energia, ruído de fundo e tom de voz), sem modelo e sem gravar nada. O microfone só fica aberto com o texto andando: pausou, fechou ou
  acabou, é solto na hora. Mexeu no detector: confira silêncio, ventilador, teclado e vozes graves e agudas.
- **Está** em `Dormentes`. **Barra de tarefas:** identidade `Utilo.Teletexto`, `--open-teletexto` (tabela `Fixaveis` do `App.xaml.cs`), ícone de `node tools/icones/extensao.js teletexto src/Addons/Teletexto/Assets/teletexto.ico`.
- **Ícone:** as linhas do texto sobem **só com o mouse em cima** (`TextoNoIcone`, no Utilo); ao sair, o passo do momento termina e o desenho parado volta. Conta com a ordem das camadas do catálogo.

| Token | Valor |
|---|---|
| Fundo da janela | desfoque do `Vidro` + véu `#D6242424` (`Tokens.Superficie`); sem transparência: `#2B2B2B` sólido |
| Cantos / sombra da janela | 8 px desenhados pela janela (`SemMoldura.Raio`); `Tokens.Cantos` = 1 (`DONOTROUND`): sombra zero (veja "Sombra zero") |
| Largura | 460 px, a 12 px da área de trabalho |
| Altura dos painéis da direita | 680 px, fixa (`Tokens.AlturaDoPainel`) |
| Cartão | fundo `#0FFFFFFF`, borda `Bordas.Cartao` 1 px (veja "Bordas finas"), raio 8, padding `14,11,14,12`, margem embaixo 8 |
| Cartão no hover | `#1AFFFFFF` (150 ms, ease-out, via `HoverBorder`/`Hover.Fundo`) |
| Divisor | `Bordas.Divisor`, 1 px |
| Acento (só hover/selecionado) | `#4CC2FF` (hover do acento `#62CBFF`) |
| Texto / texto fraco | `#F2F2F2` / `#A8A8A8` |
| Barra de cima das janelas grandes (Sound, Faixas, Docs, PDF, Fotos, RGB, Synth, Gamepad, Record) | `Tokens.BarraDoTopo`: 44 px, botões de 32 |
| Cabeçalho | margem `14,14,10,10`, ícone + título no estilo `PageTitle` |
| Ícone de ação | 14 px num botão de 28 (`Tokens.Icone`): veja "Ícone de ação" |
| Borda de todo menu | **8 px dos quatro lados** e entre cartões (`Tokens.Respiro`, `Tokens.Pagina8`, `OverlayScroll8`): veja "Regra dos 8 px" |
| Menus suspensos | fundo `#2C2C2C`, borda `Bordas.Janela` 1 px, raio 8, **sem sombra**: `MenuDeContexto`, `SemSombra.Vestir` ou, se rola, `RenderKit.Opaco` (veja "Sombra zero") |
| Tempos | abrir 230 ms (ease-out), fechar 190 ms (ease-in), troca de página 200 ms, hover 150 ms |

## Ícone do cabeçalho: sempre o da Loja

Todo painel, janela e aviso de extensão mostra no cabeçalho **o mesmo desenho** do card da Loja e de Meus Apps. O desenho mora num lugar só: `icone`, em `extensoes/catalogo.json`.

- **C#:** `PanelWindow.IconeDaLoja()`. **XAML:** `<Border x:Name="HeadIcon" Width="18" Height="18" VerticalAlignment="Center"/>`. O `AddonTheme.HeadIcons` põe o `Ui.AppIcon` da extensão ali quando a janela carrega.
- **Nunca** desenhe de novo o ícone dentro da extensão, nem use um glifo parecido: mudou o catálogo, muda em todo lugar sozinho.
- Painel aberto sem `HeadIcon` fica no registro ("ícone do cabeçalho: ..."). Fora da regra: o que mostra outra coisa de propósito (a pasta das Caixas, com a cor dela, e a escolha de janela do Picture-in-Picture, que não tem cabeçalho).

## Abrir painéis sem tela vazia, cinza ou morta (RenderKit)

- **Placa de vídeo primeiro.** `RenderKit.Modo` só escolhe o processador sem placa (nível 0/WARP) ou depois de uma falha
  real da placa (`UCEERR_*` pego pelo Utilo → `RenderKit.UsarProcessador`, registrado no log). Nunca force
  `RenderMode.SoftwareOnly` numa janela.
- **Nada aparece antes do primeiro quadro.** A janela abre escondida (DWM cloak), espera três quadros desenhados
  (`RenderKit.Revelar`) e só então aparece e anima. Se a área de trabalho trocou desde a última vez (bloqueio, UAC, Tela
  de Descanso — o Utilo conta em `RenderKit.Geracao`), a superfície é refeita ainda escondida com
  `RenderKit.RefazerSuperficie` (1 px ida e volta). **Nunca troque `RenderMode` (placa ↔ processador) para "refazer" a
  superfície:** o quadro pelo processador vira um bloco cinza chapado sobre o acrílico e cada troca deixava a superfície
  antiga presa (2,5 GB); era o painel cinza em cascata. Guarda de 400 ms em prioridade `Background`: sem
  dois quadros prontos ela espera mais (até 1,2 s) e só então registra e mostra assim mesmo (nunca fica invisível; mostrar
  antes deixava uma faixa de acrílico sem véu, a barra cinza ao abrir); a janela que falhou refaz só a própria superfície na próxima abertura (isolamento).
- **Ordem da abertura** (`PanelWindow.Revelar`): escondida, a janela já fica no lugar final, inteira dentro da tela (o WPF não desenha o que cai fora do monitor: a parte de baixo subia vazia); espera
  o conteúdo que chega depois dela (`PanelWindow.Pronta`: o papel de parede do `MicaProprio`, a foto, a página; no máximo `RenderKit.EsperaMaxima`) e a janelinha dos ícones ocultos sair; toma o foco e o
  lugar na pilha; e só então aparece. Foco ou z-order depois de aparecer era o clarão na frente da barra. Janela nova com conteúdo assíncrono define `Pronta`.
- **Atrás da barra, sempre:** descendo, o painel fica logo atrás dela mesmo quando o Windows a tirou da faixa das "sempre por cima" (`PanelWindow.AtrasDaBarra`; gravação de tela ou programa em tela cheia).
  Nunca `HWND_TOPMOST` ao fechar, nunca `Topmost = true; Topmost = false` para vir à frente: isso passa por cima da barra por um quadro. Use `RenderKit.Frente(hwnd)`.
- **Nenhuma exceção sai de um `CompositionTarget.Rendering`** (pararia o desenho do processo todo): `try` + `Falha.Registrar`.
- **`BitmapCache` só durante a animação de abrir ou trocar de página**, nunca para rolar, nunca fixo no conteúdo: a imagem em cache pode continuar mostrando a
  página antiga depois de refeita (cliques em controles invisíveis).
- Não arranque da tela o controle que está disparando o próprio evento (interruptor que refaz a página): refaça a página
  com `Dispatcher.BeginInvoke` depois do clique.
- **Estado zerado ao reabrir:** opacidade 1, transformações e recortes limpos, `IsHitTestVisible` de volta, mouse preso
  solto. Esconder no meio de uma animação/rolagem não pode deixar nada pela metade (`SmoothWheel` para sozinho).
- **Nada que espera outros programas na linha da interface.** Todas as extensões dividem a mesma linha: um
  `SystemParametersInfo(... SPIF_SENDCHANGE)`, `SendMessage` em broadcast, `SHAppBarMessage(ABM_SETPOS)` ou leitura de
  disco ali congela todos os painéis. Rode numa `Task` e só quando o valor mudou.
- Timers que redesenham coisas grandes ficam em prioridade `Background` (abaixo de `Input`), nunca `Render`.

## Início com o Windows (`src/Utilo/Inicio.cs`)

Meta: ícone, atalhos e abertura pelo segundo clique prontos primeiro; o resto depois, sem competir com o Windows entrando.

- **Quem abre:** uma tarefa agendada da própria pessoa ("Utilo - Iniciar com o Windows <SID>", gatilho no logon, sem administrador, `IgnoreNew`), que não espera a fila dos programas de inicialização. Se o
  Windows recusar, ou com "Inicialização rápida" desligada, vale a chave `Run` de sempre. **Nunca as duas.** Quem desativou o Utilo no Gerenciador de Tarefas continua sem ele, até ligar de novo pela tela.
  Tudo passa por `Inicio.Acertar`; o desinstalador e o `--limpar` usam `Inicio.Desfazer`.
- **`--background`** (e os antigos `--tray`, `--minimized`): sobe só na bandeja. Nenhuma tela, vídeo ou miniatura é criada.
- **Ordem do `RunResident`:** avisos de instância única, `CreateTray`, atalhos globais, tema; só então as extensões (`AddonHost.SubirAsync`), uma por vez e em prioridade `Background`: primeiro as `DoTeclado`, as outras
  quando a barra de tarefas existe. Memória, atualizações e catálogo ficam para 45 s depois. O registro diz "bandeja e atalhos prontos em X ms" e "extensões no ar em X ms".
- **Dormentes** (`AddonHost.Dormentes`: Faixas, Docs, PDF, Fotos, Synth, Teletexto, PiP e Conta-gotas): a DLL só carrega quando a pessoa abre. Extensão nova que não faz nada até ser aberta entra nessa lista.
- **Nada de disco ou hash na linha da interface** ao subir. Pedido que chega antes de a extensão estar pronta fica na fila (`_abrirDepois`) e abre em seguida, nunca se perde.
- **ReadyToRun** (`src/Directory.Build.props`): os pacotes saem com código já compilado; a abertura fria não espera o JIT.

## Atualização do Utilo (`Updater`, `AvisoDeAtualizacao`, `TelaCheia`)

- **Quando procura:** 20 s depois de abrir (também na bandeja, com o Windows) e a cada hora; sem internet, tenta de novo a cada 2 minutos, cinco vezes. Só com "Atualizar sozinho" ligado. Achar **não** baixa: quem decide é a pessoa.
- **Aviso:** cartão do próprio Utilo no canto de baixo, à direita, nunca a notificação do Windows. Sem som, sem tomar o foco, 8 px por dentro, sem sombra, e troca de tema aberto.
- **Nunca em cima de tela cheia:** `TelaCheia.Livre()` (o estado do Windows por `SHQueryUserNotificationState` e as janelas que cobrem a tela principal). Janela maximizada comum não conta. Com um jogo aberto o
  aviso espera; se um abre depois, ele some na hora e volta quando terminar. Aviso novo que aparece por conta própria passa por ela.
  Só o cartão do Desligar PC aparece também por cima dela: sem ele, o PC desligaria no meio de um jogo sem ninguém saber.
- **Atualizar agora:** baixa com andamento, confere e abre o instalador. **Instalar depois:** baixa e confere em silêncio; o aviso daquela versão só volta um dia depois, e o "Atualizar agora" das Configurações
  vai direto para o instalador.
- **SHA-256:** vem sempre da resposta do GitHub, nunca do disco. Confere ao baixar, ao reaproveitar o arquivo guardado (`%LocalAppData%\Utilo\Atualizacao`) e outra vez na hora de abrir, com o arquivo travado contra
  escrita até o Utilo fechar (`Integridade.AbrirConferido`). Não conferiu: não abre e apaga. Nunca enfraqueça nem pule uma dessas.

## Ditado (`src/Addons/Ditado`, `Utilo.Ditado.dll`, id `ditado`)

Extensão sem janela nem painel próprio: as opções moram só na tela dela em Meus Apps (`DitadoView`, pelo `Embed`), **nunca** nas Configurações do Utilo. O nome é só **Ditado**. O item no menu rápido e o atalho ligam e desligam.

- **Atalho** (`Entry.Atalho`): vazio de fábrica, sem sugestão. A caixa é a do Utilo (`Utilo.CaixaDeAtalho`, em `App.LigarPontes`), posta junto das opções, e por isso a linha "Atalho para abrir" não aparece (`AddonHost.AtalhoProprio`).
  Sem atalho, "Modo do atalho" fica apagado e não responde; com um, acende na hora.
- **Microfone no alto da tela** (`DitadoIndicador`): só existe ouvindo. Desce da borda de cima do monitor da janela da pessoa e assenta com um balanço leve; com voz, anel azul e luz em volta; com o mouse, vira um × que para. Nunca é
  ativado, nem no clique (`WS_EX_NOACTIVATE` e `MA_NOACTIVATE`), senão a caixa de texto perderia o cursor. Cinza-escuro nos dois temas (`cor-fixa`), sem sombra: a luz é um degradê desenhado.
- **Para sozinho:** o ×, o atalho de novo, trocar de programa, clicar fora da caixa de texto na mesma janela (`DitadoService.Olhar`, duas perguntas seguidas a cada 400 ms, só ouvindo) ou 60 s sem voz.
- **Sem caixa de texto, não grava:** `DitadoFocusDetector.TemCaixa` é perguntado antes de abrir o microfone, e o aviso é exatamente "Nenhuma caixa de texto está selecionada.". Primeiro o Win32 (`Edit`, `RichEdit`, sem somente
  leitura), depois a Automação da Interface, com limite de 2 s. Navegador e programa feito com ele só descrevem a página depois da primeira pergunta: há novas tentativas por pouco mais de 1 s. Toda pergunta sai da **mesma linha**, que
  nunca acaba (`Perguntas`): a Automação usada nas linhas emprestadas do .NET derrubava o Utilo uns 30 s depois, quando elas eram desfeitas.
- **Clique no menu rápido:** ele toma o foco. O detector guarda a última janela da pessoa (`Ultima`, pelo aviso `EVENT_SYSTEM_FOREGROUND`), a traz de volta, espera o menu acabar de fechar (`SemMenu`) e confere de novo. Do Explorador só
  contam pastas, Executar e a área de trabalho; o resto é passagem. Por causa desse aviso, o Ditado **não** entra em `Dormentes`.
- **Parado, nada:** microfone fechado (`DitadoMicrofone`, WASAPI compartilhado, bloco comum do Windows), nenhum timer e, 60 s depois do último ditado, nenhum motor na memória.
- **Motor** (`Motor/`, `Utilo.Ditado.Motor.exe`): outro processo, porque o modelo ocupa mais de 1 GB e o Utilo se reabre aos 3 GB. Só processador. É a sherpa-onnx 2.0.4 com o Parakeet TDT 0.6B v3 (fala) e o Silero (pausas).
  As configurações vão por posição de byte: trocou a versão da biblioteca, confira todas com `offsetof`. O idioma não se escolhe, ele reconhece sozinho.
- **Ao vivo** (`Motor/Frase.cs`): enquanto a pessoa fala, a frase é lida de novo a cada 0,6 s ou mais, e só sai a palavra que veio igual em **duas leituras seguidas**, nunca a última. O que já foi escrito não é apagado nem repetido: a leitura nova é
  alinhada com o que saiu, e só o resto vai. Mexeu aqui: meça em português, em tempo real, com frases de 10 a 45 s (jan/2027: 19 palavras erradas em 585, primeira palavra entre 1,3 e 5,8 s).
- **Por que não o Whisper Small:** medido em português, 9 s de fala levavam de 4 a 6 s, contra menos de 1 s do Parakeet, com mais erros (3,8 % contra 2,6 %).
- **Modelo** (`DitadoModelo`, `DitadoDownload`): 681 MB, no clique em Baixar, endereços de versão fixa e SHA-256, para `%LocalAppData%\Utilo\Ditado`. Nunca no instalador, no pacote ou no Git. As DLLs são conferidas de novo a cada abertura.
- **Escrever** (`DitadoTextInjector`), nunca pela área de transferência: numa caixa clássica (`Edit`, `RichEdit`, como a do Bloco de Notas), o pedaço inteiro por `EM_REPLACESEL`; nas outras, `SendInput` com Unicode, **uma letra por vez**. Nunca mande a
  frase num `SendInput` só: o Bloco de Notas do Windows 11 lê a letra atrasado e escrevia "ááááááágrafos", com a contagem certa e as letras trocadas. Espera a janela certa na frente, com a caixa em foco e sem Ctrl, Alt, Shift ou Win
  apertados. Sem chance em 30 s depois de parar, copia o que faltou e avisa. O que a pessoa ditou nunca vai para o registro.
- **Estilo:** Natural é o texto do modelo; Direto tira vírgulas, pontos e a maiúscula do começo das frases, e mantém acentos, "?" e números.
- **Ícone:** com o mouse em cima, as barras da voz sobem e descem e uma luz respira no balão (`VozNoIcone`, no Utilo); ao sair, voltam ao desenho parado. Conta com a ordem das camadas do catálogo.

## Filtro de datas padrão (`FiltroDeData`)

Toda tela que filtra ou escolhe datas usa `src/Addons/Shared/FiltroDeData.cs` (já no Histórico do PC e na Área de
transferência): pílula → lista curta (Todos os dias, Hoje, Ontem, Anteontem, Últimos 7/15/30 dias) + "Escolher data…",
que desliza para um calendário do mês no estilo do Windows 11 (dias com registro com pontinho, hoje com anel azul,
escolhido em azul, hover animado, roda do mouse troca o mês, sem dias futuros). Período `[De, Ate)`. A tela só reage a
`Mudou` e consulta **fora da linha da interface** (`Task.Run` + `CancellationToken`, a consulta nova cancela a velha).
Tela que só precisa **escolher um dia** usa o mesmo calendário sozinho, o `CalendarioDoMes` (com `futuro: true` quando o dia pode ser depois de hoje).

## Rotina obrigatória ao criar ou mexer numa extensão

**Visual e componentes**
- `PanelWindow` + tokens acima; cabeçalho com ícone e título centralizados na altura; cartões com no máximo 4 linhas de
  descrição; hover animado; tooltips do Utilo; rolagem `SmoothWheel`; vídeo de prévia no padrão da seção de vídeos (botão Tutorial só nas
  extensões da tabela de lá).
- Reaproveite os componentes: `FiltroDeData` (datas), gravador de atalho com Esc/clique fora para cancelar
  (`HotkeyKit`), `EvenPanel` para grades equilibradas (até 7 por linha), `PanelWindow`/`RenderKit` para abrir painéis.

- Extensão só de configuração (ex.: Scroll Suave no Explorador): `"abre": false` no catálogo e só `Embed()` na `Entry`
  (sem `Launch`/`Open`/`Options`). Assim ela não entra no menu rápido da barra, no "Painel da bandeja" nem nos favoritos;
  as opções aparecem só na tela dela em Meus Apps, e o "Ligada" do Utilo é o liga/desliga.

**Organização**
- Pasta por extensão; separar interface (`*View`), serviços (estado, arquivos, monitoramento) e interop do Windows
  (`Native`). Arquivo passando de ~600 linhas: divida. Código comum vai para `src/Addons/Shared` e é linkado.
- Listas grandes: virtualização (`VirtualizingPanel.IsVirtualizing`, `IsVirtualizingWhenGrouping`, `ScrollUnit=Pixel`)
  e páginas ("Mostrar mais").

**Ciclo de vida e desempenho**
- Dormente até ser chamado: nada de timer, gancho ou laço rodando sem uso. Ganchos (`SetWinEventHook`), timers, COM,
  DXGI e janelas nativas são soltos no `Stop`/`Dispose`, sempre.
- Disco, rede, buscas e miniaturas fora da linha da interface, com `CancellationToken`.
- Nada de `catch { }`: `Falha.Registrar(ex)` (limitado por local e por minuto).
- Sobreviver a: reinício do Explorer (`TaskbarCreated`), troca de DPI/monitor, suspensão/bloqueio, tema claro/escuro.
- Migração de configuração com número de versão (`Versao`) e testada a partir do formato antigo.

**Antibugs (o que já deu errado)**
- Janela de escolher arquivo que abre de novo ao fechar → um `Button` dentro de outro `Button`: o `Click` do de dentro sobe para o de fora. Numa área inteira clicável (`ZonaDeSoltar`), o "botão" de
  dentro é só uma `Border` pintada. Trava de reentrada não resolve sozinha, porque o segundo clique só chega depois que a primeira janela fechou.
- Painel vazio/escuro com botões funcionando → apareceu antes do primeiro quadro ou com superfície perdida (use `RenderKit`).
- Cinza ao abrir → mostrou antes de desenhar; não force processador.
- Painel visível mas sem clique/rolagem → linha da interface ocupada (broadcast, Render-priority) ou conteúdo com
  `IsHitTestVisible=false` preso.
- Lista suspensa travando → `DropShadowEffect` em popup transparente, consulta na linha da interface, lista sem virtualizar.
- Lista virtualizada com todas as linhas vivas → `ScrollViewer.SetCanContentScroll(lista, true)` tem de vir no construtor da tela. Ligado no `Loaded`, quem já
  tinha itens criava todos (800 linhas em vez de 12).
- Rolagem aos trancos numa lista com ícones → `Popup` com `AllowsTransparency`: a cada quadro o WPF copia a lista inteira da placa para a
  memória. Use popup opaco revelado por `RenderKit.Revelar`, ícones em `Linear` e nunca refaça a lista no meio da rolagem.
- Efeito do Clima por cima de painéis → toda janela flutuante (ferramenta/popup sem título, sempre por cima) de qualquer
  programa fica acima do efeito.
- Laços que nunca param, ganchos não soltos, migração de configuração quebrada.

## Tecnologia: avaliação honesta (dez/2026)

| | WPF/.NET 10 (atual) | WinUI 3 / Windows App SDK | C++/Win32 + DirectComposition | Rust (windows-rs) |
|---|---|---|---|---|
| Mica/Acrílico nativos | via DWM (`DWMSBT_*`), funciona bem | nativo e mais fácil | via DWM, tudo manual | via DWM, tudo manual |
| Estabilidade de desenho | boa se o ciclo de mostrar/esconder for cuidado (RenderKit) | boa; janelas sem foco/ferramenta ainda dão trabalho | a melhor, controle total | a melhor, controle total |
| Memória/abertura | ~40 MB parado, abre rápido | parecido ou maior | mínima | mínima |
| Overlay na GPU e ganchos do shell | Vortice (D2D/D3D11/DComp) + P/Invoke resolvem | igual (mesmo P/Invoke) | natural | natural |
| Velocidade de desenvolvimento | alta (todo o Utilo já está aqui) | média (reescrever as telas) | baixa | baixa/média |

**Veredito:** ficar em C#/.NET com WPF. Os bugs de painel vazio, cinza e travado vieram do ciclo de vida das janelas e de
chamadas bloqueantes na linha da interface, não da linguagem — corrigidos na raiz (RenderKit, tarefas de fundo).
Reescrever tudo em WinUI 3 trocaria um conjunto conhecido de limitações por outro (janelas de ferramenta, sempre por
cima e sem foco são mais difíceis lá). Módulos nativos só onde já fazem sentido e já existem: o efeito do Clima direto na
GPU (Vortice/D2D/DComp), as extensões do Explorer em C++ (`shell/`) e o protetor de tela em C. Se no futuro algum
subsistema precisar de latência ou memória mínimas (overlay, ganchos globais), isolar só ele num processo/DLL nativo.

## Drivers da VB-Audio (VB-CABLE e HI-FI Cable)

- O Utilo **não** tem driver próprio: só usa os da VB-Audio, sem alterar os pacotes e sempre com o nome da VB-Audio à vista
  (gratuitos para o usuário final, com doação).
- O instalador do Utilo (`installer/utilo.nsi`) **não** traz, não oferece e não pergunta sobre eles. Quem cuida é a tela **Preparar o
  Utilo Sound** (`HubSound.cs`), que é o diálogo do Hub (`HubWindow.Dialogo`, o mesmo de "Excluir extensão"): aparece ao instalar ou
  ligar o Utilo Sound, só se faltar algum driver, e pelos botões da mesa (`Utilo.PrepararSom`). Cada driver é detectado sozinho e só
  baixa no clique em Instalar. Recusar o UAC, ficar sem internet ou falhar **nunca** impede o Utilo Sound de abrir.
- Instalação só por `CaboVirtual.Instalar` (`src/Addons/Shared/CaboVirtual.cs`): baixa do site oficial, confere hash ou assinatura,
  pede o UAC, espera o aparelho aparecer e devolve o que era padrão no Windows. O VB-CABLE roda com `-i -h`; o HI-FI Cable abre a
  janela da própria VB-Audio, **sem argumentos** (não há modo silencioso conhecido), e pede para **reiniciar o PC**.
- ARM64: o VB-CABLE tem versão; o HI-FI Cable não, e a tela diz isso e indica "Todo o áudio do PC (WASAPI)".
- Medidor de saída: `MedidorFisico` (`IAudioMeterInformation`) só lê com o painel visível, em linha própria, e solta os
  objetos COM ao esconder, trocar ou perder o aparelho.

## Erros

- Nada de `catch { }` mudo. Registre com `global::Utilo.Addons.Falha.Registrar(ex)` (dedup por local, limite global; vai para
  `%LocalAppData%\Utilo\logs`). Prefira capturar o tipo de exceção esperado.

## Versões e lançamentos

- **Nenhum instalador sai desatualizado**, nem de teste nem de lançamento. Antes de compilar, junte a `main` e todo PR aberto com trabalho já entregue ao Kevin, e compare os ids do `catalogo.json` com os do último
  instalador de teste: extensão que estava lá e não está aqui é erro. O que ficar de fora de propósito é dito a ele antes. (Jan/2027: um teste feito só a partir da `main` tirou o Gamepad e o Teletexto do PC dele.)
- Não troque o número da versão nem publique release no GitHub antes do Kevin confirmar que testou e funcionou no PC dele.
- Toda versão lançada ganha notas de atualização (corrigido, adicionado, visual) no histórico do app (`CHANGELOG.md`) e no GitHub.
- Entrega de teste: instalador `.exe` na pasta Downloads do Kevin, **com menos de 20 MB** (`./build.sh --teste NOME.exe --leve`). Ele já tem todas as extensões no PC, e o instalador leve não mexe nelas; instalador pesado é erro
  de empacotamento. Confira antes, na pasta `%LocalAppData%\Utilo\Complementos` dele, se as cópias são as últimas. Uma extensão que está no PC e ainda não foi publicada aparece normalmente, sem "Atualizar" (`Addon.SoNoPc`).

## Loja: uma vitrine por seção (`Vitrine.cs`, `HubStore.cs`)

- **Cada seção é uma vitrine**, nunca a grade de cards pequenos: 420 px de altura, texto à esquerda e vídeo à direita, da metade do cartão até perto da borda. **Recomendados** tem 504 px, o vídeo à
  esquerda e **mais da metade** da largura para ele (até 62 %). O app anterior e o próximo espiam 26 px, **um de cada lado**, e só esses três existem na tela.
- **Títulos:** 12 px até a vitrine, em todas as seções (`EmbaixoDoTitulo`), também em **Recomendados**. Só o dele fica no centro da vitrine, junto com o ícone; os outros, à esquerda.
- **Vídeo com cantos de 24 px** (`RaioDoVideo`, também no ampliado): é a única exceção ao raio 8. Com o mouse em cima, **nunca um contorno branco**: só um contorno preto fino e macio (quatro riscos de 1 px cada
  vez mais fracos, sem `Effect`), que aparece em 150 ms e some ao sair.
- **Sem setas** (o Kevin tirou). Troca pelo clique em quem espia, pelas bolinhas e **sozinha** a cada 10 s, só na vitrine ativa; com o mouse em cima, espera. Bolinhas e botões ficam rente à borda de baixo.
- **Uma vitrine ativa por vez** (`HubWindow.EscolherVitrine`): a que está sob o mouse ou, sem ele, a mais perto do meio, com pelo menos metade à vista. Só ela toca vídeo e tem relógio. Loja fechada, janela
  minimizada ou escondida e vídeo ampliado: nenhuma.
- **Luz de fundo** (`Quadro.Luz`, `CorDoVideo.cs`): a cor dominante sai da **capa** do vídeo, não dos quadros dele, e é amaciada antes de usar. É o primeiro desenho da vitrine, então fica atrás do vídeo, do
  card que espia e do texto; é mais forte para o lado do texto e quase nada nos outros. É um degradê, nunca sombra nem `Effect`.
- **Luz de Recomendados** (`LuzViva`, `Pulsar`): mais forte, com as cores da esquerda, do meio e da direita do vídeo, e acompanha o que passa nele, uma cor por segundo, a 20 quadros, só na vitrine ativa. As cores
  ficam em `src/Utilo/VideoColors.txt`, nunca lidas do vídeo na hora. **Mudou um vídeo de prévia:** `dotnet run --project tools/loja/confere.csproj -- cores` (precisa do ffmpeg).
- **Botões** (`InstallArea`): Instalar ou Atualizar; instalada, **Abrir** se ela abre algo e **Configurações** se não abre (`SoConfiguracoes`), que vai para a tela dela em Meus Apps, e Voltar devolve à Loja no mesmo
  lugar. Nunca um "Instalado" parado. A estrela de favorito não aparece em quem não tem o que abrir.
- **Descrição** (`detalhes`, em `extensoes/catalogo.json`): uma ou duas frases, tópicos curtos em linhas que começam com "• " e, se preciso, um aviso no fim. Diga só o que o app faz de verdade. O que não cabe
  some em linhas inteiras (`Paragrafos`), nunca cortado no meio. As versões já instaladas leem o mesmo texto.
- Mexeu na cor ou no formato das descrições: `dotnet run --project tools/loja/confere.csproj`.

## Vídeos de prévia da Loja (vitrines e cabeçalho da extensão)

> Escopo: vale **só** para os vídeos curtos que aparecem dentro do Utilo (vitrines da Loja e cabeçalho da tela da
> extensão, em `installer/videos/<id>.mp4` + `<id>.jpg`). **Não** vale para os vídeos de redes sociais e de divulgação, que
> seguem outro formato.

- **Só depois do ok do Kevin:** prévia e tutorial são os últimos a ser feitos, quando ele disser que o app está estável (ou pedir). Até lá a extensão
  sai sem eles: a vitrine mostra o ícone e o botão Tutorial nem aparece.
- Direto ao ponto: o vídeo já começa mostrando a função principal. Nada de abrir menus, configurações ou painéis de opções antes, a não ser que o
  painel seja a própria função (o do Clima na Tela, por exemplo).
- Só as funções principais, uma ideia por trecho, com a legenda curta em pílula embaixo, em português natural. Visual escuro do Windows 11.
- Enquadramento igual em todos: área de trabalho 1280x720 desenhada por `tools/videos/cenas.html` (`node render.js <cena>
  <pasta> 30`), exportada em 960x540, 30 fps, H.264 CRF 28, yuv420p, `+faststart`, sem áudio.
- **Ditado** (`SC.previa_ditado`, em `previas.js`): desenhado, porque na tela ele é só o círculo e o texto. As medidas e os tempos são os do `DitadoIndicador.cs`: mudou lá, grave de novo (`previas.sh ditado <pasta vazia> 5`).
- Ritmo: de 4 a 10 s, em loop sem salto (o último quadro emenda no primeiro). Arquivo compacto, de preferência até ~350 KB.
- **Docs, PDF, Fotos, RGB, Record, Synth, Gamepad, Brilho e Tela, Desligar PC e Teletexto** (`tools/videos/previas.js`): feitos com as telas de verdade, gravadas do programa, pelo mesmo motor dos tutoriais no modo `previa`. `previas.sh` grava, dissolve o fim no
  começo e tira a capa. São outros vídeos, de 10 s e sem som: nunca use o tutorial, nem um pedaço dele, na Loja.
- Toda extensão do catálogo tem `<id>.mp4` e `<id>.jpg`. Sem eles, a vitrine mostra só o ícone sobre a cor da extensão.
- A capa (`.jpg`, 960x540, nunca quadrada) é um quadro do próprio vídeo em que a função já está na tela. É dela que sai a cor da luz de fundo.
- **Topo das configurações:** a faixa é mais larga que 16:9 e corta o vídeo pelo alto. Se o principal fica embaixo (a neve na barra do Clima, os widgets da Tela de Descanso), diga em
  `ConfigView` quanto do fim fica de fora (`Enquadrar`) e confira nas duas larguras da janela.
- **Quem toca é sempre a `VideoDePrevia`** (`src/Utilo/VideoDePrevia.cs`), nunca um `MediaElement` solto: `Tocar()` abre o arquivo só na hora e `Soltar()` para, fecha e
  solta o decodificador, com a capa de volta no lugar. Um vídeo por vez: o da vitrine ativa (veja "Loja") ou o ampliado. Trocar de
  aba, sair da tela, minimizar ou esconder o Utilo solta. Pausar não basta: o decodificador e a memória dele continuam presos.

## Vídeos de tutorial (botão Tutorial)

- **Sem narração.** Só texto na tela e uma música calma e baixa, composta por código (`tools/videos/tutorial-musica.py` e `tutorial-sound.py`), diferente em cada tutorial.
- **Uma ideia por capítulo:** título curto e uma ou duas frases em português natural, com as palavras que estão nos botões. O que se explica fica claro e o resto escurece.
- **Tempo de leitura:** `máximo(6 s, letras / 15 + 2,4 s)`, contando título e texto. Ninguém pode precisar pausar para ler. Texto novo não muda essa conta: divida o capítulo.
- **Moldura flutuando:** a janela sobe e desce de leve (6 px, volta de 5,2 s) durante a leitura, com o mesmo fundo dos outros vídeos.
- **Telas de verdade:** as imagens saem do próprio programa em 2x, com o lugar de cada botão num `.json`; nada de tela redesenhada à mão. O roteiro fica em
  `tools/videos/tutorial-<id>.js`, o motor em `tutorial-telas.js`, e a gravação em `node render-tutorial.js tutorial_<id> <telas> <quadros> 30`. O do Sound é mais antigo e tem a cena desenhada
  (`tutorial-sound.js`). Exemplos só com dados inventados, fotos livres e nenhuma pessoa real.
  O que se mexe na tela (as luzes do RGB) é gravado quadro a quadro com o relógio do programa parado e andando de quadro em quadro: `nome_001.jpg`, `nome_002.jpg`… e um só `nome_001.json`.
- **Arquivo:** `installer/tutoriais/<id>-tutorial.mp4`, 1280x720, 30 fps, H.264 CRF 28, yuv420p, AAC 128 kb/s, `+faststart`, música por volta de −20 LUFS. Vai no **pacote da extensão**, ao lado da
  DLL (`None Include` no `.csproj`): só baixa quem usa o app, e o instalador do Utilo não cresce. O do Sound é o único que continua em `installer/videos`, com o Utilo, porque é onde as
  versões já instaladas o procuram.
- **Botão só onde precisa** (`Tutorial.Botao`, `src/Addons/Sound/Tutorial.cs`): ele só aparece se o arquivo existir, então não há botão morto. `Tutorial.Soltar` para, fecha e solta o vídeo ao
  sair dele, com Esc e quando a janela se esconde. Nada é aberto no início do Windows.

| Tem Tutorial | Não tem, de propósito |
|---|---|
| Utilo Sound, Utilo PDF, Utilo Docs, Utilo Fotos, Utilo RGB, Utilo Record, Utilo Synth e Utilo Gamepad (os dois últimos com um guia ilustrado, sem vídeo) | Utilo Faixas (a tela se explica sozinha) e todas as outras, que são simples |

- **Demonstrações pequenas no lugar do tutorial:** o "Botão de opção (i)" do PDF (`RadioDemo.cs`) e as prévias de máscara do Fotos (`MaskPreviews.cs`) são desenhadas em vetores, só existem com o
  mouse em cima e param ao sair. Dúvida de um botão só resolve-se assim, não com vídeo.
- Mudou uma tela que aparece num tutorial: o vídeo daquele app precisa ser refeito.

## Model & Effort Advisory

The default workflow uses **Sonnet + Médio** for routine work. You cannot switch your own model or reasoning effort — NEVER claim, promise, or imply that you changed them. Only the user can switch them manually in the UI.

### When to Warn (BEFORE making edits)
Pause before editing files and warn me when a task clearly involves ANY of these:
- Graphics/GPU/compositor/blur pipeline rewrites, or cascading shared-host/rendering bugs (e.g., WPF/Direct2D/Direct3D/Skia/overlay z-order issues)
- Low-level Windows internals: Win32/P/Invoke, DWM, COM shell extensions (`IExplorerCommand`, sparse package/MSIX), raw volume/disk readers, or lock-screen/Winlogon APIs
- Hard concurrency issues, UI-thread deadlocks, memory leaks, or silent state corruption
- Broad refactoring touching roughly 10+ files or altering core architecture/interfaces across the repository
- A second consecutive failed attempt on the exact same bug or build error

### Exact Alert Format (in Brazilian Portuguese)
Output only this short warning and wait for confirmation (either that I switched or that I tell you "continuar"):
> Recomendo trocar manualmente este Thread para Opus + Alto antes de continuar (motivo: <motivo curto>). Se preferir seguir no modelo atual, responda "continuar".

Only mention **Extra/Máximo** or **Ultracode** for rare full-repo audits or massive migrations — never for normal features or bug fixes.

### When NOT to Warn (stay quiet and proceed)
Do NOT trigger this alert for normal UI tweaks, padding/alignment/spacing, icons, hover transitions, strings/translations, simple toggles/settings, documentation, or straightforward single-file bugs. Do NOT repeat the alert on the same task after I already replied "continuar".

### Reminder After Heavy Tasks
When a task that triggered the warning is completed and verified, finish your response with one short line:
> Tarefa complexa concluída: se quiser economizar créditos, já pode voltar este Thread para Sonnet + Médio.
