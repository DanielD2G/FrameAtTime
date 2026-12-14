#pragma once
#define NOMINMAX
#include <algorithm>
#include "FramePacer.hpp"
#include "AutoRate.hpp"
#include <new>
#include <cwchar>

using namespace frame_at_time;

// One producer per game window. No game pointers or executable data cross this boundary.
// The desktop can only set an integer limit (negative = Auto) and renew its lease.
struct Reading {
    LONG sequence, rate;
    Tick elapsed, work;
};
struct Channel {
    LONG version, command, heartbeat, written;
    Reading samples[512];
};
static_assert(sizeof(Channel)==16+512*24);

struct Stream {
    HANDLE mapping=nullptr;
    Channel *channel=nullptr;
    Pacer pacer;
    const Tick hz=frequency();
    Tick last=0, lastElapsed=0, lastWork=0;
    LONG previous=0;
    AutoFrames autoRate{{0,1}};

    explicit Stream(HWND window) noexcept {
        DWORD pid=0;
        if (!window || !GetWindowThreadProcessId(window,&pid) || pid!=GetCurrentProcessId()) return;
        wchar_t name[100];
        swprintf_s(name,L"Local\\FrameAtTime_Present1_%lu_%llu",pid,reinterpret_cast<uintptr_t>(window));
        mapping=CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,sizeof(Channel),name);
        if(!mapping || GetLastError()==ERROR_ALREADY_EXISTS) return;
        channel=static_cast<Channel *>(MapViewOfFile(mapping,FILE_MAP_WRITE,0,0,sizeof(Channel)));
        if(channel) InterlockedExchange(&channel->version,1);
    }
    ~Stream() {
        if(channel) {
            InterlockedExchange(&channel->version,0);
            UnmapViewOfFile(channel);
        }
        if(mapping) CloseHandle(mapping);
    }
    void present() noexcept {
        if(!channel) return;
        LONG cmd=InterlockedCompareExchange(&channel->command,0,0);
        const DWORD beat=static_cast<DWORD>(InterlockedCompareExchange(&channel->heartbeat,0,0));
        if(GetTickCount()-beat>2000 || cmd < -1000 || cmd > 1000 || (cmd>-20 && cmd<20)) cmd=0;
        const auto before=now();
        const Tick work=(std::max)(Tick{1},before-last); // Previous Present, simulation and rendering. Excludes our own wait.
        const bool changed=cmd!=previous || !last;
        if(changed || work>hz/2) {
            previous=cmd;
            if(changed) autoRate.reset({static_cast<unsigned>(cmd<0?-cmd:0),1});
            else autoRate.resetHistory(); // Keep the learned cap across pauses.
            last=lastElapsed=0;
            pacer.wait(0);
        }
        // Submit matched elapsed/work samples before waiting so any spare
        // time can absorb window processing and it stays out of Present timing.
        if(cmd<0 && lastElapsed) autoRate.observe(1000.*lastElapsed/hz,1000.*lastWork/hz);
        const int target=cmd<0 ? autoRate.target() : cmd;
        if(target) pacer.wait(target,Session::OfflineOptIn,cmd<0?last:0);
        const auto stamp=now();
        if(last) {
            if(cmd<0) {
                lastElapsed=stamp-last;
                lastWork=work;
            }
            const LONG seq=static_cast<LONG>(static_cast<DWORD>(InterlockedCompareExchange(&channel->written,0,0))+1u);
            auto &slot=channel->samples[static_cast<unsigned>(seq)%512];
            InterlockedExchange(&slot.sequence,0);
            slot.rate=cmd<0?-target:target;
            slot.elapsed=stamp-last;
            slot.work=work;
            InterlockedExchange(&slot.sequence,seq);
            InterlockedExchange(&channel->written,seq);
        }
        last=stamp;
    }
};
