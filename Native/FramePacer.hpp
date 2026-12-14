#pragma once
#include <windows.h>
#include <algorithm>
#include <array>
#include <cstdint>

namespace frame_at_time {
using Tick = std::int64_t;

inline Tick now() noexcept {
    LARGE_INTEGER value;
    QueryPerformanceCounter(&value);
    return value.QuadPart;
}

inline Tick frequency() noexcept {
    LARGE_INTEGER value;
    QueryPerformanceFrequency(&value);
    return value.QuadPart;
}

// Supplied by the host engine. Never infer permission from a missing process.
enum class Session { Unknown, Protected, OfflineOptIn };

constexpr int internalRate(int requested, Session mode) noexcept {
    return mode == Session::OfflineOptIn && requested >= 20 && requested <= 1000 ? requested : 0;
}

struct Cadence {
    Tick deadline = 0, remainder = 0;
    int rate = 0, milliHz = 0;

    // Preview the next slot without consuming fractional ticks or changing phase.
    Tick following(Tick hz) const noexcept {
        return rate ? deadline + (remainder + (milliHz?hz*1000:hz)) / (milliHz?milliHz:rate) : 0;
    }

    // Only align a close match (e.g. 119.88 Hz / 2). Never round a requested
    // 70 FPS to a different divisor or assume that VRR is active.
    static int fixedRate(int fps, int displayMilliHz) noexcept {
        if (fps<20 || fps>1000 || displayMilliHz<20000 || displayMilliHz>1000000) return 0;
        const int divisor=(displayMilliHz+fps*500)/(fps*1000);
        if (!divisor) return 0;
        const int rateMilli=(displayMilliHz+divisor/2)/divisor;
        const int diff=rateMilli-fps*1000;
        return diff>=-2*fps && diff<=2*fps ? rateMilli : 0;
    }

    Tick next(Tick t, Tick hz, int fps, int displayMilliHz=0, Tick previousPresent=0) noexcept {
        if (fps < 20 || fps > 1000) {
            *this = {};
            return t;
        }
        const int aligned=fixedRate(fps,displayMilliHz);
        if (fps != rate || aligned != milliHz) {
            milliHz=aligned;
            rate = fps;
            remainder = 0;
            // On an Auto change, anchor the first new interval to the last
            // actual Present. Starting a fresh session is immediate.
            deadline = previousPresent ? previousPresent : t;
            if (!previousPresent) return t;
        }
        // Carry fractional ticks across frames (e.g. 10 MHz / 120).
        deadline=following(hz);
        remainder=(remainder + (milliHz?hz*1000:hz)) % (milliHz?milliHz:rate);
        if (t > deadline + hz / (4 * rate)) {
            // A late renderer must not generate a burst to clear its debt.
            deadline = t;
            remainder = 0;
        }
        return deadline;
    }
};

// Reserve the slowest recent game update/render plus headroom for a late wake,
// the final spin and any Present advance. One spike ages out after 16 frames.
struct FrameBudget {
    std::array<Tick,16> costs{};
    unsigned next=0;
    void observe(Tick cost) noexcept { costs[next++ % costs.size()]=cost; }
    Tick reserve(Tick hz) const noexcept {
        const Tick peak=*std::max_element(costs.begin(),costs.end());
        return peak+(std::max)(hz*15/10000,peak/10);
    }
};

// Oversleep is measured before spinning. Increase the guard immediately on
// late wakeups and decay slowly. A single stall cannot force a full-frame spin.
struct WakeMargin {
    Tick guard=0;
    Tick ticks(Tick hz) const noexcept { return guard?guard:hz*8/10000; }
    void observe(Tick hz,Tick late) noexcept {
        const Tick current=ticks(hz);
        const Tick desired=std::clamp(late+hz/8000,hz/4000,hz*15/10000);
        guard=desired>=current?desired:current-(current-desired+31)/32;
    }
};

// Causal prediction of recurring Present costs. Compare a periodic forecast
// to a constant one over at least three cycles. Reject noisy or stale data.
class PresentPattern {
    std::array<Tick,128> costs{};
    unsigned head=0, count=0, cooldown=0;
    Tick baseline=0;
    Tick past(unsigned age) const noexcept { return costs[(head-age)&127]; }
public:
    void reset() noexcept { head=count=cooldown=0; baseline=0; }
    void record(Tick value,Tick hz,int fps,Tick applied=0) noexcept {
        if (fps<20 || value<=0 || value>hz/(2*fps)) { reset(); return; }
        // A premature call is a regression if its cost was already closer
        // to the baseline without correction. Relearn after two seconds.
        if(applied && value<baseline+applied/2) {
            reset();
            cooldown=static_cast<unsigned>(fps)*2;
            return;
        }
        if(cooldown) { --cooldown; return; }
        costs[head++ & 127]=value;
        if (count<128) ++count;
    }
    Tick advance(Tick hz,int fps) noexcept {
        if (count<20 || fps<20) return 0;
        for (unsigned lag=2;lag<=24;++lag) {
            const unsigned n=(std::max)(18u,lag*3);
            if (n+lag>count) break;
            Tick sum=0;
            for (unsigned i=1;i<=n;++i) sum+=past(i);
            const Tick mean=sum/n;
            Tick error=0, base=0;
            for (unsigned i=1;i<=n;++i) {
                const Tick diff=past(i)-past(i+lag), delta=past(i)-mean;
                error+=diff<0?-diff:diff;
                base+=delta<0?-delta:delta;
            }
            if (base<n*hz/20000 || error*2>=base) continue;
            const Tick expected=(past(lag)+past(2*lag)+past(3*lag))/3;
            baseline=mean;
            const Tick cap=(std::min)(hz/5000,hz/(100*fps));
            return std::clamp(expected-mean,Tick{0},cap);
        }
        return 0;
    }
};

#ifdef FAT_ASM_WAIT
extern "C" void SpinUntilQpc(Tick due) noexcept;
#endif

// One instance per presenting thread. Call after rendering, before Present.
class Pacer {
    const Tick hz = frequency();
    HANDLE timer = CreateWaitableTimerExW(nullptr, nullptr,
        CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_MODIFY_STATE | SYNCHRONIZE);
    Cadence cadence;
    WakeMargin margin;
    void sleepFor(Tick ticks) noexcept {
        LARGE_INTEGER interval;
        interval.QuadPart = -(ticks * 10000000 / hz);
        if (timer && SetWaitableTimerEx(timer, &interval, 0, nullptr, nullptr, nullptr, 0))
            WaitForSingleObject(timer, 100);
        else
            Sleep(static_cast<DWORD>(ticks * 1000 / hz));
    }
public:
    Pacer() = default;
    Pacer(const Pacer&) = delete;
    Pacer& operator=(const Pacer&) = delete;
    ~Pacer() { if (timer) CloseHandle(timer); }

    Tick guard() const noexcept { return margin.ticks(hz); }
    // Coarse wait only. Leave the final spin to the presentation thread.
    Tick sleepUntil(Tick due) noexcept {
        const Tick start=now();
        if(due<=start) return 0;
        sleepFor(due-start);
        return now()-start;
    }
    // After a successful Present, sleep before returning to the game's input
    // loop. Only wait() below commits the deadline and performs the final spin.
    Tick sleepBeforeFrame(Tick reserve) noexcept {
        const Tick due=cadence.following(hz)-reserve;
        return due-now()>=hz/1000 ? sleepUntil(due) : 0;
    }
    void wait(int fps, Session mode = Session::Unknown, Tick advance=0,
              int displayMilliHz=0, bool adaptive=false, bool assembly=false, Tick previousPresent=0) noexcept {
        const Tick start = now();
        const int rate=internalRate(fps, mode);
        if (rate!=cadence.rate || !adaptive) margin={};
        const Tick due = cadence.next(start, hz, rate,displayMilliHz,previousPresent);
        if (!rate) return;
        // Adjust only this wait, never the underlying deadline sequence.
        waitUntil(due-std::clamp(advance,Tick{0},(std::min)(hz/5000,hz/(100*rate))),adaptive,assembly);
    }
    void waitUntil(Tick due, bool adaptive=false, bool assembly=false) noexcept {
        const Tick start=now();
        if (due <= start) return;
        // Leave a short margin for Windows scheduling and timer granularity.
        const Tick sleep = due - start - (adaptive?margin.ticks(hz):hz*8/10000);
        if (sleep > 0) {
            sleepFor(sleep);
            if (adaptive) margin.observe(hz,now()-start-sleep);
        }
#ifdef FAT_ASM_WAIT
        if (assembly) { SpinUntilQpc(due); return; }
#else
        (void)assembly;
#endif
        while (now() < due) YieldProcessor();
    }
};
}
