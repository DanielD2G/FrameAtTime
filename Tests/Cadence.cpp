#include "../Native/FramePacer.hpp"
#include "../Native/InputSampler.hpp"
#include "../Native/Refresh.hpp"
#include "../Native/AutoPacer.hpp"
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
    for(auto mode:{Session::Unknown,Session::Protected})
        assert(!sampleInput240(mode,[]{assert(false);}).joinable());
    FrameBudget frame;
    frame.observe(hz/240);
    assert(frame.reserve(hz)==hz/240+15000);
    frame.observe(hz/25);
    for(int i=0;i<15;++i) frame.observe(hz/240);
    assert(frame.reserve(hz)>hz/30);
    frame.observe(hz/240);
    assert(frame.reserve(hz)==hz/240+15000);
    assert(Cadence::fixedRate(60,119880)==59940);
    assert(Cadence::fixedRate(30,119880)==29970);
    assert(Cadence::fixedRate(70,120000)==0);
    assert(Cadence::fixedRate(60,0)==0 && Cadence::fixedRate(0,120000)==0);
    Cadence fractionalClock;
    Tick stamp=fractionalClock.next(0,hz,60,119880);
    for(int i=0;i<5994;++i) {
        const Tick preview=fractionalClock.following(hz);
        stamp=fractionalClock.next(stamp,hz,60,119880);
        assert(preview==stamp);
    }
    assert(stamp==100*hz);
    assert(fractionalClock.next(stamp,hz,60)==stamp);
    WakeMargin margin;
    assert(margin.ticks(hz)==8000);
    for(int i=0;i<500;++i) margin.observe(hz,100);
    assert(margin.ticks(hz)==2500);
    margin.observe(hz,hz);
    assert(margin.ticks(hz)==15000);
    PresentPattern pattern;
    for(int i=0;i<80;++i) pattern.record(2500,hz,60);
    assert(pattern.advance(hz,60)==0);
    pattern.reset();
    for(int i=0;i<70;++i) {
        pattern.record(i%7==0?22000:2000,hz,60);
        if (i<19) assert(pattern.advance(hz,60)==0);
    }
    assert(pattern.advance(hz,60)==hz/6000);
    assert(pattern.advance(hz,240)<=hz/24000);
    assert(pattern.advance(hz,30)==hz/5000);
    auto miss=pattern;
    const Tick correction=miss.advance(hz,60);
    miss.record(2000,hz,60,correction);
    for(int i=0;i<119;++i) {
        miss.record(i%7==0?22000:2000,hz,60);
        assert(!miss.advance(hz,60));
    }
    for(int i=0;i<70;++i) miss.record(i%7==0?22000:2000,hz,60);
    assert(miss.advance(hz,60)>0);
    pattern.record(22000,hz,60);
    assert(pattern.advance(hz,60)==0);
    pattern.record(hz,hz,60);
    assert(pattern.advance(hz,60)==0);
    for(int i=0;i<96;++i) pattern.record(1000+(i*i*131)%8000,hz,60);
    assert(pattern.advance(hz,60)==0);
    std::puts("Fractional clock, adaptive wake margin, bounded prediction and stall reset passed.");
    for (int fps = 20; fps <= 1000; ++fps) {
        Cadence c;
        assert(!c.following(hz));
        Tick t = c.next(0, hz, fps);
        for (int i=1; i<=fps*10; ++i) {
            assert(c.following(hz)==i*hz/fps);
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
