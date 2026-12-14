#include "Attach.hpp"

extern "C" {
__declspec(dllexport) Stream *FrameAtTimeCreate(HWND window) {
    auto *stream=new(std::nothrow) Stream(window);
    if(stream && !stream->channel) {delete stream; return nullptr;}
    return stream;
}
__declspec(dllexport) void FrameAtTimePresent(Stream *stream) { if(stream) stream->present(); }
__declspec(dllexport) void FrameAtTimePresented(Stream *stream,HRESULT result) {
    if(stream) stream->completed(result==S_OK);
}
__declspec(dllexport) void FrameAtTimeDestroy(Stream *stream) { delete stream; }
// Thread entry used by FrameAtTime.exe after loading this DLL into the chosen game.
__declspec(dllexport) DWORD WINAPI FrameAtTimeAttach(void *window) {
    return frame_at_time::attach::run(static_cast<HWND>(window));
}
}
