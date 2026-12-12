#include "AutoRate.hpp"

// Replay one-second source rates against the exact window-output controller.
// Output faults are unknown before capture, so this is an estimate.
extern "C" __declspec(dllexport) int __cdecl Recommend(unsigned milliHz, const double* rates, int count) {
    if (!rates || count < 2 || count > 120 || milliHz < 20000 || milliHz > 1000000) return 0;
    frame_at_time::AutoRate tuner({milliHz, 1000});
    for (int i=0; i<count; ++i) tuner.observe(rates[i],0);
    return tuner.target();
}
