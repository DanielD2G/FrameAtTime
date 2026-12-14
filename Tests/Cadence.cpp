#include "../Native/FramePacer.hpp"
#include "../Native/InputSampler.hpp"
#include "../Native/Refresh.hpp"
#include "../Native/AutoPacer.hpp"
#include <cassert>
#include <cstdio>
#include <limits>

using namespace frame_at_time;

static void testAutoFrames() {
    // The same 90 -> 80 -> 90 transition as the graphics probe. Time spent
    // waiting for the limiter must not prevent recovery.
    AutoFrames game({144,1},90);
    for(int i=0;i<79;++i) assert(game.observe(12.5,12.5)==90);
    assert(game.observe(12.5,12.5)==80);
    for(int i=0;i<159;++i) assert(game.observe(12.5,8)==80);
    assert(game.observe(12.5,8)==90);
    // A severe overload needs one window. A failed increase blocks further
    // promotions for six seconds but never blocks another decrease.
    for(int i=0;i<24;++i) assert(game.observe(20,20)==90);
    assert(game.observe(20,20)==50);
    for(int i=0;i<15*25;++i) assert(game.observe(20,7)==50);
    for(int i=0;i<25;++i) game.observe(20,7);
    assert(game.target()==90);

    // Mean work is only 9.2 ms, but every fifth frame needs 14 ms. There
    // must be exactly one change, and no late frames after convergence.
    AutoFrames uneven({90,1});
    int changes=0, late=0;
    for(int i=0;i<900;++i) {
        const double work=i%5==0 ? 14. : 8.;
        const int before=uneven.target();
        if(i>=180 && work*before>1020) ++late;
        if(uneven.observe((std::max)(1000./before,work),work)!=before) ++changes;
    }
    assert(changes==1 && late==0 && uneven.target()==71);
    // A long stall or an invalid sample clears incomplete observations,
    // never the learned target, and cannot be used to justify a raise.
    for(int i=0;i<105;++i) uneven.observe(15,5);
    for(double invalid:{501.,0.,-1.,std::numeric_limits<double>::quiet_NaN(),
            std::numeric_limits<double>::infinity()}) {
        assert(uneven.observe(invalid,5)==71 && uneven.observe(15,invalid)==71);
        for(int i=0;i<35;++i) assert(uneven.observe(15,5)==71);
    }
    uneven.reset({60000,1001});
    assert(uneven.target()==60);
    for(int i=0;i<600;++i) {
        const double work=i%30==0 ? 180. : 14.;
        assert(uneven.observe((std::max)(1000./60,work),work)==60);
    }

    AutoFrames slow({25,1});
    for(int i=0;i<60;++i) slow.observe(1000./24,1000./24);
    assert(slow.target()==24);
    for(int i=0;i<16;++i) slow.observe(70,70);
    assert(slow.target()==20);
    for(int i=0;i<100;++i) assert(slow.observe(50,48)==20);
    AutoFrames high({1000,1});
    for(int i=0;i<3000;++i) assert(high.observe(1,.75)==1000);
    assert(AutoFrames({120,0}).observe(20,10)==0);

    AutoRate falling({120,1});
    assert(falling.observe(60,1,true)==60);
    for(double capacity:{120.,110.,100.,90.}) assert(falling.observe(capacity,0)==60);
    for(int i=0;i<10;++i) assert(falling.observe(100,.09)==60);
    std::puts("Auto frame percentiles, overload, pauses, cooldown, recovery and noisy workloads passed.");
}

int main() {
    testAutoFrames();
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
    Cadence transition;
    assert(transition.next(hz,hz,90)==hz);
    const Tick changed=transition.next(hz+80000,hz,80,0,hz);
    assert(changed==hz+hz/80);
    assert(transition.next(changed+50000,hz,90,0,changed)==changed+hz/90);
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
