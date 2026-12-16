// Update download/verification and desktop shortcut helpers.
#pragma once
#include <windows.h>
#include <winhttp.h>
#include <bcrypt.h>
#include <winver.h>
#include <objbase.h>
#include <shobjidl.h>
#include <shlobj.h>
#include <atomic>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <sstream>
#include <string>
#include <vector>
#pragma comment(lib, "winhttp.lib")
#pragma comment(lib, "bcrypt.lib")
#pragma comment(lib, "version.lib")
#pragma comment(lib, "ole32.lib")

namespace upd {
namespace fs = std::filesystem;

// One line of updates.txt:  name|version|url|sha256
struct Entry { std::string name, version; std::wstring url; std::string sha256; };

inline std::wstring Widen(const std::string& s) {
    int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0);
    std::wstring w(n, L'\0');
    if (n) MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), &w[0], n);
    return w;
}
// First line of a text file that is not empty and not a # comment.
inline std::string ReadSetting(const fs::path& file) {
    std::ifstream in(file); std::string line;
    while (std::getline(in, line)) {
        if (line.compare(0, 3, "\xEF\xBB\xBF") == 0) line.erase(0, 3);
        while (!line.empty() && (line.back() == '\r' || line.back() == ' ')) line.pop_back();
        if (!line.empty() && line[0] != '#') return line;
    }
    return {};
}
// HTTPS only. Removes the partial file if anything fails.
inline bool Download(const std::wstring& url, const fs::path& dest, const std::atomic<bool>& cancel, std::atomic<float>* progress = nullptr) {
    URL_COMPONENTS uc = {}; uc.dwStructSize = sizeof(uc);
    uc.dwSchemeLength = uc.dwHostNameLength = uc.dwUrlPathLength = uc.dwExtraInfoLength = (DWORD)-1;
    if (!WinHttpCrackUrl(url.c_str(), 0, 0, &uc) || uc.nScheme != INTERNET_SCHEME_HTTPS) return false;
    std::wstring host(uc.lpszHostName, uc.dwHostNameLength);
    std::wstring path(uc.lpszUrlPath, uc.dwUrlPathLength);
    if (uc.dwExtraInfoLength) path.append(uc.lpszExtraInfo, uc.dwExtraInfoLength);

    bool ok = false;
    HINTERNET session = WinHttpOpen(L"BetterLauncher", WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, WINHTTP_NO_PROXY_NAME, WINHTTP_NO_PROXY_BYPASS, 0);
    if (session) WinHttpSetTimeouts(session, 10000, 10000, 15000, 15000);
    HINTERNET connect = session ? WinHttpConnect(session, host.c_str(), uc.nPort, 0) : nullptr;
    HINTERNET request = connect ? WinHttpOpenRequest(connect, L"GET", path.c_str(), nullptr, WINHTTP_NO_REFERER, WINHTTP_DEFAULT_ACCEPT_TYPES, WINHTTP_FLAG_SECURE | WINHTTP_FLAG_REFRESH) : nullptr;
    if (request && WinHttpSendRequest(request, WINHTTP_NO_ADDITIONAL_HEADERS, 0, WINHTTP_NO_REQUEST_DATA, 0, 0, 0) && WinHttpReceiveResponse(request, nullptr)) {
        DWORD status = 0, size = sizeof(status);
        WinHttpQueryHeaders(request, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, WINHTTP_HEADER_NAME_BY_INDEX, &status, &size, WINHTTP_NO_HEADER_INDEX);
        if (status == 200) {
            std::ofstream out(dest, std::ios::binary | std::ios::trunc);
            std::vector<char> buf(65536); DWORD got = 0;
            DWORD total = 0, done = 0, len = sizeof(total);
            WinHttpQueryHeaders(request, WINHTTP_QUERY_CONTENT_LENGTH | WINHTTP_QUERY_FLAG_NUMBER, WINHTTP_HEADER_NAME_BY_INDEX, &total, &len, WINHTTP_NO_HEADER_INDEX);
            while (out && !cancel) {
                if (!WinHttpReadData(request, buf.data(), (DWORD)buf.size(), &got)) break;
                if (got == 0) { ok = true; break; }
                out.write(buf.data(), got);
                done += got;
                if (progress && total) *progress = (float)done / (float)total;
            }
            out.close();
            if (out.fail()) ok = false;
        }
    }
    if (request) WinHttpCloseHandle(request);
    if (connect) WinHttpCloseHandle(connect);
    if (session) WinHttpCloseHandle(session);
    if (!ok) { std::error_code ec; fs::remove(dest, ec); }
    return ok;
}
inline std::string Sha256(const fs::path& file) {
    std::ifstream in(file, std::ios::binary);
    if (!in) return {};
    BCRYPT_ALG_HANDLE alg = nullptr; BCRYPT_HASH_HANDLE hash = nullptr;
    unsigned char digest[32] = {}; bool ok = false;
    if (BCryptOpenAlgorithmProvider(&alg, BCRYPT_SHA256_ALGORITHM, nullptr, 0) >= 0 &&
        BCryptCreateHash(alg, &hash, nullptr, 0, nullptr, 0, 0) >= 0) {
        std::vector<char> buf(65536); ok = true;
        while (ok && in) {
            in.read(buf.data(), (std::streamsize)buf.size());
            if (in.gcount() > 0) ok = BCryptHashData(hash, (PUCHAR)buf.data(), (ULONG)in.gcount(), 0) >= 0;
        }
        ok = ok && !in.bad() && BCryptFinishHash(hash, digest, sizeof(digest), 0) >= 0;
    }
    if (hash) BCryptDestroyHash(hash);
    if (alg) BCryptCloseAlgorithmProvider(alg, 0);
    if (!ok) return {};
    std::string hex; char two[3];
    for (unsigned char b : digest) { std::snprintf(two, sizeof(two), "%02x", b); hex += two; }
    return hex;
}
inline bool DownloadVerified(const Entry& e, const fs::path& dest, const std::atomic<bool>& cancel, std::atomic<float>* progress = nullptr) {
    if (!Download(e.url, dest, cancel, progress)) return false;
    if (Sha256(dest) == e.sha256) return true;
    std::error_code ec; fs::remove(dest, ec);
    return false;
}
inline std::vector<Entry> ParseManifest(const fs::path& file) {
    std::vector<Entry> list; std::ifstream in(file); std::string line;
    while (std::getline(in, line)) {
        if (line.compare(0, 3, "\xEF\xBB\xBF") == 0) line.erase(0, 3);
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line.empty() || line[0] == '#') continue;
        std::istringstream row(line); std::string name, version, url, sha;
        if (!std::getline(row, name, '|') || !std::getline(row, version, '|') ||
            !std::getline(row, url, '|') || !std::getline(row, sha, '|') || sha.size() != 64) continue;
        for (char& c : sha) if (c >= 'A' && c <= 'F') c = (char)(c - 'A' + 'a');
        list.push_back({name, version, Widen(url), sha});
    }
    return list;
}
// >0 if a is newer than b. Compares up to four numbers: 1.10.0 > 1.9.0
inline int CompareVersions(const std::string& a, const std::string& b) {
    int x[4] = {}, y[4] = {};
    sscanf_s(a.c_str(), "%d.%d.%d.%d", &x[0], &x[1], &x[2], &x[3]);
    sscanf_s(b.c_str(), "%d.%d.%d.%d", &y[0], &y[1], &y[2], &y[3]);
    for (int i = 0; i < 4; i++) if (x[i] != y[i]) return x[i] - y[i];
    return 0;
}
// Version stored inside an .exe (the <Version> from its .csproj).
inline std::string FileVersion(const fs::path& exe) {
    DWORD ignored = 0, size = GetFileVersionInfoSizeW(exe.c_str(), &ignored);
    if (!size) return {};
    std::vector<char> data(size); VS_FIXEDFILEINFO* info = nullptr; UINT len = 0;
    if (!GetFileVersionInfoW(exe.c_str(), 0, size, data.data()) ||
        !VerQueryValueW(data.data(), L"\\", (void**)&info, &len) || !info) return {};
    return std::to_string(HIWORD(info->dwFileVersionMS)) + "." + std::to_string(LOWORD(info->dwFileVersionMS)) + "." +
           std::to_string(HIWORD(info->dwFileVersionLS));
}
// Requires CoInitializeEx on the calling thread.
inline bool CreateDesktopShortcut(const fs::path& target, const wchar_t* name) {
    PWSTR desktop = nullptr;
    if (FAILED(SHGetKnownFolderPath(FOLDERID_Desktop, 0, nullptr, &desktop))) { CoTaskMemFree(desktop); return false; }
    fs::path link = fs::path(desktop) / (std::wstring(name) + L".lnk");
    CoTaskMemFree(desktop);
    IShellLinkW* shell = nullptr; IPersistFile* file = nullptr; bool ok = false;
    if (SUCCEEDED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&shell)))) {
        shell->SetPath(target.c_str());
        shell->SetWorkingDirectory(target.parent_path().c_str());
        shell->SetIconLocation(target.c_str(), 0);
        if (SUCCEEDED(shell->QueryInterface(IID_PPV_ARGS(&file)))) {
            ok = SUCCEEDED(file->Save(link.c_str(), TRUE));
            file->Release();
        }
        shell->Release();
    }
    return ok;
}
} // namespace upd
