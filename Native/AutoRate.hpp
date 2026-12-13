#pragma once
#include "Refresh.hpp"
#include <algorithm>
#include <array>
#include <cmath>

namespace frame_at_time {
// The input is a one-second window of *source* frames, including those which
// weren't submitted. Limiting output must never prevent recovery.
class AutoRate {
    int maximum, rate;
    unsigned slow=0, fast=0, cooldown=0, probation=0;
    std::array<double,4> recent{};
    int estimate(double capacity) const noexcept {
        // A frame can land on either side of a sample boundary.
        double nearby=std::round(capacity/5)*5;
        if (std::abs(capacity-nearby)<=1.05) capacity=nearby;
        return static_cast<int>(std::clamp(std::round(capacity),20.,double(maximum)));
    }
public:
    explicit AutoRate(Refresh display,int ceiling=1000) noexcept :
        maximum(display.denominator ? (std::min)(ceiling,int(std::round(double(display.numerator)/display.denominator))) : 0),
        rate(maximum>=20 && maximum<=1000 ? maximum : 0) {}
    int target() const noexcept { return rate; }
    void resetHistory() noexcept { slow=fast=cooldown=probation=0; }
    int observe(double capacity,double missedFraction) noexcept {
        if (!rate || !std::isfinite(capacity) || capacity<=0 || !std::isfinite(missedFraction)) {
            resetHistory();
            return rate;
        }
        if (cooldown) --cooldown;
        if (probation) --probation;
        const int next=estimate(capacity);
        if (next<rate-1 || (next==20 && rate>20)) {
            fast=0;
            if (++slow>=2) {
                if (probation) cooldown=8;
                probation=slow=0;
                rate=next;
            }
        } else {
            slow=0;
            if (cooldown || rate==maximum || next<=rate+1 || missedFraction>.08) fast=0;
            else {
                recent[fast++]=capacity;
                if (fast==recent.size()) {
                    // One window can straddle a scene change. Use the two
                    // middle values so it cannot trap us at a partial recovery.
                    std::sort(recent.begin(),recent.end());
                    rate=estimate((recent[1]+recent[2])*.5);
                    probation=5;
                    fast=0;
                }
            }
        }
        return rate;
    }
};
}
