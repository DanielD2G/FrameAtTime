#pragma once
#include "FramePacer.hpp"
#include <bit>

namespace frame_at_time {
// Loaded by the renderer that owns the window. Never attaches to another process.
class PacerClient {
    using Create=void *(*)(HWND);
    using Present=void (*)(void *);
    using Presented=void (*)(void *,HRESULT);
    using Destroy=void (*)(void *);
    HMODULE module=nullptr;
    void *stream=nullptr;
    Present frame=nullptr;
    Presented done=nullptr;
    Destroy destroy=nullptr;
public:
    PacerClient()=default;
    PacerClient(const PacerClient &)=delete;
    PacerClient &operator=(const PacerClient &)=delete;
    ~PacerClient() { disconnect(); }

    bool connect(HWND window,Session mode=Session::Unknown) noexcept {
        disconnect();
        DWORD owner=0;
        if(mode!=Session::OfflineOptIn || !window || !GetWindowThreadProcessId(window,&owner)
            || owner!=GetCurrentProcessId()) return false;
        module=LoadLibraryExW(L"FrameAtTime.Pacer.dll",nullptr,
            LOAD_LIBRARY_SEARCH_APPLICATION_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
        if(!module) return false;
        auto create=std::bit_cast<Create>(GetProcAddress(module,"FrameAtTimeCreate"));
        frame=std::bit_cast<Present>(GetProcAddress(module,"FrameAtTimePresent"));
        done=std::bit_cast<Presented>(GetProcAddress(module,"FrameAtTimePresented"));
        destroy=std::bit_cast<Destroy>(GetProcAddress(module,"FrameAtTimeDestroy"));
        if(create && frame && destroy && (stream=create(window))) return true;
        disconnect();
        return false;
    }
    void beforePresent() noexcept { if(stream) frame(stream); }
    void afterPresent(HRESULT result) noexcept { if(stream && done) done(stream,result); }
    void disconnect() noexcept {
        if(stream) destroy(stream);
        stream=nullptr;
        frame=nullptr;
        done=nullptr;
        destroy=nullptr;
        if(module) FreeLibrary(module);
        module=nullptr;
    }
};
}
