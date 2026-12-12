#pragma once
#include "Refresh.hpp"
#include <array>
#include <cmath>

namespace frame_at_time {
// Supply one independent capacity measurement per second. Never use the
// already limited output FPS as a capacity estimate.
class AutoRate {
    Refresh screen;
    unsigned divisor = 1, slow = 0, fast = 0, cooldown = 0;
    std::array<double,5> recent{};
    unsigned probation = 0;
    double hz(unsigned step) const noexcept {
        return double(screen.numerator) / screen.denominator / step;
    }
    unsigned sustainable(double capacity) const noexcept {
        unsigned step = 1;
        while (step < 4 && hz(step) > capacity && std::round(hz(step+1)) >= 20) ++step;
        return step;
    }
public:
    explicit AutoRate(Refresh display) noexcept : screen(display) {}
    int target() const noexcept {
        if (!screen.denominator) return 0;
        const double rate = std::round(hz(divisor));
        return rate >= 20 && rate <= 1000 ? int(rate) : 0;
    }
    void resetHistory() noexcept { slow = fast = cooldown = probation = 0; }

    int observe(double capacity, double missedFraction) noexcept {
        if (!target() || !std::isfinite(capacity) || capacity <= 0 || !std::isfinite(missedFraction)) {
            resetHistory();
            return target();
        }
        if (cooldown) --cooldown;
        if (probation) --probation;
        const bool struggling = capacity < hz(divisor)*.97 || missedFraction > .06;
        if (struggling) {
            fast = 0;
            // The first window may straddle a change in load. Prefer the
            // latest estimate after confirming a sustained slowdown.
            unsigned next = sustainable(capacity/.97);
            if (next <= divisor && divisor < 4 && std::round(hz(divisor+1)) >= 20)
                next = divisor+1;
            if (++slow >= 2) {
                if (next > divisor) {
                    divisor = next;
                    // Only back off if a recent increase failed.
                    if (probation) cooldown = 11;
                    probation = 0;
                }
                slow = 0;
            }
        } else {
            slow = 0;
            if (cooldown || divisor == 1 || missedFraction > .02) fast = 0;
            else {
                // Counting whole captures can move one frame across a second
                // boundary. Require both a sustained minimum and a high mean.
                recent[fast % recent.size()] = capacity;
                if (++fast >= recent.size()) {
                    double minimum = capacity, sum = 0;
                    for (double value : recent) {
                        if (value < minimum) minimum = value;
                        sum += value;
                    }
                    const unsigned byMean = sustainable(sum/recent.size()/.99);
                    const unsigned byMinimum = sustainable(minimum+1.1);
                    const unsigned next = byMean > byMinimum ? byMean : byMinimum;
                    if (next < divisor) {
                        divisor = next;
                        probation = 6;
                        fast = 0;
                    }
                }
            }
        }
        return target();
    }
};
}
