// A memória dividida com o Utilo Synth (o outro lado está em VstVoice.cs: mudou aqui, mude lá e suba a Versao).
// O Utilo escreve as notas e quantos quadros quer, e sinaliza "pede"; este programa escreve o som e sinaliza "pronto".
#pragma once
#include <cstdint>

struct Troca {
    static const uint32_t VersaoAtual = 1;
    static const int MaxQuadros = 1024, MaxEventos = 512;
    uint32_t versao;
    int32_t taxa;
    volatile int32_t quadros;       // quantos quadros o Utilo quer nesta volta
    volatile int32_t eventos;       // quantas mensagens MIDI valem em midi[]
    volatile int32_t pedido;        // o número da volta que o Utilo pediu
    volatile int32_t resposta;      // o número da última volta pronta
    volatile int32_t vazio[2];
    uint32_t midi[MaxEventos];      // três bytes de MIDI, na ordem do WinMM (o primeiro no byte de baixo)
    float esquerda[MaxQuadros];
    float direita[MaxQuadros];
};

static const uint32_t MIDI_SILENCIO = 0x00007BB0;      // Controle 123: solta todas as notas
