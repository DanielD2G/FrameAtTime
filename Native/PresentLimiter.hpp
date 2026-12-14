#pragma once
#define NOMINMAX
#include <algorithm>
#include "FramePacer.hpp"
#include "AutoRate.hpp"
#include <new>
#include <cwchar>

using namespace frame_at_time;

// One producer per game window. No game pointers or executable data cross this boundary.
// The desktop writes a limit, lease and a bounded timing policy. The original
// 12304-byte prefix is unchanged for older controllers and renderers.
struct Reading {
    LONG sequence, rate;
    Tick elapsed, work;
};
struct Completion {
    LONG sequence, apiUs, advanceUs, guardUs;
};
struct Channel {
    LONG version, command, heartbeat, written;
    Reading samples[512];
    LONG timingVersion, settings, completed, latencyVersion;
    Completion timings[512];
    LONG postWaitUs[512];
};
static_assert(offsetof(Channel,timingVersion)==12304 && offsetof(Channel,postWaitUs)==20512
    && sizeof(Channel)==22560);

struct Stream {
    HANDLE mapping=nullptr;
    Channel *channel=nullptr;
    Pacer pacer;
    const Tick hz=frequency();
    Tick last=0, lastElapsed=0, lastWork=0;
    LONG previous=0;
    LONG policy=0;
    int active=0;
    Tick advance=0, pending=0;
    static constexpr LONG lowLatency=1<<23;
    Tick resumed=0, postWait=0;
    FrameBudget budget;
    PresentPattern pattern;
    AutoFrames autoRate{{0,1}};

    explicit Stream(HWND window) noexcept {
        DWORD pid=0;
        if (!window || !GetWindowThreadProcessId(window,&pid) || pid!=GetCurrentProcessId()) return;
        wchar_t name[100];
        swprintf_s(name,L"Local\\FrameAtTime_Present1_%lu_%llu",pid,reinterpret_cast<uintptr_t>(window));
        mapping=CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,sizeof(Channel),name);
        if(!mapping || GetLastError()==ERROR_ALREADY_EXISTS) return;
        channel=static_cast<Channel *>(MapViewOfFile(mapping,FILE_MAP_WRITE,0,0,sizeof(Channel)));
        if(channel) {
            channel->timingVersion=1;
            channel->latencyVersion=1;
            InterlockedExchange(&channel->version,1);
        }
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
        if(pending) { pattern.reset(); pending=0; }
        LONG cmd=InterlockedCompareExchange(&channel->command,0,0);
        const DWORD beat=static_cast<DWORD>(InterlockedCompareExchange(&channel->heartbeat,0,0));
        if(GetTickCount()-beat>2000 || cmd < -1000 || cmd > 1000 || (cmd>-20 && cmd<20)) cmd=0;
        LONG settings=cmd?InterlockedCompareExchange(&channel->settings,0,0):0;
        // Bits 0..2 select adaptive wait, prediction, ASM. Bits 3..22 hold
        // fixed refresh in millihertz. Bit 23 enables the split wait.
        if(settings<0 || ((settings&~lowLatency)>>3)>1000000) settings=0;
        const auto before=now();
        // Auto counts the actual Present cost and game work, excluding both waits.
        const Tick work=(std::max)(Tick{1},before-last-postWait);
        postWait=0;
        const bool changed=cmd!=previous || settings!=policy || !last;
        if(changed || work>hz/2) {
            previous=cmd;
            policy=settings;
            pattern.reset();
            if(changed) autoRate.reset({static_cast<unsigned>(cmd<0?-cmd:0),1});
            else autoRate.resetHistory(); // Keep the learned cap across pauses.
            last=lastElapsed=0;
            pacer.wait(0);
        }
        // Submit matched elapsed/work samples before waiting so any spare
        // time can absorb window processing and it stays out of Present timing.
        if(cmd<0 && lastElapsed) autoRate.observe(1000.*lastElapsed/hz,1000.*lastWork/hz);
        const int target=cmd<0 ? autoRate.target() : cmd;
        if(!last || target!=active || (target && work>hz/target*2)) {
            pattern.reset();
            budget={};
        } else if(resumed) budget.observe(before-resumed);
        resumed=0;
        active=target;
        advance=(policy&2)?pattern.advance(hz,target):0;
        if(target) pacer.wait(target,Session::OfflineOptIn,advance,(policy&~lowLatency)>>3,(policy&1)!=0,(policy&4)!=0,cmd<0?last:0);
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
        if(target) pending=stamp;
    }
    void completed(bool success) noexcept {
        if(!pending) return;
        const Tick elapsed=now()-pending;
        pending=0;
        if(!success || elapsed<0 || elapsed>hz) { pattern.reset(); budget={}; return; }
        if(policy&2) pattern.record(elapsed,hz,active,advance);
        if(policy&lowLatency) {
            // First collect one complete game frame. A stop or policy change
            // during Present should not start another sleep on the old budget.
            if(budget.next && InterlockedCompareExchange(&channel->command,0,0)==previous
                && InterlockedCompareExchange(&channel->settings,0,0)==policy)
                postWait=pacer.sleepBeforeFrame(budget.reserve(hz));
            resumed=now();
        }
        const LONG seq=static_cast<LONG>(static_cast<DWORD>(InterlockedCompareExchange(&channel->completed,0,0))+1u);
        auto &slot=channel->timings[static_cast<unsigned>(seq)&511];
        InterlockedExchange(&slot.sequence,0);
        channel->postWaitUs[static_cast<unsigned>(seq)&511]=static_cast<LONG>(postWait*1000000/hz);
        slot.apiUs=static_cast<LONG>(elapsed*1000000/hz);
        slot.advanceUs=static_cast<LONG>(advance*1000000/hz);
        slot.guardUs=static_cast<LONG>(pacer.guard()*1000000/hz);
        InterlockedExchange(&slot.sequence,seq);
        InterlockedExchange(&channel->completed,seq);
    }
};
