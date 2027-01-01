// O som que está em uso dentro do plugin, quando ele o diz às claras no próprio estado (o que todo programa de música recebe e guarda).
// Hoje é o caso do Splice INSTRUMENT e dos LABS: o estado é um texto XML com o nome do som. Os arquivos da biblioteca dele são cifrados, e o
// Utilo não os abre.
#pragma once
#include <string>
#include <vector>

struct SomDoPlugin {
    std::string nome, arquivo;                  // "Soft Piano" e "LABS_Soft_Piano"
    double dinamica = -1, reverb = -1;          // de 0 a 1 (negativo: ele não diz)
    bool operator==(const SomDoPlugin& o) const { return nome == o.nome && arquivo == o.arquivo && dinamica == o.dinamica && reverb == o.reverb; }
};

/// Falso: este plugin não conta o nome do som.
bool LerSom(const std::vector<char>& estado, SomDoPlugin& som);

/// O mesmo estado, pedindo outro som da biblioteca (versao "1.0.4") pelos instrumentos que ele toca: um, ou o par de um piano, o de pedal solto
/// primeiro. Vazio: o formato não é o conhecido, e nada deve ser trocado.
std::vector<char> ComOutroSom(const std::vector<char>& estado, const std::vector<std::string>& patches, const std::string& versao, const std::string& nome);

/// O mesmo estado com outro valor (de 0 a 1) num ajuste do som em uso, como "i_reverb". Vazio: ele não tem esse ajuste.
std::vector<char> ComAjuste(const std::vector<char>& estado, const std::string& ajuste, double valor);
