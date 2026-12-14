#pragma once
#include "AutoRate.hpp"
#include "FramePacer.hpp"

namespace frame_at_time {
// For engines with access to CPU and GPU work durations. Elapsed time includes
// our wait, work time must exclude it. Supply both in milliseconds.
class RenderBudget {
    Refresh display;
    AutoFrames tuner;
public:
    explicit RenderBudget(Refresh screen) noexcept : display(screen), tuner(screen) {}
    int observe(double elapsedMs, double workMs, Session session = Session::Unknown) noexcept {
        if (!internalRate(tuner.target(),session)) {
            tuner.reset(display);
            return 0;
        }
        // The engine integration keeps its 5% scheduling reserve.
        return tuner.observe(elapsedMs,workMs,.95);
    }
};

class AutoPacer {
    RenderBudget budget;
    Pacer pacer;
    Tick previous=0;
public:
    explicit AutoPacer(Refresh display) noexcept : budget(display) {}
    int wait(double elapsedMs, double workMs, Session session = Session::Unknown) noexcept {
        const int rate = budget.observe(elapsedMs,workMs,session);
        pacer.wait(rate,session,0,0,false,false,previous);
        previous=rate?now():0;
        return rate;
    }
};
}
