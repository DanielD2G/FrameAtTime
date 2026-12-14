#pragma once
#include <windows.h>
#include <psapi.h>
#include <algorithm>
#include <cwctype>
#include <iterator>

// Anticheat modules. A process that loads any of them is never paced by injection:
// Frame At Time refuses instead of trying to hide from the protection.
// Keep in sync with App/Injector.cs.
namespace frame_at_time::shield {
inline constexpr const wchar_t *modules[]{
    L"easyanticheat", L"eac_", L"eosac", L"beclient", L"bedaisy", L"battleye", L"vgc", L"vgk",
    L"xigncode", L"x3.xem", L"npggnt", L"gameguard", L"ace-", L"acebase", L"sguard", L"equ8",
    L"faceit", L"esea", L"pbcl", L"punkbuster", L"mhyprot", L"atvi-", L"randgrid", L"nprotect",
    L"hackshield", L"ahnhs", L"wellbia", L"ricochet", L"theia", L"anticheat"};

inline bool prefixed(const wchar_t *name,const wchar_t *prefix) noexcept {
    for(;*prefix;++name,++prefix) if(std::towlower(*name)!=*prefix) return false;
    return true;
}

inline bool flagged(const wchar_t *file) noexcept {
    for(auto prefix:modules) if(prefixed(file,prefix)) return true;
    for(const wchar_t *p=file;*p;++p) if(prefixed(p,L"anticheat")) return true;
    return false;
}

inline bool protectedProcess() noexcept {
    HMODULE loaded[1024];
    DWORD bytes=0;
    const HANDLE self=GetCurrentProcess();
    if(!K32EnumProcessModules(self,loaded,sizeof loaded,&bytes)) return true;
    const DWORD count=(std::min)(bytes/static_cast<DWORD>(sizeof(HMODULE)),static_cast<DWORD>(std::size(loaded)));
    for(DWORD i=0;i<count;++i) {
        wchar_t name[MAX_PATH];
        if(K32GetModuleBaseNameW(self,loaded[i],name,MAX_PATH) && flagged(name)) return true;
    }
    return false;
}
}
