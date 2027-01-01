using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>Um ícone de perfil. A identidade é o que fica gravado: não renomeie.</summary>
    sealed record Desenho(string Id, string Nome, string Busca, string Linhas);

    /// <summary>
    /// Os ícones dos perfis, em vetores: nenhum depende de uma fonte do Windows, então nunca aparece um quadradinho no lugar. São traços numa área de 24 x 24.
    /// Quase todos vêm do Lucide (licença ISC, em LICENCAS.txt); o da corrida é daqui.
    /// </summary>
    static class Desenhos
    {
        public const string Padrao = "power";

        public static readonly (string Nome, Desenho[] Itens)[] Grupos =
        {
            ("Casa e cozinha", new Desenho[]
            {
                new("panela", "Panela", "cozinha comida almoço jantar fogão", "M2 12 h20 M20 12 v8 a2 2 0 0 1 -2 2 H6 a2 2 0 0 1 -2 -2 v-8 M4 8 l16 -4 M8.86 6.78 l-0.45 -1.81 a2 2 0 0 1 1.45 -2.43 l1.94 -0.48 a2 2 0 0 1 2.43 1.46 l0.45 1.8"),
                new("talher", "Talheres", "comida restaurante almoço jantar", "M3 2 v7 c0 1.1 0.9 2 2 2 h4 a2 2 0 0 0 2 -2 V2 M7 2 v20 M21 15 V2 a5 5 0 0 0 -5 5 v6 c0 1.1 0.9 2 2 2 Z m0 0 v7"),
                new("cafe", "Café", "xícara pausa manhã", "M10 2 v2 M14 2 v2 M16 8 a1 1 0 0 1 1 1 v8 a4 4 0 0 1 -4 4 H7 a4 4 0 0 1 -4 -4 V9 a1 1 0 0 1 1 -1 h14 a4 4 0 1 1 0 8 h-1 M6 2 v2"),
                new("limpeza", "Limpeza", "vassoura faxina escova", "M16 22 l-1 -4 M19 14 a1 1 0 0 0 1 -1 v-1 a2 2 0 0 0 -2 -2 h-3 a1 1 0 0 1 -1 -1 V4 a2 2 0 0 0 -4 0 v5 a1 1 0 0 1 -1 1 H6 a2 2 0 0 0 -2 2 v1 a1 1 0 0 0 1 1 M19 14 H5 l-1.973 6.767 A1 1 0 0 0 4 22 h16 a1 1 0 0 0 0.973 -1.233 Z M8 22 l1 -4"),
                new("casa", "Casa", "lar home", "M15 21 v-8 a1 1 0 0 0 -1 -1 h-4 a1 1 0 0 0 -1 1 v8 M3 10 a2 2 0 0 1 0.709 -1.528 l7 -6 a2 2 0 0 1 2.582 0 l7 6 A2 2 0 0 1 21 10 v9 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 Z"),
                new("cama", "Cama", "dormir sono quarto", "M2 4 v16 M2 8 h18 a2 2 0 0 1 2 2 v10 M2 17 h20 M6 8 v9"),
                new("lua", "Lua", "noite dormir madrugada", "M20.985 12.486 a9 9 0 1 1 -9.473 -9.472 c0.405 -0.022 0.617 0.46 0.402 0.803 a6 6 0 0 0 8.268 8.268 c0.344 -0.215 0.825 -0.004 0.803 0.401"),
                new("sofa", "Sofá", "sala descanso", "M20 9 V6 a2 2 0 0 0 -2 -2 H6 a2 2 0 0 0 -2 2 v3 M2 16 a2 2 0 0 0 2 2 h16 a2 2 0 0 0 2 -2 v-5 a2 2 0 0 0 -4 0 v1.5 a0.5 0.5 0 0 1 -0.5 0.5 h-11 a0.5 0.5 0 0 1 -0.5 -0.5 V11 a2 2 0 0 0 -4 0 Z M4 18 v2 M20 18 v2 M12 4 v9"),
                new("abajur", "Abajur", "luz quarto lâmpada", "M12 12 v6 M4.077 10.615 A1 1 0 0 0 5 12 h14 a1 1 0 0 0 0.923 -1.385 l-3.077 -7.384 A2 2 0 0 0 15 2 H9 a2 2 0 0 0 -1.846 1.23 Z M8 20 a2 2 0 0 1 2 -2 h4 a2 2 0 0 1 2 2 v1 a1 1 0 0 1 -1 1 H9 a1 1 0 0 1 -1 -1 Z"),
                new("banho", "Banho", "chuveiro banheiro", "M4 4 l2.5 2.5 M13.5 6.5 a4.95 4.95 0 0 0 -7 7 M15 5 L5 15 M14 17 v0.01 M10 16 v0.01 M13 13 v0.01 M16 10 v0.01 M11 20 v0.01 M17 14 v0.01 M20 11 v0.01"),
            }),
            ("Trabalho e estudo", new Desenho[]
            {
                new("maleta", "Maleta", "trabalho emprego turno", "M16 20 V4 a2 2 0 0 0 -2 -2 h-4 a2 2 0 0 0 -2 2 v16 M4 6 H20 A2 2 0 0 1 22 8 V18 A2 2 0 0 1 20 20 H4 A2 2 0 0 1 2 18 V8 A2 2 0 0 1 4 6 Z"),
                new("notebook", "Notebook", "computador laptop pc", "M18 5 a2 2 0 0 1 2 2 v8.526 a2 2 0 0 0 0.212 0.897 l1.068 2.127 a1 1 0 0 1 -0.9 1.45 H3.62 a1 1 0 0 1 -0.9 -1.45 l1.068 -2.127 A2 2 0 0 0 4 15.526 V7 a2 2 0 0 1 2 -2 Z M20.054 15.987 H3.946"),
                new("codigo", "Código", "programar desenvolvimento", "M16 18 l6 -6 l-6 -6 M8 6 l-6 6 l6 6"),
                new("livro", "Livro", "leitura estudo ler", "M12 5 v16 M20.001 19 A2 2 0 0 0 22 17 V5 a2 2 0 0 0 -1.999 -2 L16 3.002 A5 5 0 0 0 12 5 a5 5 0 0 0 -4 -2 H4 a2 2 0 0 0 -2 2 v12 a2 2 0 0 0 1.999 2 H8 a5 5 0 0 1 4 2 a5 5 0 0 1 4 -2 Z"),
                new("diploma", "Diploma", "formatura faculdade escola aula", "M21.42 10.922 a1 1 0 0 0 -0.019 -1.838 L12.83 5.18 a2 2 0 0 0 -1.66 0 L2.6 9.08 a1 1 0 0 0 0 1.832 l8.57 3.908 a2 2 0 0 0 1.66 0 Z M22 10 v6 M6 12.5 V16 a6 3 0 0 0 12 0 v-3.5"),
                new("relogio", "Relógio", "hora horário tempo", "M2 12 A10 10 0 1 1 22 12 A10 10 0 1 1 2 12 Z M12 6 v6 l4 2"),
                new("calendario", "Calendário", "data agenda dia", "M8 2 v3 M16 2 v3 M5 3 H19 A2 2 0 0 1 21 5 V19 A2 2 0 0 1 19 21 H5 A2 2 0 0 1 3 19 V5 A2 2 0 0 1 5 3 Z M3 9 h18"),
                new("escritorio", "Escritório", "prédio empresa trabalho", "M10 12 h4 M10 8 h4 M14 21 v-3 a2 2 0 0 0 -4 0 v3 M6 10 H4 a2 2 0 0 0 -2 2 v7 a2 2 0 0 0 2 2 h16 a2 2 0 0 0 2 -2 V9 a2 2 0 0 0 -2 -2 h-2 M6 21 V5 a2 2 0 0 1 2 -2 h8 a2 2 0 0 1 2 2 v16"),
                new("lapis", "Lápis", "escrever estudo desenho", "M21.174 6.812 a1 1 0 0 0 -3.986 -3.987 L3.842 16.174 a2 2 0 0 0 -0.5 0.83 l-1.321 4.352 a0.5 0.5 0 0 0 0.623 0.622 l4.353 -1.32 a2 2 0 0 0 0.83 -0.497 Z M15 5 l4 4"),
                new("monitor", "Monitor", "tela computador pc", "M4 3 H20 A2 2 0 0 1 22 5 V15 A2 2 0 0 1 20 17 H4 A2 2 0 0 1 2 15 V5 A2 2 0 0 1 4 3 Z M8 21 L16 21 M12 17 L12 21"),
            }),
            ("Saúde e esportes", new Desenho[]
            {
                new("haltere", "Academia", "haltere musculação treino peso", "M17.596 12.768 a2 2 0 1 0 2.829 -2.829 l-1.768 -1.767 a2 2 0 0 0 2.828 -2.829 l-2.828 -2.828 a2 2 0 0 0 -2.829 2.828 l-1.767 -1.768 a2 2 0 1 0 -2.829 2.829 Z M2.5 21.5 l1.4 -1.4 M20.1 3.9 l1.4 -1.4 M5.343 21.485 a2 2 0 1 0 2.829 -2.828 l1.767 1.768 a2 2 0 1 0 2.829 -2.829 l-6.364 -6.364 a2 2 0 1 0 -2.829 2.829 l1.768 1.767 a2 2 0 0 0 -2.828 2.829 Z M9.6 14.4 l4.8 -4.8"),
                new("natacao", "Natação", "onda piscina água mar", "M2 12 q2.5 2 5 0 t5 0 t5 0 t5 0 M2 19 q2.5 2 5 0 t5 0 t5 0 t5 0 M2 5 q2.5 2 5 0 t5 0 t5 0 t5 0"),
                new("corrida", "Corrida", "correr treino esporte", "M13.5 4 A2 2 0 1 1 17.5 4 A2 2 0 1 1 13.5 4 Z M4.5 11 L7.5 7.5 L12.5 8 L9.5 13.5 L14 16.5 L12.5 21.5 M12.5 8 L15 11.5 H19 M9 14.5 L7.5 17.5 H3"),
                new("bicicleta", "Bicicleta", "bike pedal ciclismo", "M12 17.5 v-2.672 a2 2 0 0 0 -0.586 -1.414 l-2.006 -2.006 a0.5 0.5 0 0 1 0.053 -0.754 l3.116 -2.337 a0.5 0.5 0 0 1 0.716 0.123 l1.113 1.67 a2 2 0 0 0 1.664 0.89 H17 M15 5 A1 1 0 1 1 17 5 A1 1 0 1 1 15 5 Z M15 17.5 A3.5 3.5 0 1 1 22 17.5 A3.5 3.5 0 1 1 15 17.5 Z M2 17.5 A3.5 3.5 0 1 1 9 17.5 A3.5 3.5 0 1 1 2 17.5 Z"),
                new("coracao", "Coração", "saúde amor", "M2 9.5 a5.5 5.5 0 0 1 9.591 -3.676 a0.56 0.56 0 0 0 0.818 0 A5.49 5.49 0 0 1 22 9.5 c0 2.29 -1.5 4 -3 5.5 l-5.492 5.313 a2 2 0 0 1 -3 0.019 L5 15 c-1.5 -1.5 -3 -3.2 -3 -5.5"),
                new("caminhada", "Caminhada", "passos andar pegadas", "M4 16 v-2.38 C4 11.5 2.97 10.5 3 8 c0.03 -2.72 1.49 -6 4.5 -6 C9.37 2 10 3.8 10 5.5 c0 3.11 -2 5.66 -2 8.68 V16 a2 2 0 1 1 -4 0 M20 20 v-2.38 c0 -2.12 1.03 -3.12 1 -5.62 c-0.03 -2.72 -1.49 -6 -4.5 -6 C14.63 6 14 7.8 14 9.5 c0 3.11 2 5.66 2 8.68 V20 a2 2 0 1 0 4 0 M16 17 h4 M4 13 h4"),
                new("bola", "Bola", "jogo vôlei futebol esporte", "M11 7 a16 16 20 0 1 10.98 4.362 M12 12 a13 13 0 0 1 -8.66 5 M16.83 13.634 a16 16 0 0 1 -9.267 7.328 M20.66 17 A13 13 0 0 0 12 12 a13 13 0 0 1 0 -10 M8.17 15.366 a16 16 0 0 1 -1.713 -11.69 M2 12 A10 10 0 1 1 22 12 A10 10 0 1 1 2 12 Z"),
                new("medico", "Saúde", "médico estetoscópio plantão hospital", "M11 2 v2 M5 2 v2 M5 3 H4 a2 2 0 0 0 -2 2 v4 a6 6 0 0 0 12 0 V5 a2 2 0 0 0 -2 -2 h-1 M8 15 a6 6 0 0 0 12 0 v-3 M18 10 A2 2 0 1 1 22 10 A2 2 0 1 1 18 10 Z"),
            }),
            ("Lazer e compras", new Desenho[]
            {
                new("sacola", "Sacola", "compras shopping loja", "M16 10 a4 4 0 0 1 -8 0 M3.103 6.034 h17.794 M3.4 5.467 a2 2 0 0 0 -0.4 1.2 V20 a2 2 0 0 0 2 2 h14 a2 2 0 0 0 2 -2 V6.667 a2 2 0 0 0 -0.4 -1.2 l-2 -2.667 A2 2 0 0 0 17 2 H7 a2 2 0 0 0 -1.6 0.8 Z"),
                new("carrinho", "Carrinho", "compras mercado supermercado", "M2.05 2.05 l1.099 -0.028 a1 1 0 0 1 1.008 0.815 l2.69 14.347 A1 1 0 0 0 7.83 18 H18 M4.563 5 h16.435 a1 1 0 0 1 0.981 1.204 l-1.026 6.226 A2 2 0 0 1 18.962 14 H6.25 M16 20 A2 2 0 1 1 20 20 A2 2 0 1 1 16 20 Z M6 20 A2 2 0 1 1 10 20 A2 2 0 1 1 6 20 Z"),
                new("jogo", "Controle de jogo", "videogame jogar game", "M6 11 L10 11 M8 9 L8 13 M15 12 L15.01 12 M18 10 L18.01 10 M17.32 5 H6.68 a4 4 0 0 0 -3.978 3.59 l-0.017 0.152 C2.604 9.416 2 14.456 2 16 a3 3 0 0 0 3 3 c1 0 1.5 -0.5 2 -1 l1.414 -1.414 A2 2 0 0 1 9.828 16 h4.344 a2 2 0 0 1 1.414 0.586 L17 18 c0.5 0.5 1 1 2 1 a3 3 0 0 0 3 -3 c0 -1.545 -0.604 -6.584 -0.685 -7.258 q-0.01 -0.075 -0.017 -0.151 A4 4 0 0 0 17.32 5"),
                new("musica", "Música", "nota som", "M21 16 V3 a1 1 0 0 0 -1.28 -0.96 l-10 2.917 a1 1 0 0 0 -0.72 0.96 V19 M15 16 A3 3 0 1 1 21 16 A3 3 0 1 1 15 16 Z M3 19 A3 3 0 1 1 9 19 A3 3 0 1 1 3 19 Z"),
                new("filme", "Filme", "cinema série claquete", "M12.296 3.464 l3.02 3.956 M20.2 6 L3 11 l-0.9 -2.4 c-0.3 -1.1 0.3 -2.2 1.3 -2.5 l13.5 -4 c1.1 -0.3 2.2 0.3 2.5 1.3 Z M3 11 h18 v8 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 Z M6.18 5.276 l3.1 3.899"),
                new("aviao", "Avião", "viagem voo férias", "M17.8 19.2 L16 11 l3.5 -3.5 C21 6 21.5 4 21 3 c-1 -0.5 -3 0 -4.5 1.5 L13 8 L4.8 6.2 c-0.5 -0.1 -0.9 0.1 -1.1 0.5 l-0.3 0.5 c-0.2 0.5 -0.1 1 0.3 1.3 L9 12 l-2 3 H4 l-1 1 l3 2 l2 3 l1 -1 v-3 l3 -2 l3.5 5.3 c0.3 0.4 0.8 0.5 1.3 0.3 l0.5 -0.2 c0.4 -0.3 0.6 -0.7 0.5 -1.2"),
                new("carro", "Carro", "dirigir trânsito", "M19 17 h2 c0.6 0 1 -0.4 1 -1 v-3 c0 -0.9 -0.7 -1.7 -1.5 -1.9 C18.7 10.6 16 10 16 10 s-1.3 -1.4 -2.2 -2.3 c-0.5 -0.4 -1.1 -0.7 -1.8 -0.7 H5 c-0.6 0 -1.1 0.4 -1.4 0.9 l-1.4 2.9 A3.7 3.7 0 0 0 2 12 v4 c0 0.6 0.4 1 1 1 h2 M5 17 A2 2 0 1 1 9 17 A2 2 0 1 1 5 17 Z M9 17 h6 M15 17 A2 2 0 1 1 19 17 A2 2 0 1 1 15 17 Z"),
                new("moto", "Moto", "motocicleta", "M18 14 l-1 -3 M3 9 l6 2 a2 2 0 0 1 2 -2 h2 a2 2 0 0 1 1.99 1.81 M8 17 h3 a1 1 0 0 0 1 -1 a6 6 0 0 1 6 -6 a1 1 0 0 0 1 -1 v-0.75 A5 5 0 0 0 17 5 M16 17 A3 3 0 1 1 22 17 A3 3 0 1 1 16 17 Z M2 17 A3 3 0 1 1 8 17 A3 3 0 1 1 2 17 Z"),
                new("camera", "Câmera", "foto fotografia", "M13.997 4 a2 2 0 0 1 1.76 1.05 l0.486 0.9 A2 2 0 0 0 18.003 7 H20 a2 2 0 0 1 2 2 v9 a2 2 0 0 1 -2 2 H4 a2 2 0 0 1 -2 -2 V9 a2 2 0 0 1 2 -2 h1.997 a2 2 0 0 0 1.759 -1.048 l0.489 -0.904 A2 2 0 0 1 10.004 4 Z M9 13 A3 3 0 1 1 15 13 A3 3 0 1 1 9 13 Z"),
                new("presente", "Presente", "aniversário festa", "M12 7 v14 M20 11 v8 a2 2 0 0 1 -2 2 H6 a2 2 0 0 1 -2 -2 v-8 M7.5 7 a1 1 0 0 1 0 -5 A4.8 8 0 0 1 12 7 a4.8 8 0 0 1 4.5 -5 a1 1 0 0 1 0 5 M4 7 H20 A1 1 0 0 1 21 8 V10 A1 1 0 0 1 20 11 H4 A1 1 0 0 1 3 10 V8 A1 1 0 0 1 4 7 Z"),
                new("cachorro", "Cachorro", "pet passeio animal", "M11.25 16.25 h1.5 L12 17 Z M16 14 v0.5 M4.42 11.247 A13.2 13.2 0 0 0 4 14.556 C4 18.728 7.582 21 12 21 s8 -2.272 8 -6.444 a11.7 11.7 0 0 0 -0.493 -3.309 M8 14 v0.5 M8.5 8.5 c-0.384 1.05 -1.083 2.028 -2.344 2.5 c-1.931 0.722 -3.576 -0.297 -3.656 -1 c-0.113 -0.994 1.177 -6.53 4 -7 c1.923 -0.321 3.651 0.845 3.651 2.235 A7.5 7.5 0 0 1 14 5.277 c0 -1.39 1.844 -2.598 3.767 -2.277 c2.823 0.47 4.113 6.006 4 7 c-0.08 0.703 -1.725 1.722 -3.656 1 c-1.261 -0.472 -1.855 -1.45 -2.239 -2.5"),
            }),
            ("Energia e sistema", new Desenho[]
            {
                new("power", "Desligar", "power energia botão ligar", "M12 2 v10 M18.4 6.6 a9 9 0 1 1 -12.77 0.04"),
                new("raio", "Raio", "energia força", "M15.914 4 a1.5 1.5 0 0 0 -2.474 -1.561 l-9 9 A1.5 1.5 0 0 0 5.5 14 h4.002 a0.5 0.5 0 0 1 0.471 0.666 L8.086 20 a1.5 1.5 0 0 0 2.475 1.56 l9 -9 A1.5 1.5 0 0 0 18.5 10 h-3.997 a0.5 0.5 0 0 1 -0.472 -0.667 Z"),
                new("escudo", "Escudo", "proteção segurança", "M20 13 c0 5 -3.5 7.5 -7.66 8.95 a1 1 0 0 1 -0.67 -0.01 C7.5 20.5 4 18 4 13 V6 a1 1 0 0 1 1 -1 c2 0 4.5 -1.2 6.24 -2.72 a1.17 1.17 0 0 1 1.52 0 C14.51 3.81 17 5 19 5 a1 1 0 0 1 1 1 Z"),
                new("bateria", "Bateria", "carga energia", "M11 7 l-3 5 h4 l-3 5 M14.856 6 H16 a2 2 0 0 1 2 2 v8 a2 2 0 0 1 -2 2 h-2.935 M22 14 v-4 M5.14 18 H4 a2 2 0 0 1 -2 -2 V8 a2 2 0 0 1 2 -2 h2.936"),
                new("ferramenta", "Ferramenta", "chave manutenção conserto", "M14.7 6.3 a1 1 0 0 0 0 1.4 l1.6 1.6 a1 1 0 0 0 1.4 0 l3.106 -3.105 c0.32 -0.322 0.863 -0.22 0.983 0.218 a6 6 0 0 1 -8.259 7.057 l-7.91 7.91 a1 1 0 0 1 -2.999 -3 l7.91 -7.91 a6 6 0 0 1 7.057 -8.259 c0.438 0.12 0.54 0.662 0.219 0.984 Z"),
                new("estrela", "Estrela", "favorito", "M11.525 2.295 a0.53 0.53 0 0 1 0.95 0 l2.31 4.679 a2.12 2.12 0 0 0 1.595 1.16 l5.166 0.756 a0.53 0.53 0 0 1 0.294 0.904 l-3.736 3.638 a2.12 2.12 0 0 0 -0.611 1.878 l0.882 5.14 a0.53 0.53 0 0 1 -0.771 0.56 l-4.618 -2.428 a2.12 2.12 0 0 0 -1.973 0 L6.396 21.01 a0.53 0.53 0 0 1 -0.77 -0.56 l0.881 -5.139 a2.12 2.12 0 0 0 -0.611 -1.879 L2.16 9.795 a0.53 0.53 0 0 1 0.294 -0.906 l5.165 -0.755 a2.12 2.12 0 0 0 1.597 -1.16 Z"),
                new("sino", "Sino", "alerta aviso lembrete", "M10.268 21 a2 2 0 0 0 3.464 0 M3.262 15.326 A1 1 0 0 0 4 17 h16 a1 1 0 0 0 0.74 -1.673 C19.41 13.956 18 12.499 18 8 A6 6 0 0 0 6 8 c0 4.499 -1.411 5.956 -2.738 7.326"),
                new("cadeado", "Cadeado", "segurança trancar", "M5 11 H19 A2 2 0 0 1 21 13 V20 A2 2 0 0 1 19 22 H5 A2 2 0 0 1 3 20 V13 A2 2 0 0 1 5 11 Z M7 11 V7 a5 5 0 0 1 10 0 v4"),
                new("fogo", "Fogo", "chama quente", "M12 3 q1 4 4 6.5 t3 5.5 a1 1 0 0 1 -14 0 a5 5 0 0 1 1 -3 a1 1 0 0 0 5 0 c0 -2 -1.5 -3 -1.5 -5 q0 -2 2.5 -4"),
                new("folha", "Folha", "natureza economia planta", "M11 20 a10 10 0 0 0 10 -10 a25.9 25.9 0 0 0 -1.04 -7.281 a1 1 0 0 0 -1.755 -0.325 C15.833 5.5 13 5.5 9.8 6.1 A7 7 0 0 0 11 20 M2 21 a5 5 0 0 1 2.911 -4.544 C7.613 15.212 8.351 15.24 11 13"),
                new("sol", "Sol", "dia manhã verão", "M8 12 A4 4 0 1 1 16 12 A4 4 0 1 1 8 12 Z M12 2 v2 M12 20 v2 M4.93 4.93 l1.41 1.41 M17.66 17.66 l1.41 1.41 M2 12 h2 M20 12 h2 M6.34 17.66 l-1.41 1.41 M19.07 4.93 l-1.41 1.41"),
                new("nuvem", "Nuvem", "tempo clima", "M17.5 19 H9 a7 7 0 1 1 6.71 -9 h1.79 a4.5 4.5 0 1 1 0 9"),
                new("trofeu", "Troféu", "prêmio vitória", "M10 14.66 V17 a1 1 0 0 1 -1 1 a2 2 0 0 0 -2 2 v2 M14 14.66 V17 a1 1 0 0 0 1 1 a2 2 0 0 1 2 2 v2 M17.916 10 H19.5 A2.5 2.5 0 0 0 22 7.5 V5 a1 1 0 0 0 -1 -1 h-3 M4 22 h16 M6 9 a6 6 0 0 0 12 0 V3 a1 1 0 0 0 -1 -1 H7 a1 1 0 0 0 -1 1 Z M6.084 10 H4.5 A2.5 2.5 0 0 1 2 7.5 V5 a1 1 0 0 1 1 -1 h3"),
                new("bandeira", "Bandeira", "meta fim", "M4 22 V4 a1 1 0 0 1 0.4 -0.8 A6 6 0 0 1 8 2 c3 0 5 2 7.333 2 q2 0 3.067 -0.8 A1 1 0 0 1 20 4 v10 a1 1 0 0 1 -0.4 0.8 A6 6 0 0 1 16 16 c-3 0 -5 -2 -8 -2 a6 6 0 0 0 -4 1.528"),
                new("microfone", "Microfone", "gravar voz podcast", "M12 19 v3 M19 10 v2 a7 7 0 0 1 -14 0 v-2 M12 2 H12 A3 3 0 0 1 15 5 V12 A3 3 0 0 1 12 15 H12 A3 3 0 0 1 9 12 V5 A3 3 0 0 1 12 2 Z"),
                new("fone", "Fone", "headset música áudio", "M3 14 h3 a2 2 0 0 1 2 2 v3 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 v-7 a9 9 0 0 1 18 0 v7 a2 2 0 0 1 -2 2 h-1 a2 2 0 0 1 -2 -2 v-3 a2 2 0 0 1 2 -2 h3"),
                new("globo", "Globo", "internet mundo rede", "M2 12 A10 10 0 1 1 22 12 A10 10 0 1 1 2 12 Z M12 2 a14.5 14.5 0 0 0 0 20 a14.5 14.5 0 0 0 0 -20 M2 12 h20"),
            }),
        };

        static readonly Dictionary<string, Desenho> Todos = Grupos.SelectMany(g => g.Itens).ToDictionary(d => d.Id);
        static readonly Dictionary<string, Geometry> Prontos = new();

        public static int Quantos => Todos.Count;
        public static bool Tem(string id) => id != null && Todos.ContainsKey(id);

        static Geometry Geometria(string id)
        {
            if (!Tem(id)) id = Padrao;
            if (Prontos.TryGetValue(id, out var g)) return g;
            g = Geometry.Parse(Todos[id].Linhas); g.Freeze();
            return Prontos[id] = g;
        }

        /// <summary>O desenho em traço, na cor pedida. A área toda de 24 conta: os ícones ficam do mesmo tamanho e no centro.</summary>
        public static FrameworkElement Fazer(string id, double lado, Brush cor)
        {
            var p = new Path
            {
                Data = Geometria(id), Stroke = cor, StrokeThickness = 1.9, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                Width = 24, Height = 24, IsHitTestVisible = false,
            };
            return new System.Windows.Controls.Viewbox { Width = lado, Height = lado, Child = p, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        }

        /// <summary>Os grupos com o que combina com a pesquisa, sem diferenciar acento nem maiúscula. Vazia: todos.</summary>
        public static IEnumerable<(string Nome, List<Desenho> Itens)> Procurar(string texto)
        {
            var partes = Simples(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var (nome, itens) in Grupos)
            {
                var l = itens.Where(d => { var onde = Simples(d.Nome + " " + d.Busca + " " + nome); return partes.All(onde.Contains); }).ToList();
                if (l.Count > 0) yield return (nome, l);
            }
        }

        static string Simples(string t)
            => new string((t ?? "").Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
    }
}
