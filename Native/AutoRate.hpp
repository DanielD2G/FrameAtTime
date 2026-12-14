#pragma once
#include "Refresh.hpp"
#include <algorithm>
#include <array>
#include <cmath>

namespace frame_at_time {
// One decision per observation window. The display and user cap never change
// in response to workload, only the current target does.
class AutoRate {
    int maximum, rate;
    unsigned fast=0, cooldown=0, probation=0;
    int previousSlow=0;
    std::array<double,4> recent{};
    int estimate(double capacity) const noexcept {
        // Suppress small variations near familiar rates without rounding e.g.
        // a steady 24 up to 25 or 21 down to the floor.
        double nearby=std::round(capacity/5)*5;
        if (std::abs(capacity-nearby)<=(std::min)(1.05,capacity*.0125)) capacity=nearby;
        return static_cast<int>(std::clamp(std::round(capacity),20.,double(maximum)));
    }
public:
    explicit AutoRate(Refresh display,int ceiling=1000) noexcept :
        maximum(display.denominator ? static_cast<int>((std::min)(double(ceiling),
            std::round(double(display.numerator)/display.denominator))) : 0),
        rate(maximum>=20 && maximum<=1000 ? maximum : 0) {}
    int target() const noexcept { return rate; }
    void resetHistory() noexcept { previousSlow=0; fast=cooldown=probation=0; }
    int observe(double capacity,double missedFraction,bool severe=false) noexcept {
        if (!rate || !std::isfinite(capacity) || capacity<=0 || !(missedFraction>=0 && missedFraction<=1)) {
            resetHistory();
            return rate;
        }
        const bool blocked=cooldown!=0, testing=probation!=0;
        if (blocked) --cooldown;
        if (testing) --probation;
        const int next=estimate(capacity);
        // Ignore ~2% noise unless a majority is late. In particular a
        // sustained one-FPS deficit is significant at low rates.
        const int deadband=(std::max)(1,(rate+25)/50);
        if (next<rate-deadband || (next<rate && (next==20 || missedFraction>.5))) {
            fast=0;
            if (severe || previousSlow) {
                if (testing) cooldown=12;
                probation=0;
                // Require both windows to justify the size of an ordinary drop.
                rate=severe ? next : (std::max)(previousSlow,next);
                previousSlow=0;
            } else previousSlow=next;
            return rate;
        }
        previousSlow=0;
        // Require 5% headroom (at least 2 FPS) unless returning to the cap.
        const int gain=(std::max)(2,(rate+19)/20);
        if (blocked || rate==maximum || (next<rate+gain && next!=maximum) || missedFraction>.08) {
            fast=0;
            return rate;
        }
        // Do not promote on an old peak while capacity is falling.
        if (fast && next<estimate(recent[fast-1])*.95) fast=0;
        recent[fast++]=capacity;
        if (fast==recent.size()) {
            // Three windows must support the rise. Average adjacent
            // central estimates to smooth a one-FPS sampling error.
            std::sort(recent.begin(),recent.end());
            rate=estimate(recent[2]-recent[1]<=1. ? (recent[1]+recent[2])*.5 : recent[1]);
            probation=6;
            fast=0;
        }
        return rate;
    }
};

// elapsedMs includes our waits, workMs excludes them. Keep both measurements
// paired so the first frame of a new scene cannot enter the previous window.
class AutoFrames {
    AutoRate tuner;
    // 500 ms at the 1000 FPS ceiling, plus room for timing jitter.
    std::array<double,512> costs{};
    unsigned frames=0, missed=0;
    double elapsed=0;

    void clear() noexcept { frames=missed=0; elapsed=0; }
    void evaluate() noexcept {
        const unsigned count=(std::min)(frames,static_cast<unsigned>(costs.size()));
        std::sort(costs.begin(),costs.begin()+count);
        const double median=costs[(count-1)/2];
        // Rare outliers over twice the median, and intermittent stalls beyond
        // the 20 FPS floor, cannot be fixed by fine-tuning the cap. If the
        // scene itself changed, the upper quantiles keep the new costs.
        unsigned ordinary=count;
        if (costs[3*count/4]<=50.)
            while (costs[ordinary-1]>50.) --ordinary;
        if (costs[7*count/8]<=2*median)
            while (costs[ordinary-1]>2*median) --ordinary;

        // Nearest-rank p95. Always tolerate one isolated spike, even
        // at 20 FPS where a half-second window has only ten samples.
        const double p95=costs[ordinary-1-(std::max)(1u,ordinary/20)];
        // Only bypass confirmation if at least 75% are >25% over budget.
        const bool severe=costs[count/4]*target()>1250.;
        tuner.observe(1000./p95,double(missed)/frames,severe);
        clear();
    }
public:
    explicit AutoFrames(Refresh display,int ceiling=1000) noexcept : tuner(display,ceiling) {}
    int target() const noexcept { return tuner.target(); }
    void resetHistory() noexcept { clear(); tuner.resetHistory(); }
    void reset(Refresh display,int ceiling=1000) noexcept { clear(); tuner=AutoRate(display,ceiling); }
    int observe(double elapsedMs,double workMs,double usable=1.) noexcept {
        if (!target() || !(elapsedMs>0 && elapsedMs<=500 && workMs>0 && workMs<=500 && usable>0 && usable<=1)) {
            resetHistory();
            return target();
        }
        const double cost=workMs/usable;
        // An uncapped history trace may exceed 1000 FPS. Still wait the
        // whole half second and use its most recent 512 costs.
        costs[frames++ % costs.size()]=cost;
        elapsed+=elapsedMs;
        if (cost*target()>1020.) ++missed;
        if (elapsed>=500 && frames>=8) evaluate();
        return target();
    }
};
}
