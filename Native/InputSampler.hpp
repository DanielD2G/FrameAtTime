#pragma once
#include "FramePacer.hpp"
#include <thread>
#include <utility>

namespace frame_at_time {
// Engine-side only. The host owns all input, focus checks and synchronization.
// Keep the returned thread alive until shutdown, before destroying the input state.
template<class Poll>
[[nodiscard]] std::jthread sampleInput240(Session session,Poll poll) {
    if(session!=Session::OfflineOptIn) return {};
    return std::jthread([read=std::move(poll)](std::stop_token stop) mutable {
        Pacer timer;
        Cadence clock;
        const Tick hz=frequency();
        clock.next(now(),hz,240);
        while(!stop.stop_requested()) {
            read();
            const Tick t=now();
            Tick due=clock.next(t,hz,240);
            // A delayed reader must skip missed slots, never replay them.
            if(due<=t) due=clock.next(t,hz,240);
            timer.sleepUntil(due);
        }
    });
}
}
