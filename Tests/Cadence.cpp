#include "../Native/FramePacer.hpp"
#include <cassert>
#include <cstdio>

using namespace frame_at_time;

int main() {
    static_assert(internalRate(120, Session::Protected) == 0);
    static_assert(internalRate(120, Session::Unknown) == 0);
    static_assert(internalRate(120, Session::OfflineOptIn) == 120);
    static_assert(internalRate(0, Session::OfflineOptIn) == 0);
    static_assert(internalRate(19, Session::OfflineOptIn) == 0);
    static_assert(internalRate(1001, Session::OfflineOptIn) == 0);
    constexpr Tick hz = 10'000'000;
    for (int fps = 20; fps <= 1000; ++fps) {
        Cadence c;
        Tick t = c.next(0, hz, fps);
        for (int i=1; i<=fps*10; ++i) {
            t = c.next(t,hz,fps);
            assert(t == i*hz/fps);
        }
        assert(c.next(t+hz,hz,fps) == t+hz);
        assert(c.next(t+hz,hz,0) == t+hz);
        assert(c.rate == 0);
        assert(c.next(t+hz,hz,120) == t+hz);
        assert(c.next(t+hz+5,hz,30) == t+hz+5);
    }
    std::puts("Cadence, host policy, rate changes and overrun tests passed.");
}
