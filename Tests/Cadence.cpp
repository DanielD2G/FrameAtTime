#include "../Native/FramePacer.hpp"
#include "../Native/Refresh.hpp"
#include "../Native/Rotation.hpp"
#include <cassert>
#include <cstdio>

using namespace frame_at_time;

int main() {
    RecentMotion mouse;
    mouse.add(10,20,-2);
    mouse.add(25,3,4);
    auto turn=mouse.estimate(10,30,.001f,1,1.78f);
    assert(std::abs(turn.yaw-.003f)<.00001f && std::abs(turn.pitch-.004f)<.00001f);
    assert(mouse.estimate(0,1000001,.001f,1,1.78f).yaw==0);
    for (float aspect:{1.f,1.78f,2.4f,3.55f}) for (float lens:{.47f,1.f,2.75f})
        for (float yaw:{-.15f,0.f,.15f}) for (float pitch:{-.15f,0.f,.15f}) {
            Rotation r{yaw,pitch,lens,lens/aspect};
            r.constrain();
            assert(r.covered());
        }
    static_assert(Refresh{60000,1001}.divisor(60)==1);
    static_assert(Refresh{60000,1001}.divisor(59)==0);
    static_assert(Refresh{120000,1001}.divisor(60)==2);
    static_assert(Refresh{120000,1001}.divisor(30)==4);
    static_assert(Refresh{120000,1001}.offset(2)==166833);
    static_assert(Refresh{120,1}.offset(2)==166667);
    static_assert(Refresh{120,1}.offset(4)==333333);
    static_assert(Refresh{120,1}.divisor(117)==0);
    static_assert(Refresh{120,0}.divisor(60)==0);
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
