#include "AutoRate.hpp"

// Legacy entry point for clients that only recorded one-second averages.
extern "C" __declspec(dllexport) int __cdecl Recommend(unsigned milliHz, const double* rates, int count) {
    if (!rates || count < 2 || count > 120 || milliHz < 20000 || milliHz > 1000000) return 0;
    frame_at_time::AutoRate tuner({milliHz, 1000});
    for (int i=0; i<count; ++i) tuner.observe(rates[i],0);
    return tuner.target();
}

// An uncapped capture provides intervals between Presents, not GPU timings.
// Replay these as work without a limiter wait. Keep pauses in the stream so
// the tuner discards incomplete windows just as it does during live play.
extern "C" __declspec(dllexport) int __cdecl RecommendFrames(unsigned milliHz, const double* ms, int count) {
    if (!ms || count<16 || count>120000 || milliHz<20000 || milliHz>1000000) return 0;
    frame_at_time::AutoFrames tuner({milliHz,1000});
    double validMs=0;
    int validFrames=0;
    for (int i=0;i<count;++i) {
        if (!(ms[i]>0 && ms[i]<=500)) {
            tuner.resetHistory();
            validMs=0;
            validFrames=0;
            continue;
        }
        tuner.observe(ms[i],ms[i]);
        validMs+=ms[i];
        ++validFrames;
    }
    return validFrames>=16 && validMs>=2000 ? tuner.target() : 0;
}
