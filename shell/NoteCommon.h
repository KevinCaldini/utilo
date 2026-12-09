// Partes comuns das notas do Utilo (menu do botão direito e Explorador).
// A nota fica num fluxo alternativo do NTFS ("arquivo:Utilo.Nota"): 1ª linha = cor, 2ª = data, o resto = texto (UTF-8).
#pragma once
#include <windows.h>
#include <string>
#include <cstdio>

static const wchar_t* kNoteStream = L":Utilo.Nota";
static const wchar_t* kNotePipe = L"\\\\.\\pipe\\Utilo.Notas.5C1E";

// O complemento Notas está ligado? (HKCU\Software\Utilo\Notas, Ativo = 1). Guarda a resposta por 2 segundos.
static bool NotesEnabled()
{
    static volatile ULONGLONG lastCheck = 0;
    static volatile LONG lastValue = 0;
    ULONGLONG now = GetTickCount64();
    if (lastCheck != 0 && now - lastCheck < 2000) return lastValue != 0;
    DWORD v = 0, size = sizeof(v);
    LONG r = RegGetValueW(HKEY_CURRENT_USER, L"Software\\Utilo\\Notas", L"Ativo", RRF_RT_REG_DWORD, nullptr, &v, &size);
    lastValue = (r == ERROR_SUCCESS && v == 1) ? 1 : 0;
    lastCheck = now;
    return lastValue != 0;
}

// O cartão único do Utilo (HKCU\Software\Utilo\Cartao, Ativo = 1) mostra a nota no lugar da dica de texto.
static bool CardEnabled()
{
    static volatile ULONGLONG lastCheck = 0;
    static volatile LONG lastValue = 0;
    ULONGLONG now = GetTickCount64();
    if (lastCheck != 0 && now - lastCheck < 2000) return lastValue != 0;
    DWORD v = 0, size = sizeof(v);
    LONG r = RegGetValueW(HKEY_CURRENT_USER, L"Software\\Utilo\\Cartao", L"Ativo", RRF_RT_REG_DWORD, nullptr, &v, &size);
    lastValue = (r == ERROR_SUCCESS && v == 1) ? 1 : 0;
    lastCheck = now;
    return lastValue != 0;
}

static std::wstring Utf8ToWide(const std::string& s)
{
    if (s.empty()) return L"";
    int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0);
    std::wstring w(n, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), &w[0], n);
    return w;
}

static std::string WideToUtf8(const std::wstring& w)
{
    if (w.empty()) return "";
    int n = WideCharToMultiByte(CP_UTF8, 0, w.data(), (int)w.size(), nullptr, 0, nullptr, nullptr);
    std::string s(n, '\0');
    WideCharToMultiByte(CP_UTF8, 0, w.data(), (int)w.size(), &s[0], n, nullptr, nullptr);
    return s;
}

static bool IsLocalPath(const wchar_t* path)
{
    if (!path || !path[0] || !path[1]) return false;
    return path[1] == L':';
}

// Tem nota? Só confere se o fluxo existe (rápido, sem abrir o arquivo).
static bool HasNote(const wchar_t* path)
{
    if (!IsLocalPath(path)) return false;
    std::wstring s(path);
    if (s.size() > 3 && s.back() == L'\\') s.pop_back();
    s += kNoteStream;
    return GetFileAttributesW(s.c_str()) != INVALID_FILE_ATTRIBUTES;
}

// Lê o texto da nota (sem a cor e a data). Vazio se não tem.
static std::wstring ReadNoteText(const wchar_t* path)
{
    if (!path || !path[0]) return L"";
    std::wstring s(path);
    if (s.size() > 3 && s.back() == L'\\') s.pop_back();
    s += kNoteStream;
    HANDLE h = CreateFileW(s.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, nullptr);
    if (h == INVALID_HANDLE_VALUE) return L"";
    std::string data;
    char buf[4096];
    DWORD got = 0;
    while (data.size() < 64 * 1024 && ReadFile(h, buf, sizeof(buf), &got, nullptr) && got > 0) data.append(buf, got);
    CloseHandle(h);
    if (data.size() >= 3 && (unsigned char)data[0] == 0xEF && (unsigned char)data[1] == 0xBB && (unsigned char)data[2] == 0xBF) data.erase(0, 3);
    // pula a cor e a data
    size_t a = data.find('\n');
    if (a == std::string::npos) return L"";
    size_t b = data.find('\n', a + 1);
    if (b == std::string::npos) return L"";
    std::string rest = data.substr(b + 1);
    std::wstring due;
    if (rest.compare(0, 7, "@prazo ") == 0)
    {
        size_t nl = rest.find('\n');
        std::string line = rest.substr(7, nl == std::string::npos ? std::string::npos : nl - 7);
        rest = nl == std::string::npos ? "" : rest.substr(nl + 1);
        int Y = 0, M = 0, D = 0, h = 0, m = 0;
        if (sscanf(line.c_str(), "%d-%d-%dT%d:%d", &Y, &M, &D, &h, &m) == 5)
        {
            static const wchar_t* days[] = {L"domingo", L"segunda", L"terça", L"quarta", L"quinta", L"sexta", L"sábado"};
            SYSTEMTIME st = {};
            st.wYear = (WORD)Y; st.wMonth = (WORD)M; st.wDay = (WORD)D; st.wHour = (WORD)h; st.wMinute = (WORD)m;
            FILETIME ft;
            SystemTimeToFileTime(&st, &ft);
            FileTimeToSystemTime(&ft, &st); // preenche o dia da semana
            SYSTEMTIME now;
            GetLocalTime(&now);
            FILETIME fn;
            SystemTimeToFileTime(&now, &fn);
            wchar_t buf[96];
            swprintf(buf, 96, L"Prazo: %ls, %02d/%02d às %02d:%02d", days[st.wDayOfWeek % 7], D, M, h, m);
            due = buf;
            if (CompareFileTime(&ft, &fn) < 0) due += L" (atrasado)";
        }
    }
    std::wstring text = Utf8ToWide(rest);
    // tira linhas em branco do fim e troca \n por \r\n
    while (!text.empty() && (text.back() == L'\n' || text.back() == L'\r' || text.back() == L' ')) text.pop_back();
    std::wstring out;
    for (wchar_t c : text) { if (c == L'\r') continue; if (c == L'\n') out += L"\r\n"; else out += c; }
    if (!due.empty() && !out.empty()) out += L"\r\n" + due;
    return out;
}
