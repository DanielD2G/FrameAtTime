#define NOMINMAX
#include <windows.h>
#include <dwmapi.h>
#include <d3d11.h>
#include <dxgi1_3.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <cstdio>
#include <cstdlib>
#include <algorithm>
#include <memory>
#include <cmath>
#include <vector>
#include <cstring>
#include "FramePacer.hpp"
#include "Refresh.hpp"
#include "AutoRate.hpp"
#include "WindowWarp.hpp"

using namespace winrt;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using Access = ::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess;

static bool matches(HWND target,DWORD pid) {
    DWORD current = 0;
    return GetWindowThreadProcessId(target,&current) && current == pid && GetAncestor(target,GA_ROOT) == target;
}

static frame_at_time::Refresh refreshFor(const wchar_t* device) {
    using namespace frame_at_time;
    for (int attempt=0; attempt<3; ++attempt) {
        UINT32 paths=0, modes=0;
        if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS,&paths,&modes)!=ERROR_SUCCESS) break;
        std::vector<DISPLAYCONFIG_PATH_INFO> path(paths);
        std::vector<DISPLAYCONFIG_MODE_INFO> mode(modes);
        const auto error = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS,&paths,path.data(),&modes,mode.data(),nullptr);
        if (error==ERROR_INSUFFICIENT_BUFFER) continue;
        if (error!=ERROR_SUCCESS) break;
        Refresh result;
        for (UINT32 i=0; i<paths; ++i) {
            const auto& s = path[i].sourceInfo;
            const auto& t = path[i].targetInfo;
            DISPLAYCONFIG_SOURCE_DEVICE_NAME source{};
            source.header = { DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,sizeof source,s.adapterId,s.id };
            if (DisplayConfigGetDeviceInfo(&source.header)!=ERROR_SUCCESS) continue;
            if (device && lstrcmpiW(device,source.viewGdiDeviceName)) continue;
            const Refresh current{t.refreshRate.Numerator,t.refreshRate.Denominator};
            if (!device) {
                std::wprintf(L"%ls desktop=%u/%u Hz QPC=%lld Hz",source.viewGdiDeviceName,
                    current.numerator,current.denominator,frequency());
                if (t.modeInfoIdx<modes && mode[t.modeInfoIdx].infoType==DISPLAYCONFIG_MODE_INFO_TYPE_TARGET) {
                    const auto& v = mode[t.modeInfoIdx].targetMode.targetVideoSignalInfo;
                    std::wprintf(L" signal=%u/%u Hz pixelRate=%llu active=%ux%u total=%ux%u scan=%u",
                        v.vSyncFreq.Numerator,v.vSyncFreq.Denominator,v.pixelRate,v.activeSize.cx,v.activeSize.cy,
                        v.totalSize.cx,v.totalSize.cy,static_cast<unsigned>(v.scanLineOrdering));
                }
                std::wprintf(L"\n");
            } else if (result.denominator) return {}; // Cloned, ambiguous timing.
            result = current;
        }
        return result;
    }
    return {};
}

static int run(HWND source, DWORD pid, int initial,int fov,int sensitivity,int delay,bool cursor,bool automatic,bool meter) {
    using namespace frame_at_time;
    if (!pid || !matches(source,pid) || source == GetDesktopWindow() || source == GetShellWindow()
        || (!meter && (GetWindowLongPtrW(source,GWL_EXSTYLE)&WS_EX_TOPMOST))) return 2;
    const auto monitor = MonitorFromWindow(source,MONITOR_DEFAULTTONULL);
    MONITORINFOEXW display{};
    display.cbSize = sizeof display;
    if (!monitor || !GetMonitorInfoW(monitor,&display)) return 3;
    const auto refresh = refreshFor(display.szDevice);
    if (!meter && (!refresh.numerator || !refresh.denominator)) return 3;
    const int maximum = meter ? 0 : AutoRate(refresh).target();
    if (!meter && (initial<20 || initial>maximum || (fov && !refresh.divisor(initial)))) return 4;
    if (!GraphicsCaptureSession::IsSupported()) return 5;
    auto factory = get_activation_factory<GraphicsCaptureItem,IGraphicsCaptureItemInterop>();
    GraphicsCaptureItem item{nullptr};
    check_hresult(factory->CreateForWindow(source,guid_of<GraphicsCaptureItem>(),put_abi(item)));
    auto size = item.Size();
    if (size.Width < 32 || size.Height < 32) return 6;

    com_ptr<ID3D11Device> device;
    com_ptr<ID3D11DeviceContext> context;
    check_hresult(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,
        nullptr,0,D3D11_SDK_VERSION,device.put(),nullptr,context.put()));
    auto dxgi = device.as<IDXGIDevice>();
    com_ptr<IDXGIAdapter> adapter;
    com_ptr<IDXGIFactory2> swapFactory;
    check_hresult(dxgi->GetAdapter(adapter.put()));
    check_hresult(adapter->GetParent(IID_PPV_ARGS(swapFactory.put())));
    winrt::Windows::Foundation::IInspectable wrapped{nullptr};
    check_hresult(CreateDirect3D11DeviceFromDXGIDevice(dxgi.get(),reinterpret_cast<IInspectable**>(put_abi(wrapped))));
    auto pool = Direct3D11CaptureFramePool::CreateFreeThreaded(wrapped.as<Direct3D11::IDirect3DDevice>(),
        DirectXPixelFormat::B8G8R8A8UIntNormalized,meter?3:8,size);
    auto capture = pool.CreateCaptureSession(item);
    if (auto options = capture.try_as<IGraphicsCaptureSession2>()) options.IsCursorCaptureEnabled(false);
    if (auto timing = capture.try_as<IGraphicsCaptureSession5>())
        timing.MinUpdateInterval(std::chrono::milliseconds(1));
    auto available = std::make_shared<handle>(CreateEventW(nullptr,FALSE,FALSE,nullptr));
    if (!*available) return 8;
    auto arrival = pool.FrameArrived(auto_revoke,[available](auto&&,auto&&) noexcept {
        SetEvent(available->get());
    });

    if (meter) {
        // Capture arrival intervals only. No swap chain, pixel readback or paced output.
        auto pipe = GetStdHandle(STD_INPUT_HANDLE);
        long long previous = 0;
        capture.StartCapture();
        while (matches(source,pid) && PeekNamedPipe(pipe,nullptr,0,nullptr,nullptr,nullptr)) {
            // GameWatch owns foreground transitions and closes this pipe on
            // focus loss. Avoid restarting capture on transient HWND changes.
            if (IsIconic(source) || !IsWindowVisible(source)) break;
            if (WaitForSingleObject(available->get(),100)!=WAIT_OBJECT_0) continue;
            for (int i=0; i<3; ++i) {
                auto frame = pool.TryGetNextFrame();
                if (!frame) break;
                const auto ticks = frame.SystemRelativeTime().count();
                frame.Close();
                if (ticks<=previous) continue;
                if (previous && std::printf("%lld\n",ticks-previous)<0) return 0;
                previous=ticks;
            }
            if (std::fflush(stdout)) break;
        }
        arrival.revoke();
        capture.Close();
        pool.Close();
        return 0;
    }

    const auto period = refresh.offset(1);
    // The game keeps focus and receives pointer input. Never put this above other applications.
    HWND output = CreateWindowExW(WS_EX_NOACTIVATE|WS_EX_LAYERED|WS_EX_TRANSPARENT|WS_EX_TOOLWINDOW,
        L"STATIC",L"Frame At Time - Paced output",WS_POPUP,0,0,size.Width,size.Height,
        nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
    if (!output || !SetLayeredWindowAttributes(output,0,255,LWA_ALPHA)) return 7;
    DXGI_SWAP_CHAIN_DESC1 desc{};
    desc.Width = size.Width;
    desc.Height = size.Height;
    desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    desc.SampleDesc.Count = 1;
    desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
    desc.BufferCount = 3;
    desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
    desc.Flags = DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT;
    com_ptr<IDXGISwapChain1> chain;
    check_hresult(swapFactory->CreateSwapChainForHwnd(device.get(),output,&desc,nullptr,nullptr,chain.put()));
    auto timed = chain.as<IDXGISwapChain2>();
    check_hresult(timed->SetMaximumFrameLatency(1));
    handle ready{timed->GetFrameLatencyWaitableObject()};
    if (!ready) return 8;
    com_ptr<ID3D11Texture2D> back, latest;
    check_hresult(chain->GetBuffer(0,IID_PPV_ARGS(back.put())));
    D3D11_TEXTURE2D_DESC texture{};
    back->GetDesc(&texture);
    texture.BindFlags = texture.MiscFlags = 0;
    if(fov) texture.BindFlags=D3D11_BIND_SHADER_RESOURCE;
    check_hresult(device->CreateTexture2D(&texture,nullptr,latest.put()));
    WindowWarp warp;
    if(fov) warp.setup(source,output,device.get(),context.get(),latest.get(),back.get(),fov,sensitivity,delay,cursor);
    int target = initial;
    AutoRate tuner(refresh,initial);
    Pacer pacer;
    if (automatic && initial != tuner.target()) return 4;
    Tick windowStart = 0, newest = 0;
    unsigned inputs = 0, outputs = 0, faults = 0;
    double inputRate = 0;
    UINT lastId = 0, lastRefresh = 0;
    HANDLE input = GetStdHandle(STD_INPUT_HANDLE);
    if (GetFileType(input) != FILE_TYPE_PIPE) return 1;
    int digits = 0;
    bool requestedAuto=false, measurement=false;
    double gameRate=0;
    Tick measuredAt=0;

    capture.StartCapture();
    const auto start = now(), freq = frequency();
    Tick previous = 0, lastSource = 0, lastFresh = start;
    Tick anchor = 0;
    Direct3D11CaptureFrame pendingFrame{nullptr};
    RECT position{};
    bool visible = false;
    // At a target change the previous interval is still in flight. Keep
    // both the requested and the expected interval in the raw recording.
    auto queued = refresh.divisor(initial);
    auto expected = queued;
    std::puts("fps,time_s,present_ms,source_ticks,reused,refreshes,present_id,present_refresh,sync_refresh,sync_qpc,expected_step,present_qpc,qpc_hz,submit_id,wanted_ticks,wait_us,warped,captured,auto_input_fps");
    std::fflush(stdout);
    while (target && matches(source,pid)) {
        DWORD pending = 0;
        if (!PeekNamedPipe(input,nullptr,0,nullptr,&pending,nullptr)) break;
        if (pending) {
            char chunk[64];
            DWORD n = 0;
            if (!ReadFile(input,chunk,std::min<DWORD>(sizeof chunk,pending),&n,nullptr)) break;
            for (DWORD i=0;i<n;++i) {
                if (chunk[i]=='\n') {
                    if(measurement) {
                        gameRate=digits/10.;
                        measuredAt=now();
                        digits=0;
                        measurement=false;
                        continue;
                    }
                    automatic = requestedAuto;
                    requestedAuto=false;
                    if (automatic) { tuner = AutoRate(refresh,digits?digits:maximum); windowStart = 0; }
                    target = automatic ? tuner.target() : digits;
                    digits = 0;
                }
                else if (chunk[i]=='I' && !digits && !requestedAuto) measurement=true;
                else if (chunk[i]=='A' && !digits && !fov) requestedAuto = true;
                else if (chunk[i]>='0' && chunk[i]<='9' && digits>=0 && digits<=1000)
                    digits = digits*10+(chunk[i]-'0');
                else if (chunk[i]!='\r') return 4;
            }
            if (!target) break;
        }
        MSG msg;
        if(fov) warp.poll();
        if(fov) {
            while(PeekMessageW(&msg,nullptr,0,WM_INPUT-1,PM_REMOVE)) DispatchMessageW(&msg);
            while(PeekMessageW(&msg,nullptr,WM_INPUT+1,0xffff,PM_REMOVE)) DispatchMessageW(&msg);
        } else while (PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)) DispatchMessageW(&msg);
        if (!IsWindow(output)) break;
        if (IsIconic(source) || !IsWindowVisible(source)) {
            if (visible) ShowWindow(output,SW_HIDE);
            visible = false;
            previous = 0;
            pacer.waitForOutput(0);
            anchor = 0;
            lastSource = 0;
            windowStart = newest = 0;
            inputRate = 0;
            tuner.resetHistory();
            if (pendingFrame) { pendingFrame.Close(); pendingFrame = nullptr; }
            for (int i=0;i<8;++i) {
                auto stale = pool.TryGetNextFrame();
                if (!stale) break;
                stale.Close();
            }
            lastFresh = now();
            Sleep(40);
            continue;
        }
        if (MonitorFromWindow(source,MONITOR_DEFAULTTONULL) != monitor ||
            (GetWindowLongPtrW(source,GWL_EXSTYLE)&WS_EX_TOPMOST)) return 9;
        RECT rect{};
        check_hresult(DwmGetWindowAttribute(source,DWMWA_EXTENDED_FRAME_BOUNDS,&rect,sizeof rect));
        if (std::abs(rect.right-rect.left-size.Width)>2 || std::abs(rect.bottom-rect.top-size.Height)>2) return 9;
        const int rate = target;
        const auto count = refresh.divisor(rate);
        if (rate<20 || rate>maximum || (fov && !count)) return 4;
        if (!previous) expected = queued = count;
        // Do not spend the first presentation slot on a blank buffer.
        if (!visible && !pendingFrame) {
            pendingFrame = pool.TryGetNextFrame();
            if (!pendingFrame) {
                if (now()-lastFresh>freq) return 11;
                WaitForSingleObject(available->get(),20);
                continue;
            }
            // Let the capture pool fill before taking over the game window.
            // Present can initially wake before the first vblank.
            Sleep(static_cast<DWORD>((refresh.offset(2)+9999)/10000));
        }
        if (WaitForSingleObjectEx(ready.get(),500,FALSE)!=WAIT_OBJECT_0) return 10;
        if(!count) pacer.waitForOutput(rate);
        else pacer.waitForOutput(0);
        const auto wake = now();
        bool fresh = false;
        unsigned captured = 0;
        // Select the frame for a specific refresh, not whichever frame happened
        // to arrive just before this thread woke. Keep one refresh of headroom.
        const Tick predicted = expected ? anchor+refresh.offset(expected-1) : 0;
        // Auto must drain the pool even at integral output ratios. Limiting
        // intake to one frame per output would mask a faster source.
        const Tick wanted = !previous || fov || automatic || !expected || !count ? 0 :
            anchor && predicted > lastSource+period/2 ? predicted : lastSource+refresh.offset(expected);
        const Tick earliest = wanted-period/2;
        // Bound capture waits to less than half a refresh, even when an old
        // notification arrives after its frame has already been consumed.
        const Tick deadline = wake + (count ? std::min(freq/250,freq*period/20'000'000) : 0);
        Direct3D11CaptureFrame chosen{nullptr};
        Tick selected = lastSource;
        for (int i=0; i<8; ++i) {
            auto frame = pendingFrame ? std::move(pendingFrame) : pool.TryGetNextFrame();
            while (!frame && !fov && (!fresh || selected < earliest)) {
                const auto ms = (deadline-now())*1000/freq;
                if (ms<=0 || WaitForSingleObject(available->get(),static_cast<DWORD>(ms))!=WAIT_OBJECT_0) break;
                frame = pool.TryGetNextFrame();
            }
            if (!frame) break;
            const auto ticks = frame.SystemRelativeTime().count();
            // Count every new source frame, including those skipped when the
            // output is slower. A deferred frame can appear in two iterations.
            if (ticks > newest) { newest = ticks; ++captured; }
            const auto actual = frame.ContentSize();
            if (actual.Width != size.Width || actual.Height != size.Height) return 9;
            if (ticks > selected) {
                if (wanted && chosen && std::abs(ticks-wanted) >= std::abs(selected-wanted)) {
                    pendingFrame = std::move(frame);
                    break;
                }
                if (chosen) chosen.Close();
                chosen = std::move(frame);
                selected = ticks;
                fresh = true;
                if (count && !fov && !automatic && selected>=earliest) break;
            } else frame.Close();
        }
        if (chosen) {
            com_ptr<ID3D11Texture2D> surface;
            check_hresult(chosen.Surface().as<Access>()->GetInterface(IID_PPV_ARGS(surface.put())));
            context->CopyResource(latest.get(),surface.get());
            chosen.Close();
            lastSource = selected;
            lastFresh = now();
        }
        if (now() - lastFresh > freq) return 11;
        if (!visible && !fresh) return 11;
        if(!fov) context->CopyResource(back.get(),latest.get());
        auto above = GetWindow(source,GW_HWNDPREV);
        if (!visible || !EqualRect(&position,&rect) || above != output) {
            if (above == output) above = GetWindow(output,GW_HWNDPREV);
            if (above && (GetWindowLongPtrW(above,GWL_EXSTYLE)&WS_EX_TOPMOST)) above = HWND_TOP;
            if (!SetWindowPos(output,above,rect.left,rect.top,size.Width,size.Height,
                              SWP_NOACTIVATE|SWP_SHOWWINDOW)) return 7;
            position = rect;
            visible = true;
        }
        bool corrected=fov && warp.draw(context.get(),lastSource);
        const auto stamp = now();
        check_hresult(chain->Present(count,0));
        UINT submitted = 0;
        if (FAILED(chain->GetLastPresentCount(&submitted))) submitted = 0;
        DXGI_FRAME_STATISTICS stats{};
        if (FAILED(chain->GetFrameStatistics(&stats))) stats = {};
        const auto sync = stats.SyncQPCTime.QuadPart;
        if (automatic) {
            if (!windowStart || stamp-previous > freq/2) {
                tuner.resetHistory();
                windowStart = stamp;
                inputs = outputs = faults = 0;
                inputRate = 0;
            } else {
                inputs += captured;
                ++outputs;
                if (expected && count && lastId && stats.PresentCount == lastId+1 &&
                    stats.PresentRefreshCount-lastRefresh != expected) ++faults;
                if (stamp-windowStart >= freq) {
                    // The game's own Present stream is independent of desktop coalescing.
                    // Fail back to captured frames if that stream goes stale.
                    inputRate = gameRate>0 && stamp-measuredAt<2*freq
                        ? gameRate : double(inputs)*freq/(stamp-windowStart);
                    target = tuner.observe(inputRate,double(faults)/outputs);
                    windowStart = stamp;
                    inputs = outputs = faults = 0;
                }
            }
            lastId = stats.PresentCount;
            lastRefresh = stats.PresentRefreshCount;
        }
        anchor = sync > 0 && stats.SyncRefreshCount == stats.PresentRefreshCount &&
            std::abs(stamp-sync) < freq*refresh.offset(2*count)/10'000'000
            ? (sync/freq)*10'000'000LL+(sync%freq)*10'000'000LL/freq : 0;
        if (previous) {
            if (std::printf("%d,%.7f,%.7f,%lld,%d,%u,%u,%u,%u,%lld,%u,%lld,%lld,%u,%lld,%lld,%d,%u,%.3f\n",rate,double(stamp-start)/freq,
                double(stamp-previous)*1000.0/freq,lastSource,!fresh,count,stats.PresentCount,
                stats.PresentRefreshCount,stats.SyncRefreshCount,stats.SyncQPCTime.QuadPart,expected,
                stamp,freq,submitted,wanted,(stamp-wake)*1'000'000/freq,corrected,captured,automatic?inputRate:-1.)<0 || std::fflush(stdout)) break;
        }
        expected = queued;
        queued = count;
        previous = stamp;
    }
    arrival.revoke();
    if (pendingFrame) pendingFrame.Close();
    capture.Close();
    pool.Close();
    DestroyWindow(output);
    return 0;
}

int main(int argc,char** argv) {
    if (argc==2 && !std::strcmp(argv[1],"--signal")) return refreshFor(nullptr).denominator ? 0 : 3;
    bool automatic=argc==5 && !std::strcmp(argv[4],"auto");
    bool meter=argc==5 && !std::strcmp(argv[4],"meter");
    if (!meter && !automatic && argc!=4 && argc!=7 && argc!=8) return 1;
    bool cursor=argc==8;
    if(cursor && std::strcmp(argv[7],"cursor")) return 1;
    int fov=0,sensitivity=0,delay=0;
    if(argc>=7) {
        fov=std::atoi(argv[4]); sensitivity=std::atoi(argv[5]); delay=std::atoi(argv[6]);
        if(fov<50 || fov>140 || sensitivity<720 || sensitivity>360000 || delay<0 || delay>60) return 1;
    }
    try {
        SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        init_apartment(apartment_type::multi_threaded);
        return run(reinterpret_cast<HWND>(std::strtoull(argv[1],nullptr,10)),std::strtoul(argv[2],nullptr,10),std::atoi(argv[3]),fov,sensitivity,delay,cursor,automatic,meter);
    } catch (const hresult_error& ex) {
        std::fwprintf(stderr,L"Capture failed (0x%08x): %ls\n",static_cast<unsigned>(ex.code().value),ex.message().c_str());
        return 12;
    }
}
