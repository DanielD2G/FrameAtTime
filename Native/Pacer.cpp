#include "PresentLimiter.hpp"

extern "C" {
__declspec(dllexport) Stream *FrameAtTimeCreate(HWND window) {
    auto *stream=new(std::nothrow) Stream(window);
    if(stream && !stream->channel) {delete stream; return nullptr;}
    return stream;
}
__declspec(dllexport) void FrameAtTimePresent(Stream *stream) { if(stream) stream->present(); }
__declspec(dllexport) void FrameAtTimeDestroy(Stream *stream) { delete stream; }
}
