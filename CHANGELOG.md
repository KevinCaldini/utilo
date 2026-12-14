# Notas de atualização do Utilo

## 1.3.1
- Correção: em uma situação rara, ao abrir a tela principal, o Utilo chegava a reservar dezenas de GB de memória e deixava o PC lento. Agora ele vigia a própria memória: se passar de 3 GB, reabre sozinho na bandeja em poucos segundos e devolve a memória, e anota o que estava aberto para a causa ser corrigida de vez.
- Lembretes 1.0.1: o sino e a voz tocam direto na saída de som escolhida, sem passar pelo sistema de voz antigo do Windows.

## 1.3.0
- Nova extensão "Lembretes": crie lembretes com título, mensagem, data e um intervalo de horário. Pode repetir todo dia ou em dias da semana escolhidos, e toca uma vez dentro do intervalo, mesmo se o PC ligar depois do início. Chega como notificação do Windows e, no "Não incomodar", o Utilo mostra o próprio aviso no canto, com "Adiar 10 min". Também pode ler a mensagem em voz alta, com voz masculina natural (Faber, Cadu ou Jeff), na saída de som que você escolher. Antes da voz toca um sino curto.
- Horário em roleta, como o do Windows 11: gira com a roda do mouse (acelera quando você gira rápido), arrastando ou pelas setinhas.
- Ícones animados: os ícones das extensões se mexem ao passar o mouse (na bandeja, nos favoritos da barra lateral e em Meus Apps).
- Atualização automática: o Utilo procura versões novas a cada hora. As extensões se atualizam sozinhas, e as que estiverem abertas entram quando o PC ficar parado.
- Correção: no carrossel da Loja, a transição dos cards dos lados não aparecia com a janela menor.
- Visual: o primeiro ícone da barra lateral agora fica alinhado com a borda de cima do conteúdo.

## 1.2.1
- Correção: o painel do Microfone abria estreito, com o volume sumido e os nomes das entradas cortados. Agora ele abre sempre na largura certa.

## 1.2.0
- O Utilo virou uma loja de apps: tela principal com Loja, Meus Apps, favoritos na barra lateral, Configurações e Sobre. Cada extensão tem capa, vídeo, tamanho e o botão Abrir.
- A Loja abre com os Recomendados em carrossel, a seção "Atualizações disponíveis" quando tem versão nova de alguma extensão e a lista com todos os apps.
- Cada extensão agora tem versão própria e se atualiza sozinha, sem precisar de um Utilo novo. O botão de atualizar fica pequeno, ao lado da estrela, em Meus Apps.
- Painel rápido no ícone do Utilo perto do relógio: um clique mostra os apps em acrílico, como o menu da setinha do Windows. Em Configurações dá para escolher entre ajustar automaticamente ou usar a largura máxima da tela.
- Nova extensão "Histórico do PC" (Windows + H): o que foi criado, baixado, renomeado, movido ou apagado, com busca que lê o texto das imagens. Arquivos do sistema ficam escondidos, com a opção "Exibição avançada" para mostrar tudo.
- Nova extensão "Prateleira": chacoalhe o mouse arrastando um arquivo e guarde arquivos, prints, links e textos para depois.
- Nova extensão "Notas em arquivos e pastas": deixe um recado em qualquer arquivo ou pasta, com prazo e aviso no dia.
- Nova extensão "Cartão do arquivo": tipo, tamanho, autor, nota e de onde veio ao parar o mouse em cima.
- Nova extensão "Conta-gotas e paletas": captura a cor exata ou a cor inteligente de uma área e organiza em pastas, com HEX, RGB, HSL, CMYK, .NET e CSS.
- Nova extensão "Colagem inteligente": o Ctrl+V se adapta ao programa (texto limpo, formatado ou em colunas na planilha).
- Nova extensão "PiP de qualquer janela": recorte um pedaço de qualquer programa e deixe flutuando por cima de tudo, ao vivo. Na área de trabalho aparece um aviso dizendo que não dá.
- Nova extensão "Pastas": pastas na grade de ícones da área de trabalho (1x1, 2x2 ou 3x3) com atalhos clicáveis.
- Nova extensão "Tempo Reverso" (Ctrl+Shift+T): reabra programas, janelas e pastas que fechou, veja notificações dispensadas e desfaça arquivos renomeados, movidos ou apagados.
- Atalhos de texto: colchetes [] no texto são preenchidos, na ordem, pelas palavras digitadas depois do código.
- Microfone redesenhado: título com engrenagem, volume com o nível da voz ao vivo e a lista de entradas em cards.
- Tema claro e escuro em tudo, inclusive nas telas das extensões, seguindo o Windows ou a sua escolha.
- Visual: ícones novos e coloridos para cada extensão (também no cabeçalho de cada uma), menu do botão direito na bandeja no estilo do Windows 11, dicas que aparecem em 0,3 s, rolagem suave em todas as telas e animação de entrada nas janelas.
- Correção: o volume do microfone não muda mais sozinho ao abrir o painel.
- Correção: o Tempo Reverso não pode mais ser arrastado pela tela e não mostra janelas repetidas.
- Correção: o Utilo não rouba mais o foco quando o tema do Windows muda.

## 1.1.0
- Novo complemento "Histórico da área de transferência": guarda tudo o que você copia (texto, links, imagens e arquivos), mesmo depois de desligar o PC.
- Windows + V abre o histórico do Utilo no lugar do histórico do Windows (dá para desligar na engrenagem dele).
- No histórico: pesquisa, filtros por tipo (Tudo, Texto, Links, Imagens, Arquivos), filtro por dia, itens fixados, botão de copiar e clique no item para colar direto no campo onde você estava digitando.
- Na engrenagem do histórico: escolha por quanto tempo guardar (1 semana, 2 semanas, 30, 60, 90 dias ou para sempre) e limpe o histórico (os fixados ficam).
- Novo complemento "Atalhos de texto": digite um código como /mcd em qualquer programa e ele vira o texto salvo, com a formatação exata (espaços, linhas em branco e tabulação) e uma imagem, se tiver. O que estava copiado volta sozinho.
- Nos atalhos: lista com prévia do texto, pesquisa, botão + para criar, rascunho automático quando você sai sem salvar (some depois de 24 horas) e confirmação antes de apagar.
- Na engrenagem dos atalhos: escolha os programas onde os atalhos não funcionam.
- Os dois ficam no topo da tela do Utilo; clicando no card, a tela deles abre no mesmo lugar e do mesmo tamanho, com a seta para voltar.

## 1.0.1
- Engrenagem no painel do Utilo com as configurações.
- "Procurar atualizações": confere no GitHub se tem versão nova, baixa e instala com um clique. O Utilo abre de novo sozinho no fim.
- "Atualizar sozinho" (vem ligado): o Utilo procura versões novas sem atrapalhar e avisa com uma notificação quando estiver pronta.
- "Iniciar com o Windows": agora dá para ligar ou desligar.

## 1.0.0
- Primeira versão: clique com o botão direito em um arquivo ou pasta e escolha "Quem está usando?" para ver quais programas estão segurando ele.
- Um clique fecha o programa, como se fosse no X. Se ele não fechar (por exemplo, perguntando se quer salvar), aparece o botão "Forçar".
- Também mostra serviços do Windows, o Explorador de Arquivos e terminais abertos dentro da pasta, com o botão certo para cada um.
- "Fechar todos" quando tem mais de um programa segurando.
- Funciona com vários arquivos e pastas selecionados de uma vez.
- O Utilo fica rodando com um ícone que já nasce dentro da setinha dos ícones ocultos, perto do relógio. Clicando nele abre uma tela só, com tudo em cards e um botão para ligar ou desligar cada função.
- Quando o Windows avisar "Arquivo em Uso" ou "Pasta em Uso" ao apagar, mover ou renomear, o Utilo aparece do lado do aviso mostrando quem está usando. Fechando o programa por ali, ele já aperta "Tentar Novamente" sozinho.
- Complementos opcionais, baixados só quando você ativa: "Espiar com a barra de espaço", "Colar print como arquivo", "Cópia confiável" (Ctrl+Shift+V numa pasta: pausar, continuar, pular o que deu erro e conferir no fim) e "Microfone na barra de tarefas" (ícone de microfone preenchido com engrenagem perto do relógio, separado do ícone do Utilo, com volume, mudo e troca da entrada de áudio).
- Visual igual ao do Vitals: fundo acrílico escuro do Windows 11, painéis que sobem da barra de tarefas, cards com borda fina e rolagem suave.
