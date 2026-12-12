#pragma once
#include <cmath>
#include <algorithm>
#include <deque>
#include <cstdint>

namespace frame_at_time {
struct Rotation {
    float yaw{},pitch{},tanX{},tanY{};
    // Inverse projection for a relative mouse-look rotation. Leave a fixed
    // guard band so the FoV never pumps with input. Check all four corners
    // of the projected rectangle, including the homogeneous denominator.
    bool covered() const {
        const float cy=std::cos(yaw),sy=std::sin(yaw),cp=std::cos(pitch),sp=std::sin(pitch);
        for(float x:{-tanX*.92f,tanX*.92f}) for(float y:{-tanY*.92f,tanY*.92f}) {
            float z=cp+sp*y;
            float depth=cy*z-sy*x;
            if(depth<=0 || std::abs(cy*x+sy*z)>tanX*depth || std::abs(cp*y-sp)>tanY*depth) return false;
        }
        return true;
    }
    void constrain() {
        if(covered()) return;
        float lo=0,hi=1;
        for(int i=0;i<12;i++) {
            const float f=(lo+hi)/2;
            if(Rotation{yaw*f,pitch*f,tanX,tanY}.covered()) lo=f;
            else hi=f;
        }
        yaw*=lo; pitch*=lo;
    }
};

class RecentMotion {
    struct Delta { std::int64_t time; long x,y; };
    std::deque<Delta> samples;
public:
    void clear() { samples.clear(); }
    void add(std::int64_t time,long dx,long dy) {
        if(samples.size()>=2048) samples.pop_front();
        samples.push_back({time,dx,dy});
    }
    Rotation estimate(std::int64_t from,std::int64_t until,float scale,float tanX,float aspect) {
        // WGC and converted QPC times are in units of 100 ns. Stop correcting
        // stale frames and never integrate more than 100 ms of relative motion.
        while(!samples.empty() && samples.front().time<=until-1000000) samples.pop_front();
        Rotation r{0,0,tanX,tanX/aspect};
        if(from<until-1000000 || from>=until) return r;
        for(const auto& d:samples) if(d.time>from && d.time<=until) {
            r.yaw+=scale*d.x;
            r.pitch+=scale*d.y;
        }
        r.yaw=std::clamp(r.yaw,-.15f,.15f);
        r.pitch=std::clamp(r.pitch,-.15f,.15f);
        r.constrain();
        return r;
    }
};
}
