#include "Sons.h"
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>

// O estado de um plugin feito com o JUCE: ... "CcnK" <tamanho> ... <tamanho do miolo> "VC2!" <tamanho do texto> <XML> 0 ... Os tamanhos de fora
// têm o byte maior primeiro; o do texto, o menor.
struct Lugar { size_t banco, miolo, texto, tamanho; };

static uint32_t Maior(const char* p) { auto b = (const uint8_t*)p; return (uint32_t)b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]; }
static void Maior(std::vector<char>& d, size_t onde, uint32_t v) { for (int i = 0; i < 4; i++) d[onde + i] = (char)(v >> (24 - 8 * i)); }

static size_t Achar(const std::vector<char>& d, const char* o, size_t de, size_t ate) {
    size_t n = strlen(o); if (ate > d.size()) ate = d.size();
    for (size_t i = de; i + n <= ate; i++) if (!memcmp(d.data() + i, o, n)) return i;
    return std::string::npos;
}

static bool Localizar(const std::vector<char>& d, Lugar& l) {
    size_t v = Achar(d, "VC2!", 0, 4096);
    if (v == std::string::npos || v < 12 || v + 8 > d.size()) return false;
    uint32_t n; memcpy(&n, d.data() + v + 4, 4);
    if (n < 32 || n > d.size() - v - 8) return false;
    l.texto = v + 8; l.tamanho = n; l.miolo = v - 4;
    l.banco = Achar(d, "CcnK", 0, v);
    return true;
}

/// Onde começa e acaba o valor do atributo dentro da etiqueta que começa em "de".
static bool Atributo(const std::string& x, size_t de, const char* nome, size_t& a, size_t& b) {
    size_t fim = x.find('>', de);
    std::string q = std::string(" ") + nome + "=\"";
    a = x.find(q, de);
    if (a == std::string::npos || fim == std::string::npos || a > fim) return false;
    a += q.size(); b = x.find('"', a);
    return b != std::string::npos && b < fim;
}

/// O valor de <SETTING id="..." value="..."/>.
static bool Ajuste(const std::string& x, const char* id, size_t& a, size_t& b) {
    size_t p = x.find(std::string("<SETTING id=\"") + id + "\"");
    return p != std::string::npos && Atributo(x, p, "value", a, b);
}

static void Trocar(std::string& s, const char* de, const char* por) { for (size_t p = 0; (p = s.find(de, p)) != std::string::npos; p += strlen(por)) s.replace(p, strlen(de), por); }
static std::string Cru(std::string s) { Trocar(s, "&lt;", "<"); Trocar(s, "&gt;", ">"); Trocar(s, "&quot;", "\""); Trocar(s, "&apos;", "'"); Trocar(s, "&amp;", "&"); return s; }
static std::string Escrito(std::string s) { Trocar(s, "&", "&amp;"); Trocar(s, "<", "&lt;"); Trocar(s, ">", "&gt;"); Trocar(s, "\"", "&quot;"); return s; }

bool LerSom(const std::vector<char>& d, SomDoPlugin& som) {
    som = SomDoPlugin();
    Lugar l; if (!Localizar(d, l)) return false;
    std::string x(d.data() + l.texto, l.tamanho); size_t a, b, m = x.find("<META ");
    if (m == std::string::npos || !Atributo(x, m, "name", a, b) || a == b) return false;
    som.nome = Cru(x.substr(a, b - a));
    if (Ajuste(x, "a_name", a, b)) som.arquivo = Cru(x.substr(a, b - a));
    if (Ajuste(x, "i_dynamics", a, b)) som.dinamica = atof(x.substr(a, b - a).c_str());
    if (Ajuste(x, "i_reverb", a, b)) som.reverb = atof(x.substr(a, b - a).c_str());
    return true;
}

/// O estado com este texto no lugar do antigo, e os tamanhos dele refeitos.
static std::vector<char> ComTexto(const std::vector<char>& d, const Lugar& l, const std::string& x) {
    std::vector<char> r(d.begin(), d.begin() + l.texto);
    r.insert(r.end(), x.begin(), x.end()); r.insert(r.end(), d.begin() + l.texto + l.tamanho, d.end());
    uint32_t n = (uint32_t)x.size(), mais = n - (uint32_t)l.tamanho;
    memcpy(r.data() + l.texto - 4, &n, 4);
    Maior(r, l.miolo, Maior(d.data() + l.miolo) + mais); Maior(r, l.banco + 4, Maior(d.data() + l.banco + 4) + mais);
    return r;
}

std::vector<char> ComAjuste(const std::vector<char>& d, const std::string& ajuste, double valor) {
    Lugar l; if (!Localizar(d, l) || l.banco == std::string::npos) return {};
    std::string x(d.data() + l.texto, l.tamanho), etiqueta = "<SETTING id=\"" + ajuste + "\""; size_t a, b; bool achou = false;
    char v[24]; snprintf(v, sizeof v, "%.4f", valor);
    // um som com várias articulações repete o ajuste em cada uma
    for (size_t p = 0; (p = x.find(etiqueta, p)) != std::string::npos; p += etiqueta.size()) if (Atributo(x, p, "value", a, b)) { x.replace(a, b - a, v); achou = true; }
    return achou ? ComTexto(d, l, x) : std::vector<char>();
}

/// Troca o valor de um ajuste dentro do pedaço. Falso: ele não existe ali.
static bool Por(std::string& x, const char* id, const std::string& valor) {
    size_t a, b; if (!Ajuste(x, id, a, b)) return false;
    x.replace(a, b - a, valor); return true;
}

std::vector<char> ComOutroSom(const std::vector<char>& d, const std::vector<std::string>& patches, const std::string& versao, const std::string& nome) {
    Lugar l; if (patches.empty() || !Localizar(d, l) || l.banco == std::string::npos) return {};
    std::string x(d.data() + l.texto, l.tamanho); size_t a, b;
    int v[3] = {0, 0, 0};
    if (sscanf(versao.c_str(), "%d.%d.%d", &v[0], &v[1], &v[2]) < 1) return {};
    auto por = [&](const std::string& valor) { x.replace(a, b - a, valor); };
    size_t m = x.find("<META ");
    if (m == std::string::npos || !Atributo(x, m, "name", a, b)) return {};
    por(Escrito(nome));
    if (Atributo(x, m, "family", a, b)) por(Escrito(nome));
    if (Atributo(x, m, "version", a, b)) por(versao);
    if (Atributo(x, m, "tags", a, b)) por("");
    if (Atributo(x, m, "modified", a, b)) por("0");
    // sem os ajustes do som de antes, o novo abre com os dele (dinâmica, reverberação e o resto)
    for (size_t p = 0; (p = x.find("<SETTING id=\"i_", p)) != std::string::npos;) { size_t f = x.find("/>", p); if (f == std::string::npos) return {}; x.erase(p, f + 2 - p); }
    size_t p = x.find("<PARAMETERS>"), f = x.find("</PARAMETERS>");
    if (p != std::string::npos && f != std::string::npos && f > p) x.erase(p, f + 13 - p);

    // um <ARTIC> por instrumento. O som de antes podia ter outra quantidade: o primeiro serve de modelo para todos
    size_t de = x.find("<ARTIC>"), um = x.find("</ARTIC>"), ate = x.rfind("</ARTIC>");
    if (de == std::string::npos || um == std::string::npos || um < de) return {};
    const std::string modelo = x.substr(de, um + 8 - de); std::string todos;
    for (size_t i = 0; i < patches.size(); i++) {
        std::string t = modelo;
        if (!Por(t, "a_name", Escrito(patches[i])) || !Por(t, "a_version", std::to_string((unsigned)v[0] << 24 | (unsigned)v[1] << 16 | (unsigned)v[2] << 8))) return {};
        // o par do piano: o pedal (CC 64) escolhe quem toca. É o gatilho 4 do Splice, com só o primeiro ativo na abertura (medido: com os dois
        // ativos eles tocam juntos, e os outros gatilhos não seguem o pedal)
        bool par = patches.size() == 2;
        Por(t, "a_active", i == 0 ? "2" : "0"); Por(t, "t_type", par ? "4" : "0"); Por(t, "t_cc", par ? "64" : "32");
        Por(t, "t_ccValueFrom", i == 0 ? "0" : "64"); Por(t, "t_ccValueTo", par && i == 0 ? "63" : "127");
        todos += t;
    }
    x.replace(de, ate + 8 - de, todos);
    return ComTexto(d, l, x);
}
