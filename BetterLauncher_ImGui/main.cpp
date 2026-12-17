#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <tchar.h>
#include <shellapi.h>
#include <shlobj.h>
#include <dwmapi.h>
#include <filesystem>
#include <string>
#include <vector>
#include <algorithm>
#include <fstream>
#include <array>
#include <thread>
#include <atomic>
#include <wincodec.h>
#include "updater.h"
#include "imgui.h"
#include "backends/imgui_impl_win32.h"
#include "backends/imgui_impl_dx11.h"
#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "d3dcompiler.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "dwmapi.lib")
namespace fs = std::filesystem;

static ID3D11Device* g_device = nullptr;
static ID3D11DeviceContext* g_context = nullptr;
static IDXGISwapChain* g_swap = nullptr;
static ID3D11RenderTargetView* g_target = nullptr;
static int g_width = 1440, g_height = 900;

struct App {
    const char* name; const char* exe; const char* description; const char* version;
    const char* glyph; ImVec4 tint; bool folder;
};
static App apps[] = {
    {"Better Notepad","BetterNotepad.exe","A focused editor for notes and code.","2.3.0","N",{0.86f,0.54f,0.30f,1},false},
    {"Better Explorer","BetterExplorer.exe","A cleaner way to browse your files.","1.4.0","E",{0.25f,0.68f,0.62f,1},true},
    {"Better Calculator","BetterCalculator.exe","Everyday and scientific calculations.","1.3.0","±",{0.57f,0.48f,0.86f,1},false},
    {"Better Grid","BetterGrid.exe","A lightweight spreadsheet workspace.","1.3.0","Σ",{0.39f,0.69f,0.39f,1},false},
    {"Better Deck","BetterDeck.exe","Build and present your ideas.","1.3.0","D",{0.83f,0.40f,0.38f,1},false},
    {"Better Canvas","BetterCanvas.exe","A simple layer-based image editor.","2.0.1","C",{0.34f,0.52f,0.82f,1},false},
    {"Better Clock","BetterClock.exe","Clock and stopwatch.","1.0.0","T",{0.90f,0.59f,0.20f,1},false},
    {"Better Converter","BetterConverter.exe","Convert everyday units.","1.0.0","U",{0.16f,0.65f,0.75f,1},false},
    {"Better Passwords","BetterPasswords.exe","Generate strong passwords.","1.0.0","P",{0.75f,0.31f,0.59f,1},false},
    {"Better Tasks","BetterTasks.exe","Keep a simple to-do list.","1.0.0","K",{0.29f,0.40f,0.79f,1},false},
    {"Better Colors","BetterColors.exe","Pick colours from the screen.","1.0.0","H",{0.48f,0.33f,0.78f,1},false},
    {"Better Photos","BetterPhotos.exe","Browse and view pictures.","1.0.0","V",{0.25f,0.61f,0.36f,1},false},
    {"Better Focus","BetterFocus.exe","Focus and break timer.","1.0.0","F",{0.80f,0.32f,0.28f,1},false},
    {"Better Calendar","BetterCalendar.exe","Month view with events.","1.0.0","M",{0.18f,0.56f,0.54f,1},false}
};
static constexpr int kAppCount = (int)(sizeof(apps) / sizeof(apps[0]));
static int selected = 0;
static int section = 0;
static char searchText[128] = {};
static std::string statusText = "Everything is up to date";
static float toastTimer = 0.f;
static fs::path appDir, payloadDir;

static fs::path LocalAppDir() {
    PWSTR p = nullptr; SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &p);
    fs::path result = p ? fs::path(p) / L"BetterLauncher" / L"apps" : fs::temp_directory_path() / L"BetterLauncher";
    if (p) CoTaskMemFree(p); return result;
}
static bool Installed(const App& a) {
    std::error_code ec; return fs::exists(appDir / a.exe, ec);
}
static void Notify(const std::string& s) { statusText=s; toastTimer=3.0f; }
static bool versionsDirty = false;
static bool Install(const App& a) {
    try {
        fs::path src = payloadDir / a.exe;
        if (!fs::exists(src)) { Notify(std::string("Missing payload: ") + a.exe); return false; }
        fs::create_directories(appDir);
        fs::copy_file(src, appDir / a.exe, fs::copy_options::overwrite_existing);
        versionsDirty = true;
        Notify(std::string(a.name) + " installed successfully"); return true;
    } catch (...) { Notify(std::string("Could not install ") + a.name); return false; }
}
static void OpenApp(const App& a) {
    if (!Installed(a) && !Install(a)) return;
    ShellExecuteW(nullptr,L"open",(appDir / a.exe).c_str(),nullptr,appDir.c_str(),SW_SHOWNORMAL);
    Notify(std::string("Launching ") + a.name);
}
static void RoundedRect(ImDrawList* d, ImVec2 p, ImVec2 s, ImU32 c, float r=14.f) {
    d->AddRectFilled(p, ImVec2(p.x+s.x,p.y+s.y), c, r);
}
static bool BeginPanel(const char* id, ImVec2 size, ImGuiWindowFlags flags=0) {
    ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, ImVec2(0,0));
    ImGui::PushStyleVar(ImGuiStyleVar_WindowRounding, 16.f);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowBorderSize, 0.f);
    ImGui::PushStyleColor(ImGuiCol_WindowBg, IM_COL32(23,28,34,255));
    bool ok=ImGui::Begin(id,nullptr,flags|ImGuiWindowFlags_NoTitleBar|ImGuiWindowFlags_NoResize|ImGuiWindowFlags_NoCollapse);
    ImGui::PopStyleColor(); ImGui::PopStyleVar(3); return ok;
}
static void EndPanel(){ImGui::End();}
static bool NavItem(const char* glyph,const char* label,bool active) {
    const float w=202.f;
    ImGui::PushID(label);
    ImVec2 p=ImGui::GetCursorScreenPos();
    ImGui::InvisibleButton("nav",ImVec2(w,42));
    bool hit=ImGui::IsItemClicked();
    ImDrawList* d=ImGui::GetWindowDrawList();
    if(active) RoundedRect(d,p,ImVec2(w,42),IM_COL32(39,53,55,255),10);
    if(active) d->AddRectFilled(ImVec2(p.x,p.y+9),ImVec2(p.x+3,p.y+33),IM_COL32(55,197,158,255),2);
    ImU32 fg=active?IM_COL32(235,245,242,255):IM_COL32(150,160,169,255);
    d->AddText(ImVec2(p.x+16,p.y+12),IM_COL32(82,198,164,255),glyph);
    d->AddText(ImVec2(p.x+45,p.y+12),fg,label);
    ImGui::PopID(); return hit;
}
static bool SoftButton(const char* label, ImVec2 size, ImU32 color, ImU32 hover, ImU32 text=IM_COL32(245,248,247,255)) {
    ImVec2 p=ImGui::GetCursorScreenPos(); bool hit=ImGui::InvisibleButton(label,size);
    ImDrawList* d=ImGui::GetWindowDrawList();
    RoundedRect(d,p,size,ImGui::IsItemHovered()?hover:color,9);
    ImVec2 ts=ImGui::CalcTextSize(label);
    d->AddText(ImVec2(p.x+(size.x-ts.x)*.5f,p.y+(size.y-ts.y)*.5f-1),text,label);
    return hit;
}
// ---- Updates ----
enum class Screen { Loading, Terms, Update, Main };
static Screen screen = Screen::Loading;
static const char* kUpdateUrl = "https://github.com/keaxx/BetterLauncher/releases/latest/download/updates.txt";
// Raise this for every launcher release (make-update.ps1 reads it).
static const char* kLauncherVersion = "5.6.0";
static fs::path exeFile;
static std::string installedVersion[kAppCount];
static std::vector<upd::Entry> manifest;
static std::string updateNote = "Not checked yet";

// One background job at a time. The job* values are only read after it has finished.
static std::thread worker;
static std::atomic<bool> jobFinished{false}, cancelJobs{false};
static bool busy = false;
static std::vector<upd::Entry> jobManifest;
static std::string jobMessage;
static bool jobWasCheck = false, jobOk = false, jobRestart = false;

static void RefreshVersions() {
    for (int i = 0; i < kAppCount; i++) installedVersion[i] = upd::FileVersion(appDir / apps[i].exe);
}
static const upd::Entry* FindEntry(const char* name) {
    for (auto& e : manifest) if (e.name == name) return &e;
    return nullptr;
}
static const upd::Entry* AppUpdate(int i) {
    const upd::Entry* e = FindEntry(apps[i].exe);
    return (e && !installedVersion[i].empty() && upd::CompareVersions(e->version, installedVersion[i]) > 0) ? e : nullptr;
}
static const upd::Entry* LauncherUpdate() {
    const upd::Entry* e = FindEntry("launcher");
    return (e && upd::CompareVersions(e->version, kLauncherVersion) > 0) ? e : nullptr;
}
static int UpdateCount() {
    int n = LauncherUpdate() ? 1 : 0;
    for (int i = 0; i < kAppCount; i++) if (AppUpdate(i)) n++;
    return n;
}
template <class F> static void StartJob(F job) {
    if (busy) { Notify("Please wait, another task is running"); return; }
    busy = true; jobFinished = false; cancelJobs = false; jobWasCheck = false; jobRestart = false; jobMessage.clear();
    worker = std::thread([job] {
        try { job(); } catch (...) { jobMessage = "The task failed"; }
        jobFinished = true;
    });
}
static void CheckForUpdates() {
    // update-url.txt overrides the built-in address (useful for testing).
    std::string setting = upd::ReadSetting(exeFile.parent_path() / L"update-url.txt");
    std::wstring url = upd::Widen(setting.empty() ? std::string(kUpdateUrl) : setting);
    if (busy) return;
    updateNote = "Checking for updates...";
    StartJob([url] {
        jobWasCheck = true; jobOk = false;
        fs::path tmp = appDir.parent_path() / L"updates.tmp";
        std::error_code ec; fs::create_directories(tmp.parent_path(), ec);
        if (upd::Download(url, tmp, cancelJobs)) {
            jobManifest = upd::ParseManifest(tmp);
            jobOk = !jobManifest.empty();
            fs::remove(tmp, ec);
        }
    });
}
static void UpdateApps(const std::vector<int>& which) {
    std::vector<std::pair<int, upd::Entry>> list;
    for (int i : which) if (const upd::Entry* e = AppUpdate(i)) list.push_back({i, *e});
    if (list.empty()) return;
    StartJob([list] {
        std::string failed; std::error_code ec;
        for (auto& item : list) {
            fs::path target = appDir / apps[item.first].exe, fresh = target; fresh += L".new";
            // Replacing fails while the app is running, which leaves the old copy intact.
            if (!upd::DownloadVerified(item.second, fresh, cancelJobs) ||
                !MoveFileExW(fresh.c_str(), target.c_str(), MOVEFILE_REPLACE_EXISTING)) {
                fs::remove(fresh, ec);
                failed += std::string(failed.empty() ? "" : ", ") + apps[item.first].name;
            }
        }
        jobMessage = failed.empty() ? "Update complete" : "Not updated (close it and retry): " + failed;
    });
}
// Windows allows renaming a running .exe, but not overwriting it.
static bool SwapLauncher(const fs::path& fresh) {
    fs::path old = exeFile; old += L".old";
    if (!MoveFileExW(exeFile.c_str(), old.c_str(), MOVEFILE_REPLACE_EXISTING)) return false;
    if (MoveFileExW(fresh.c_str(), exeFile.c_str(), 0)) return true;
    MoveFileExW(old.c_str(), exeFile.c_str(), 0);
    return false;
}
static void UpdateLauncher() {
    const upd::Entry* found = LauncherUpdate();
    if (!found) return;
    upd::Entry e = *found;
    StartJob([e] {
        fs::path fresh = exeFile; fresh += L".new";
        if (!upd::DownloadVerified(e, fresh, cancelJobs)) { jobMessage = "Launcher download failed"; return; }
        if (SwapLauncher(fresh)) { jobRestart = true; return; }
        std::error_code ec; fs::remove(fresh, ec);
        jobMessage = "Could not replace the launcher (is its folder read-only?)";
    });
}
// ---- Automatic update at startup ----
struct Task { std::string label; upd::Entry entry; fs::path target; bool launcher; };
static std::vector<Task> tasks; // filled before the worker starts, read-only while it runs
static std::atomic<int> taskIndex{0};
static std::atomic<float> taskProgress{0.f};

static fs::path AttemptFile() { return appDir.parent_path() / L"launcher-update.txt"; }
static void StartAutoUpdate() {
    tasks.clear(); taskIndex = 0; taskProgress = 0.f;
    std::error_code ec;
    for (int i = 0; i < kAppCount; i++) {
        if (const upd::Entry* e = AppUpdate(i)) tasks.push_back({apps[i].name, *e, appDir / apps[i].exe, false});
        // Apps added by a newer launcher are not in the payload folder yet.
        const upd::Entry* m = FindEntry(apps[i].exe);
        if (m && !fs::exists(payloadDir / apps[i].exe, ec)) tasks.push_back({apps[i].name, *m, payloadDir / apps[i].exe, false});
    }
    // Launcher goes last because it restarts. Each download is tried once, so a release
    // with a wrong version number cannot cause an endless restart loop.
    if (const upd::Entry* e = LauncherUpdate())
        if (upd::ReadSetting(AttemptFile()) != e->sha256) tasks.push_back({"Better Launcher", *e, exeFile, true});
    if (tasks.empty()) { screen = Screen::Main; return; }
    StartJob([] {
        std::string failed; std::error_code ec;
        for (size_t i = 0; i < tasks.size() && !cancelJobs; i++) {
            const Task& t = tasks[i];
            taskIndex = (int)i; taskProgress = 0.f;
            fs::create_directories(t.target.parent_path(), ec);
            fs::path fresh = t.target; fresh += L".new";
            bool ok = upd::DownloadVerified(t.entry, fresh, cancelJobs, &taskProgress);
            if (ok && t.launcher) {
                ok = SwapLauncher(fresh);
                if (ok) { std::ofstream(AttemptFile()) << t.entry.sha256; jobRestart = true; }
            } else if (ok) ok = MoveFileExW(fresh.c_str(), t.target.c_str(), MOVEFILE_REPLACE_EXISTING) != 0;
            if (!ok) { fs::remove(fresh, ec); failed += (failed.empty() ? "" : ", ") + t.label; }
        }
        jobMessage = cancelJobs ? "Update skipped" : failed.empty() ? "Everything is up to date" : "Not updated: " + failed;
    });
}
static void PollJob(HWND hwnd) {
    if (!busy || !jobFinished) return;
    worker.join(); busy = false;
    if (jobWasCheck) {
        if (jobOk) {
            manifest = jobManifest; RefreshVersions();
            int n = UpdateCount();
            updateNote = n ? std::to_string(n) + " update(s) available" : "Everything is up to date";
            if (screen == Screen::Update) StartAutoUpdate();
            else if (n) Notify(updateNote);
        } else {
            updateNote = "Could not check for updates. Check your connection and try again.";
            if (screen == Screen::Update) { screen = Screen::Main; Notify("Could not check for updates"); }
        }
        return;
    }
    RefreshVersions();
    if (jobRestart) {
        ShellExecuteW(nullptr, L"open", exeFile.c_str(), nullptr, exeFile.parent_path().c_str(), SW_SHOWNORMAL);
        PostMessage(hwnd, WM_CLOSE, 0, 0);
        return;
    }
    int n = UpdateCount();
    updateNote = n ? std::to_string(n) + " update(s) available" : "Everything is up to date";
    if (screen == Screen::Update) screen = Screen::Main;
    Notify(jobMessage);
}
// Runs once, the first time the main screen is shown (so only after the terms are accepted).
static void FirstMainScreen() {
    fs::path marker = appDir.parent_path() / L"shortcut-created.txt";
    std::error_code ec;
    if (!fs::exists(marker, ec) && upd::CreateDesktopShortcut(exeFile, L"Better Launcher")) {
        fs::create_directories(marker.parent_path(), ec);
        std::ofstream(marker) << "1"; // so a deleted shortcut stays deleted
    }
    RefreshVersions();
    screen = Screen::Update;
    CheckForUpdates();
}
// ---- App icons: PNGs embedded through app.rc ----
static ID3D11ShaderResourceView* icons[kAppCount] = {};
static ID3D11ShaderResourceView* LoadIcon256(IWICImagingFactory* wic, const wchar_t* name) {
    HRSRC res = FindResourceW(nullptr, name, MAKEINTRESOURCEW(10)); // 10 = RCDATA
    if (!res) return nullptr;
    BYTE* data = (BYTE*)LockResource(LoadResource(nullptr, res));
    IWICStream* stream = nullptr; IWICBitmapDecoder* dec = nullptr; IWICBitmapFrameDecode* frame = nullptr;
    IWICFormatConverter* conv = nullptr; ID3D11ShaderResourceView* view = nullptr;
    std::vector<BYTE> px(256 * 256 * 4);
    if (SUCCEEDED(wic->CreateStream(&stream)) &&
        SUCCEEDED(stream->InitializeFromMemory(data, SizeofResource(nullptr, res))) &&
        SUCCEEDED(wic->CreateDecoderFromStream(stream, nullptr, WICDecodeMetadataCacheOnLoad, &dec)) &&
        SUCCEEDED(dec->GetFrame(0, &frame)) && SUCCEEDED(wic->CreateFormatConverter(&conv)) &&
        SUCCEEDED(conv->Initialize(frame, GUID_WICPixelFormat32bppRGBA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom)) &&
        SUCCEEDED(conv->CopyPixels(nullptr, 256 * 4, (UINT)px.size(), px.data()))) {
        // Full mip chain so the small card icons stay sharp.
        D3D11_TEXTURE2D_DESC td = {}; td.Width = td.Height = 256; td.ArraySize = 1; td.SampleDesc.Count = 1;
        td.Format = DXGI_FORMAT_R8G8B8A8_UNORM; td.BindFlags = D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_RENDER_TARGET;
        td.MiscFlags = D3D11_RESOURCE_MISC_GENERATE_MIPS;
        ID3D11Texture2D* tex = nullptr;
        if (SUCCEEDED(g_device->CreateTexture2D(&td, nullptr, &tex))) {
            if (SUCCEEDED(g_device->CreateShaderResourceView(tex, nullptr, &view))) {
                g_context->UpdateSubresource(tex, 0, nullptr, px.data(), 256 * 4, 0);
                g_context->GenerateMips(view);
            }
            tex->Release();
        }
    }
    if (conv) conv->Release(); if (frame) frame->Release(); if (dec) dec->Release(); if (stream) stream->Release();
    return view;
}
static void LoadIcons() {
    static const wchar_t* names[] = {L"NOTEPAD",L"EXPLORER",L"CALCULATOR",L"GRID",L"DECK",L"CANVAS",L"CLOCK",L"CONVERTER",L"PASSWORDS",
        L"TASKS",L"COLORS",L"PHOTOS",L"FOCUS",L"CALENDAR"};
    static_assert(sizeof(names) / sizeof(names[0]) == kAppCount, "one icon per app");
    IWICImagingFactory* wic = nullptr;
    if (FAILED(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&wic)))) return;
    for (int i = 0; i < kAppCount; i++) icons[i] = LoadIcon256(wic, names[i]);
    wic->Release();
}
static void AppCard(int idx, float w) {
    App& a=apps[idx]; ImGui::PushID(idx);
    ImVec2 p=ImGui::GetCursorScreenPos();
    ImGui::InvisibleButton("card",ImVec2(w,238));
    bool hover=ImGui::IsItemHovered(); ImDrawList* d=ImGui::GetWindowDrawList();
    RoundedRect(d,p,ImVec2(w,238),hover?IM_COL32(34,42,49,255):IM_COL32(28,35,42,255),15);
    ImU32 edge=hover?IM_COL32(61,78,82,255):IM_COL32(43,52,59,255);
    d->AddRect(p,ImVec2(p.x+w,p.y+238),edge,15,0,1);
    ImVec2 ip(p.x+18,p.y+18);
    if(icons[idx]) d->AddImage((ImTextureID)(intptr_t)icons[idx],ImVec2(p.x+14,p.y+12),ImVec2(p.x+74,p.y+72));
    else {
    RoundedRect(d,ip,ImVec2(48,48),ImGui::ColorConvertFloat4ToU32(a.tint),12);
    ImVec2 gs=ImGui::CalcTextSize(a.glyph);
    d->AddText(ImVec2(ip.x+(48-gs.x)*.5f,ip.y+(48-gs.y)*.5f-1),IM_COL32(255,255,255,255),a.glyph);
    }
    d->AddText(ImVec2(p.x+18,p.y+82),IM_COL32(239,243,245,255),a.name);
    d->AddText(ImVec2(p.x+18,p.y+108),IM_COL32(151,162,170,255),a.description);
    d->AddText(ImVec2(p.x+18,p.y+139),IM_COL32(112,126,136,255),installedVersion[idx].empty()?a.version:installedVersion[idx].c_str());
    bool installed=Installed(a);
    const upd::Entry* update=AppUpdate(idx);
    const char* state=update?"UPDATE AVAILABLE":installed?"INSTALLED":"READY TO INSTALL";
    d->AddCircleFilled(ImVec2(p.x+24,p.y+171),3,installed?IM_COL32(75,203,151,255):IM_COL32(126,139,149,255));
    d->AddText(ImVec2(p.x+35,p.y+165),IM_COL32(151,165,171,255),state);
    ImGui::SetCursorScreenPos(ImVec2(p.x+18,p.y+190));
    bool updating=section==2 && update;
    if(SoftButton(updating?"Update":installed?"Open application":"Install",ImVec2(w-36,34),IM_COL32(42,151,123,255),IM_COL32(51,177,143,255))) {
        if(updating) UpdateApps({idx}); else OpenApp(a);
    }
    ImGui::PopID();
}
static void ApplyStyle() {
    ImGuiStyle& s=ImGui::GetStyle();
    s.WindowRounding=16; s.ChildRounding=13; s.FrameRounding=8; s.PopupRounding=10;
    s.ScrollbarRounding=10; s.GrabRounding=8; s.TabRounding=8;
    s.WindowPadding=ImVec2(0,0); s.FramePadding=ImVec2(12,9); s.ItemSpacing=ImVec2(10,12);
    s.Colors[ImGuiCol_Text]=ImVec4(.91f,.93f,.94f,1);
    s.Colors[ImGuiCol_TextDisabled]=ImVec4(.48f,.53f,.57f,1);
    s.Colors[ImGuiCol_WindowBg]=ImVec4(.055f,.067f,.078f,1);
    s.Colors[ImGuiCol_ChildBg]=ImVec4(.075f,.088f,.10f,1);
    s.Colors[ImGuiCol_FrameBg]=ImVec4(.11f,.13f,.15f,1);
    s.Colors[ImGuiCol_FrameBgHovered]=ImVec4(.15f,.19f,.20f,1);
    s.Colors[ImGuiCol_FrameBgActive]=ImVec4(.17f,.22f,.22f,1);
    s.Colors[ImGuiCol_Border]=ImVec4(.16f,.19f,.21f,1);
    s.Colors[ImGuiCol_ScrollbarBg]=ImVec4(.06f,.07f,.08f,1);
    s.Colors[ImGuiCol_ScrollbarGrab]=ImVec4(.22f,.27f,.29f,1);
    s.Colors[ImGuiCol_CheckMark]=ImVec4(.30f,.78f,.62f,1);
    s.Colors[ImGuiCol_SliderGrab]=ImVec4(.30f,.78f,.62f,1);
    s.Colors[ImGuiCol_Button]=ImVec4(.13f,.48f,.39f,1);
    s.Colors[ImGuiCol_ButtonHovered]=ImVec4(.18f,.61f,.49f,1);
    s.Colors[ImGuiCol_ButtonActive]=ImVec4(.16f,.55f,.45f,1);
    s.Colors[ImGuiCol_Header]=ImVec4(.15f,.22f,.22f,1);
    s.Colors[ImGuiCol_HeaderHovered]=ImVec4(.19f,.29f,.27f,1);
    s.Colors[ImGuiCol_Separator]=ImVec4(.15f,.18f,.20f,1);
}
// ---- Startup: loading screen and Terms of Service ----
// Raise kTermsVersion after changing the terms so everyone is asked again.
static const int kTermsVersion = 2;
static bool termsAccepted = false;
static bool termsScrolled = false;
static bool termsChecked = false;
static int termsFrames = 0;
static float loadTime = 0.f;
static int loadStep = 0;
static int missingPayloads = 0;
static HWND g_hwnd = nullptr;

struct TermsSection { const char* title; const char* body; };
static const TermsSection kTerms[] = {
    {"1. Acceptance", "By selecting Accept you agree to these terms. If you do not agree, select Decline and the launcher will close."},
    {"2. What the launcher does", "Better Launcher installs and opens the Better apps included in its payload folder. Installed apps are copied to %LOCALAPPDATA%\\BetterLauncher\\apps on this computer. It also creates a desktop shortcut and checks for updates."},
    {"3. License", "You may use the launcher and the included apps on your own devices. Do not sell them or present them as your own work without permission from the publisher."},
    {"4. Your files", "Some Better apps can create, change, move or delete files. You are responsible for what you do with them and for keeping backups of important data."},
    {"5. Data", "The launcher stores installed apps and your acceptance of these terms locally on this computer. To check for and download updates, the launcher connects to the publisher's update server, which receives your IP address like any web server does."},
    {"6. No warranty", "The software is provided as is, without any promise that it is free of errors or fit for a particular purpose."},
    {"7. Liability", "As far as the law allows, the publisher is not liable for damage or data loss caused by using the software. Rights you have by law are not affected."},
    {"8. Changes", "These terms may be updated. If they change, you will be asked to accept the new version at the next start."}
};

static fs::path TermsFile() { return appDir.parent_path() / L"terms-accepted.txt"; }
static bool LoadAcceptance() {
    std::ifstream in(TermsFile()); int version = 0;
    return (in >> version) && version >= kTermsVersion;
}
static bool SaveAcceptance() {
    std::error_code ec; fs::create_directories(appDir.parent_path(), ec);
    std::ofstream out(TermsFile(), std::ios::trunc);
    out << kTermsVersion; out.close();
    return !out.fail();
}
static void CenteredText(const char* text, float y, ImVec4 color, float scale = 1.f) {
    ImGui::SetWindowFontScale(scale);
    ImGui::SetCursorPos(ImVec2(((float)g_width - ImGui::CalcTextSize(text).x) * .5f, y));
    ImGui::TextColored(color, "%s", text);
    ImGui::SetWindowFontScale(1.f);
}
static void BeginFullScreen(const char* id) {
    ImGui::SetNextWindowPos(ImVec2(0,0));
    ImGui::SetNextWindowSize(ImVec2((float)g_width,(float)g_height));
    ImGui::Begin(id, nullptr, ImGuiWindowFlags_NoDecoration|ImGuiWindowFlags_NoMove|ImGuiWindowFlags_NoSavedSettings);
}
static void RenderLoading() {
    static const char* labels[] = {"Starting up...","Preparing your app folder...","Checking app packages...","Reading your settings...","Ready"};
    const float duration = 1.8f; // minimum time, so the screen does not just flash
    float dt = std::min(ImGui::GetIO().DeltaTime, 0.05f);
    loadTime += dt;

    // Run one real startup task each time the bar passes the next quarter.
    if (loadStep < 4 && loadTime >= duration * (loadStep + 1) / 5.f) {
        std::error_code ec;
        if (loadStep == 1) fs::create_directories(appDir, ec);
        if (loadStep == 2) { missingPayloads = 0; for (auto& a : apps) if (!fs::exists(payloadDir / a.exe, ec)) missingPayloads++; }
        if (loadStep == 3) termsAccepted = LoadAcceptance();
        loadStep++;
    }

    BeginFullScreen("Loading");
    ImDrawList* d = ImGui::GetWindowDrawList();
    ImVec2 c((float)g_width * .5f, (float)g_height * .5f);
    ImVec2 logo(c.x, c.y - 110);
    d->AddCircleFilled(logo, 36, IM_COL32(30,48,46,255), 48);
    float angle = (float)ImGui::GetTime() * 4.f;
    d->PathArcTo(logo, 46, angle, angle + 1.8f, 32);
    d->PathStroke(IM_COL32(55,197,158,255), 0, 3.f);
    ImGui::SetWindowFontScale(2.2f);
    ImVec2 bs = ImGui::CalcTextSize("B");
    d->AddText(ImGui::GetFont(), ImGui::GetFontSize(), ImVec2(logo.x - bs.x*.5f, logo.y - bs.y*.5f), IM_COL32(82,208,164,255), "B");
    ImGui::SetWindowFontScale(1.f);

    CenteredText("BETTER LAUNCHER", c.y - 30, ImVec4(.91f,.93f,.94f,1), 1.7f);
    float progress = std::min(loadTime / duration, 1.f);
    ImVec2 bar(c.x - 160, c.y + 34);
    RoundedRect(d, bar, ImVec2(320,6), IM_COL32(35,43,50,255), 3);
    RoundedRect(d, bar, ImVec2(320 * progress,6), IM_COL32(55,197,158,255), 3);
    CenteredText(labels[loadStep], c.y + 56, ImVec4(.53f,.59f,.63f,1));
    ImGui::End();

    if (progress >= 1.f && loadStep >= 4) {
        screen = termsAccepted ? Screen::Main : Screen::Terms;
        if (missingPayloads > 0) Notify(std::to_string(missingPayloads) + " app package(s) missing");
    }
}
static void RenderTerms() {
    BeginFullScreen("Terms");
    float w = std::min(720.f, (float)g_width - 48.f);
    float x = ((float)g_width - w) * .5f;
    CenteredText("Terms of Service", 36, ImVec4(.91f,.93f,.94f,1), 1.8f);
    CenteredText(termsAccepted ? "You have accepted these terms." : "Please read to the end before you continue.", 78, ImVec4(.53f,.59f,.63f,1));

    ImGui::SetCursorPos(ImVec2(x, 112));
    ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, ImVec2(24,20));
    ImGui::BeginChild("TermsText", ImVec2(w, std::max(120.f, (float)g_height - 238.f)), true);
    for (const auto& t : kTerms) {
        ImGui::TextColored(ImVec4(.32f,.79f,.64f,1), "%s", t.title);
        ImGui::TextWrapped("%s", t.body);
        ImGui::Dummy(ImVec2(0,8));
    }
    // Scroll limits are only known after a couple of frames.
    if (++termsFrames > 2 && ImGui::GetScrollY() >= ImGui::GetScrollMaxY() - 4.f) termsScrolled = true;
    ImGui::EndChild();
    ImGui::PopStyleVar();

    float y = (float)g_height - 104.f;
    if (termsAccepted) {
        ImGui::SetCursorPos(ImVec2(x + w - 130, y + 34));
        if (SoftButton("Back", ImVec2(130,40), IM_COL32(42,151,123,255), IM_COL32(51,177,143,255))) screen = Screen::Main;
    } else {
        ImGui::SetCursorPos(ImVec2(x, y));
        ImGui::BeginDisabled(!termsScrolled);
        ImGui::Checkbox("I have read and accept the Terms of Service", &termsChecked);
        ImGui::EndDisabled();

        ImGui::SetCursorPos(ImVec2(x + w - 270, y + 34));
        if (SoftButton("Decline", ImVec2(120,40), IM_COL32(43,52,59,255), IM_COL32(61,72,80,255))) PostMessage(g_hwnd, WM_CLOSE, 0, 0);
        ImGui::SetCursorPos(ImVec2(x + w - 140, y + 34));
        ImGui::BeginDisabled(!termsChecked);
        if (SoftButton("Accept", ImVec2(140,40), termsChecked ? IM_COL32(42,151,123,255) : IM_COL32(32,60,55,255), IM_COL32(51,177,143,255),
                       termsChecked ? IM_COL32(245,248,247,255) : IM_COL32(120,140,136,255))) {
            termsAccepted = true; screen = Screen::Main;
            if (!SaveAcceptance()) Notify("Could not save your choice; you will be asked again");
        }
        ImGui::EndDisabled();
    }
    ImGui::End();
}
static void RenderUpdate() {
    BeginFullScreen("Updating");
    ImDrawList* d = ImGui::GetWindowDrawList();
    ImVec2 c((float)g_width * .5f, (float)g_height * .5f);
    bool downloading = busy && !jobWasCheck && !tasks.empty();
    float angle = (float)ImGui::GetTime() * 4.f;
    d->PathArcTo(ImVec2(c.x, c.y - 110), 40, angle, angle + 4.2f, 40);
    d->PathStroke(IM_COL32(55,197,158,255), 0, 4.f);
    CenteredText(downloading ? "Updating" : "Checking for updates", c.y - 36, ImVec4(.91f,.93f,.94f,1), 1.7f);
    if (downloading) {
        int i = taskIndex; float p = std::min(taskProgress.load(), 1.f);
        ImVec2 bar(c.x - 160, c.y + 24);
        RoundedRect(d, bar, ImVec2(320,6), IM_COL32(35,43,50,255), 3);
        if (p > 0.f) RoundedRect(d, bar, ImVec2(320 * p,6), IM_COL32(55,197,158,255), 3);
        std::string line = tasks[i].label + " " + tasks[i].entry.version + "  (" + std::to_string(i + 1) + " of " +
                           std::to_string(tasks.size()) + ")  " + std::to_string((int)(p * 100)) + "%";
        CenteredText(line.c_str(), c.y + 46, ImVec4(.53f,.59f,.63f,1));
    }
    ImGui::SetCursorPos(ImVec2(c.x - 60, c.y + 96));
    if (SoftButton("Skip", ImVec2(120,36), IM_COL32(43,52,59,255), IM_COL32(61,72,80,255))) {
        if (downloading) cancelJobs = true; // screen closes when the worker stops
        else screen = Screen::Main;
    }
    ImGui::End();
}
static void RenderUI() {
    ImGui::SetNextWindowPos(ImVec2(0,0)); ImGui::SetNextWindowSize(ImVec2((float)g_width,(float)g_height));
    ImGui::Begin("Root",nullptr,ImGuiWindowFlags_NoDecoration|ImGuiWindowFlags_NoMove|ImGuiWindowFlags_NoSavedSettings|ImGuiWindowFlags_NoBringToFrontOnFocus);
    ImDrawList* bg=ImGui::GetWindowDrawList();
    bg->AddRectFilled(ImVec2(0,0),ImVec2((float)g_width,(float)g_height),IM_COL32(14,18,22,255));
    // Sidebar
    ImGui::SetCursorPos(ImVec2(0,0)); ImGui::BeginChild("Sidebar",ImVec2(226,(float)g_height),false,ImGuiWindowFlags_NoScrollbar);
    ImDrawList* sd=ImGui::GetWindowDrawList(); sd->AddRectFilled(ImGui::GetWindowPos(),ImVec2(226,(float)g_height),IM_COL32(19,24,29,255));
    ImGui::SetCursorPos(ImVec2(24,28));
    ImGui::TextColored(ImVec4(.32f,.79f,.64f,1),"B"); ImGui::SameLine(); ImGui::SetCursorPosY(29); ImGui::Text("BETTER");
    ImGui::SetCursorPos(ImVec2(24,51)); ImGui::TextColored(ImVec4(.48f,.55f,.59f,1),"YOUR DESKTOP, REFINED");
    ImGui::SetCursorPos(ImVec2(16,108)); ImGui::TextColored(ImVec4(.38f,.44f,.48f,1),"LIBRARY");
    ImGui::SetCursorPos(ImVec2(12,136)); if(NavItem("▦","All applications",section==0)) section=0;
    ImGui::SetCursorPos(ImVec2(12,184)); if(NavItem("✓","Installed",section==1)) section=1;
    ImGui::SetCursorPos(ImVec2(12,232)); std::string updatesLabel="Updates"; if(UpdateCount()) updatesLabel+=" ("+std::to_string(UpdateCount())+")";
    if(NavItem("↻",updatesLabel.c_str(),section==2)) section=2;
    ImGui::SetCursorPos(ImVec2(12,(float)g_height-128)); if(NavItem("i","Terms of Service",false)) { screen=Screen::Terms; termsFrames=0; }
    ImGui::SetCursorPos(ImVec2(24,(float)g_height-72)); ImGui::TextColored(ImVec4(.40f,.48f,.52f,1),"BETTER LAUNCHER");
    ImGui::SetCursorPos(ImVec2(24,(float)g_height-49)); ImGui::TextColored(ImVec4(.32f,.39f,.43f,1),"Version %s",kLauncherVersion);
    ImGui::EndChild();
    // Main content
    ImGui::SetCursorPos(ImVec2(226,0)); ImGui::BeginChild("Content",ImVec2((float)g_width-226,(float)g_height),false);
    ImGui::SetCursorPos(ImVec2(34,28)); ImGui::TextColored(ImVec4(.48f,.56f,.60f,1),"WORKSPACE  /  APPLICATIONS");
    ImGui::SetCursorPos(ImVec2(34,58)); ImGui::Text(section==1?"Your installed apps":section==2?"Available updates":"Your applications");
    ImGui::SetCursorPos(ImVec2(34,91)); ImGui::TextColored(ImVec4(.53f,.59f,.63f,1),"Everything you need, in one quiet and organized place.");
    ImGui::SetCursorPos(ImVec2((float)g_width-470-226,48)); ImGui::SetNextItemWidth(210);
    ImGui::InputTextWithHint("##search","Search applications...",searchText,sizeof(searchText));
    ImGui::SetCursorPos(ImVec2((float)g_width-240-226,48));
    if(section==2) {
        if(SoftButton("Update all",ImVec2(112,36),IM_COL32(42,151,123,255),IM_COL32(51,177,143,255))) {
            std::vector<int> all; for(int i=0;i<kAppCount;i++) all.push_back(i);
            UpdateApps(all);
        }
        ImGui::SetCursorPos(ImVec2((float)g_width-118-226,48));
        if(SoftButton("Check again",ImVec2(96,36),IM_COL32(43,52,59,255),IM_COL32(61,72,80,255))) CheckForUpdates();
    } else if(SoftButton("Install all",ImVec2(112,36),IM_COL32(42,151,123,255),IM_COL32(51,177,143,255))) {
        for(auto& a:apps) if(!Installed(a)) Install(a);
    }
    ImGui::SetCursorPos(ImVec2(34,152)); ImGui::TextColored(ImVec4(.38f,.46f,.50f,1),section==1?"INSTALLED APPLICATIONS":section==2?"UPDATES":"ALL APPLICATIONS");
    float avail=ImGui::GetContentRegionAvail().x-68; float gap=16; int cols=(int)((avail+gap)/(270+gap)); if(cols<1) cols=1; if(cols>3) cols=3;
    float cardW=(avail-gap*(cols-1))/cols;
    int shown=0;
    float top=184;
    if(section==2) {
        ImGui::SetCursorPos(ImVec2(34,180)); ImGui::TextColored(ImVec4(.53f,.59f,.63f,1),"%s",busy?"Working...":updateNote.c_str());
        top=214;
        if(const upd::Entry* e=LauncherUpdate()) {
            ImGui::SetCursorPos(ImVec2(34,214)); ImGui::Text("Better Launcher %s is available", e->version.c_str());
            ImGui::SetCursorPos(ImVec2(34,240));
            if(SoftButton("Update and restart",ImVec2(180,34),IM_COL32(42,151,123,255),IM_COL32(51,177,143,255))) UpdateLauncher();
            top=292;
        }
    }
    for(int i=0;i<kAppCount;i++) {
        bool match=(!searchText[0] || std::string(apps[i].name).find(searchText)!=std::string::npos);
        if(section==1 && !Installed(apps[i])) match=false;
        if(section==2 && !AppUpdate(i)) match=false;
        if(!match) continue;
        int col=shown%cols,row=shown/cols;
        ImGui::SetCursorPos(ImVec2(34+col*(cardW+gap),top+row*250));
        AppCard(i,cardW); shown++;
    }
    if(shown==0 && section!=2) { ImGui::SetCursorPos(ImVec2(34,210)); ImGui::TextColored(ImVec4(.52f,.58f,.61f,1),"No applications match your search."); }
    ImGui::EndChild();
    if(toastTimer>0) {
        toastTimer-=ImGui::GetIO().DeltaTime;
        ImVec2 p((float)g_width-340,(float)g_height-70);
        RoundedRect(bg,p,ImVec2(310,42),IM_COL32(35,49,48,245),10);
        bg->AddCircleFilled(ImVec2(p.x+18,p.y+21),4,IM_COL32(82,208,158,255));
        bg->AddText(ImVec2(p.x+32,p.y+14),IM_COL32(229,240,236,255),statusText.c_str());
    }
    ImGui::End();
}
static void CreateTarget() {
    ID3D11Texture2D* back=nullptr; g_swap->GetBuffer(0,IID_PPV_ARGS(&back));
    g_device->CreateRenderTargetView(back,nullptr,&g_target); back->Release();
}
static void CleanupTarget(){if(g_target){g_target->Release();g_target=nullptr;}}
static HRESULT CreateDeviceD3D(HWND hWnd) {
    DXGI_SWAP_CHAIN_DESC sd={}; sd.BufferCount=2; sd.BufferDesc.Format=DXGI_FORMAT_R8G8B8A8_UNORM;
    sd.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT; sd.OutputWindow=hWnd; sd.SampleDesc.Count=1;
    sd.Windowed=TRUE; sd.SwapEffect=DXGI_SWAP_EFFECT_DISCARD;
    UINT flags=0;
#ifdef _DEBUG
    flags|=D3D11_CREATE_DEVICE_DEBUG;
#endif
    D3D_FEATURE_LEVEL level;
    return D3D11CreateDeviceAndSwapChain(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,flags,nullptr,0,D3D11_SDK_VERSION,&sd,&g_swap,&g_device,&level,&g_context);
}
static void CleanupDevice(){CleanupTarget();if(g_swap)g_swap->Release();if(g_context)g_context->Release();if(g_device)g_device->Release();}
extern IMGUI_IMPL_API LRESULT ImGui_ImplWin32_WndProcHandler(HWND,UINT,WPARAM,LPARAM);
static LRESULT WINAPI WndProc(HWND h,UINT m,WPARAM w,LPARAM l) {
    if(ImGui_ImplWin32_WndProcHandler(h,m,w,l)) return true;
    switch(m) {
    case WM_SIZE: if(g_device && w!=SIZE_MINIMIZED){g_width=LOWORD(l);g_height=HIWORD(l);CleanupTarget();g_swap->ResizeBuffers(0,(UINT)g_width,(UINT)g_height,DXGI_FORMAT_UNKNOWN,0);CreateTarget();} return 0;
    case WM_SYSCOMMAND: if((w&0xfff0)==SC_KEYMENU)return 0; break;
    case WM_DESTROY: PostQuitMessage(0); return 0;
    }
    return DefWindowProc(h,m,w,l);
}
int WINAPI WinMain(HINSTANCE instance,HINSTANCE,LPSTR,int) {
    appDir=LocalAppDir();
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    wchar_t exePath[MAX_PATH] = {};
    GetModuleFileNameW(nullptr, exePath, MAX_PATH);
    exeFile=exePath;
    { std::error_code ec; fs::path old=exeFile; old+=L".old"; fs::remove(old,ec); } // left by a self-update
    payloadDir=fs::path(exePath).parent_path()/L"payload";
    WNDCLASSEX wc={sizeof(wc),CS_CLASSDC,WndProc,0,0,instance,nullptr,nullptr,nullptr,nullptr,_T("BetterLauncherImGui"),nullptr};
    RegisterClassEx(&wc);
    HWND hwnd=CreateWindow(wc.lpszClassName,_T("Better Launcher"),WS_OVERLAPPEDWINDOW,100,100,1440,900,nullptr,nullptr,wc.hInstance,nullptr);
    if(CreateDeviceD3D(hwnd)<0){CleanupDevice();UnregisterClass(wc.lpszClassName,wc.hInstance);return 1;}
    g_hwnd=hwnd; CreateTarget(); ShowWindow(hwnd,SW_SHOWDEFAULT); UpdateWindow(hwnd);
    // Ask Windows 11 for rounded outer window corners as well.
    DWORD cornerPreference = 2; // DWMWCP_ROUND
    DwmSetWindowAttribute(hwnd, 33, &cornerPreference, sizeof(cornerPreference));
    IMGUI_CHECKVERSION(); ImGui::CreateContext(); ApplyStyle();
    ImGui_ImplWin32_Init(hwnd); ImGui_ImplDX11_Init(g_device,g_context);
    LoadIcons();
    bool done=false, mainStarted=false; MSG msg;
    while(!done) {
        while(PeekMessage(&msg,nullptr,0,0,PM_REMOVE)){TranslateMessage(&msg);DispatchMessage(&msg);if(msg.message==WM_QUIT)done=true;}
        if(done)break;
        if(screen==Screen::Main && !mainStarted) { mainStarted=true; FirstMainScreen(); }
        PollJob(hwnd);
        if(versionsDirty) { versionsDirty=false; RefreshVersions(); }
        ImGui_ImplDX11_NewFrame(); ImGui_ImplWin32_NewFrame(); ImGui::NewFrame();
        if(screen==Screen::Loading) RenderLoading();
        else if(screen==Screen::Terms) RenderTerms();
        else if(screen==Screen::Update) RenderUpdate();
        else RenderUI();
        ImGui::Render();
        const float clear[4]={.055f,.067f,.078f,1.f}; g_context->OMSetRenderTargets(1,&g_target,nullptr);
        g_context->ClearRenderTargetView(g_target,clear); ImGui_ImplDX11_RenderDrawData(ImGui::GetDrawData());
        g_swap->Present(1,0);
    }
    cancelJobs=true; if(worker.joinable()) worker.join();
    for(auto* v:icons) if(v) v->Release();
    CoUninitialize();
    ImGui_ImplDX11_Shutdown();ImGui_ImplWin32_Shutdown();ImGui::DestroyContext();CleanupDevice();
    DestroyWindow(hwnd);UnregisterClass(wc.lpszClassName,wc.hInstance);return 0;
}
