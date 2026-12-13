#include "../Native/FramePacer.hpp"
#include "../Native/Refresh.hpp"
#include "../Native/AutoPacer.hpp"
#include "../Native/Rotation.hpp"
#include <cassert>
#include <cstdio>

using namespace frame_at_time;

int main() {
    RenderBudget budget({120,1});
    int limit = 0;
    for(int i=0;i<100;++i) limit = budget.observe(20,19,Session::OfflineOptIn);
    assert(limit==50);
    // At 40 FPS only 6 ms is spent rendering, the rest is limiter wait.
    for(int i=0;i<200;++i) limit = budget.observe(25,6,Session::OfflineOptIn);
    assert(limit==120);
    assert(budget.observe(20,19,Session::Protected)==0 && budget.observe(20,19)==0);
    assert(RenderBudget({120,0}).observe(10,5,Session::OfflineOptIn)==0);
    AutoRate tuner({120,1});
    assert(tuner.observe(41,0)==120 && tuner.observe(120,0)==120);
    assert(tuner.observe(90,.3)==120 && tuner.observe(90,.3)==90);
    assert(tuner.observe(79.9,.1)==90 && tuner.observe(80.1,.1)==80);
    for(double n : {79.,81.,80.,79.8,81.}) assert(tuner.observe(n,.01)==80);
    for(int i=0;i<3;++i) assert(tuner.observe(90,0)==80);
    assert(tuner.observe(90,0)==90);
    assert(tuner.observe(73,.1)==90 && tuner.observe(73,.1)==73);
    for(int i=0;i<7;++i) assert(tuner.observe(120,0)==73);
    tuner.resetHistory();
    for(int i=0;i<3;++i) assert(tuner.observe(120,0)==73);
    assert(tuner.observe(120,0)==120);
    AutoRate fractional({60000,1001});
    assert(fractional.observe(30,.5)==60 && fractional.observe(30,.5)==30);
    assert(fractional.observe(18,.3)==30 && fractional.observe(18,.3)==20);
    assert(fractional.observe(11,.4)==20 && fractional.observe(11,.4)==20);
    for(double value : {29.,31.,30.,29.,31.}) limit = fractional.observe(value,0);
    assert(limit==30);
    AutoRate capped({144,1},90);
    for(int i=0;i<20;++i) assert(capped.observe(130,0)==90);
    assert(capped.observe(72,.3)==90 && capped.observe(72,.3)==72);
    for(double v : {76.,90.,90.,90.}) limit=capped.observe(v,0);
    assert(limit==90);
    std::puts("Auto FPS downshift, recovery, hysteresis, display and floor tests passed.");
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
