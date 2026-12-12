#pragma once
#include <cstdint>

namespace frame_at_time {
// Keep the desktop rate as reported by QueryDisplayConfig. For example,
// 60000/1001 Hz may be reported as 59 Hz by EnumDisplaySettings.
struct Refresh {
    std::uint32_t numerator = 0, denominator = 0;

    constexpr unsigned divisor(int fps) const noexcept {
        if (!denominator || fps < 20 || fps > 1000) return 0;
        for (unsigned n=1; n<=4; ++n) {
            const std::int64_t d = std::int64_t(denominator)*n;
            if ((numerator+d/2)/d == fps) return n;
        }
        return 0;
    }

    // WGC timestamps use 100 ns units. Round the entire offset only once.
    constexpr std::int64_t offset(unsigned refreshes) const noexcept {
        return numerator ? (10'000'000LL*denominator*refreshes+numerator/2)/numerator : 0;
    }
};
}
