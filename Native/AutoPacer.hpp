#pragma once
#include "AutoRate.hpp"
#include "FramePacer.hpp"

namespace frame_at_time {
// For engines with access to CPU and GPU work durations. Elapsed time includes
// our wait, work time must exclude it. Supply both in milliseconds.
class RenderBudget {
    Refresh display;
    AutoRate tuner;
    double elapsed = 0, work = 0;
    unsigned samples = 0, late = 0;
    void clear() noexcept {
        elapsed = work = 0;
        samples = late = 0;
    }
public:
    explicit RenderBudget(Refresh screen) noexcept : display(screen), tuner(screen) {}
    int observe(double elapsedMs, double workMs, Session session = Session::Unknown) noexcept {
        if (!internalRate(tuner.target(),session)) {
            clear();
            tuner = AutoRate(display);
            return 0;
        }
        if (!(elapsedMs > 0 && elapsedMs <= 500 && workMs > 0 && workMs <= 500)) {
            clear();
            tuner.resetHistory();
            return tuner.target();
        }
        elapsed += elapsedMs;
        work += workMs;
        ++samples;
        if (workMs*tuner.target() > 1000) ++late;
        if (elapsed >= 1000) {
            // Reserve five percent for scheduling and variations in scene cost.
            tuner.observe(950.0*samples/work,double(late)/samples);
            clear();
        }
        return tuner.target();
    }
};

class AutoPacer {
    RenderBudget budget;
    Pacer pacer;
public:
    explicit AutoPacer(Refresh display) noexcept : budget(display) {}
    int wait(double elapsedMs, double workMs, Session session = Session::Unknown) noexcept {
        const int rate = budget.observe(elapsedMs,workMs,session);
        pacer.wait(rate,session);
        return rate;
    }
};
}
