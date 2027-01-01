// O arquivo .vst3 de um plugin: abre, lê o que tem dentro e fecha.
#pragma once
#include "Pecas.h"

struct Classe {
    TUID cid;
    std::string nome, marca, tipos, versao;
};

class Modulo {
    HMODULE h = nullptr;
    Ref<IPluginFactory> fabrica;
public:
    ~Modulo();
    /// Vazio: abriu. Senão, o que deu errado.
    std::string Abrir(const std::wstring& caminho);
    IPluginFactory* Fabrica() const { return fabrica.get(); }
    /// Os instrumentos e efeitos (nunca as peças internas).
    std::vector<Classe> Classes() const;
};

std::string Hex(const TUID id);
bool DeHex(const std::wstring& s, TUID id);
std::string Utf8(const wchar_t* s, int n = -1);
void Dizer(const std::string& linha);
