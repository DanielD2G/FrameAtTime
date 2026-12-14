#pragma once
#include <windows.h>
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
    int rate = 0;

    Tick next(Tick t, Tick hz, int fps, Tick previousPresent=0) noexcept {
        if (fps < 20 || fps > 1000) {
            *this = {};
            return t;
        }
        if (fps != rate) {
            rate = fps;
            remainder = 0;
            // On an Auto change, anchor the first new interval to the last
            // actual Present. Starting a fresh session is immediate.
            deadline = previousPresent ? previousPresent : t;
            if (!previousPresent) return t;
        }
        // Carry fractional ticks across frames (e.g. 10 MHz / 120).
        remainder += hz;
        deadline += remainder / rate;
        remainder %= rate;
        if (t > deadline + hz / (4 * rate)) {
            // A late renderer must not generate a burst to clear its debt.
            deadline = t;
            remainder = 0;
        }
        return deadline;
    }
};

// One instance per presenting thread. Call after rendering, before Present.
class Pacer {
    const Tick hz = frequency();
    HANDLE timer = CreateWaitableTimerExW(nullptr, nullptr,
        CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_MODIFY_STATE | SYNCHRONIZE);
    Cadence cadence;
public:
    Pacer() = default;
    Pacer(const Pacer&) = delete;
    Pacer& operator=(const Pacer&) = delete;
    ~Pacer() { if (timer) CloseHandle(timer); }

    void wait(int fps, Session mode = Session::Unknown, Tick previousPresent=0) noexcept {
        const Tick start = now();
        const Tick due = cadence.next(start, hz, internalRate(fps, mode),previousPresent);
        waitUntil(due);
    }
    void waitUntil(Tick due) noexcept {
        const Tick start=now();
        if (due <= start) return;
        // Leave a short margin for Windows scheduling and timer granularity.
        const Tick sleep = due - start - hz * 8 / 10000;
        if (sleep > 0) {
            LARGE_INTEGER interval;
            interval.QuadPart = -(sleep * 10000000 / hz);
            if (timer && SetWaitableTimerEx(timer, &interval, 0, nullptr, nullptr, nullptr, 0))
                WaitForSingleObject(timer, 100);
            else
                Sleep(static_cast<DWORD>(sleep * 1000 / hz));
        }
        while (now() < due) YieldProcessor();
    }
};
}
