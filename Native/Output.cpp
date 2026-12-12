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
#include "FramePacer.hpp"

using namespace winrt;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using Access = ::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess;

static bool matches(HWND target,DWORD pid) {
    DWORD current = 0;
    return GetWindowThreadProcessId(target,&current) && current == pid && GetAncestor(target,GA_ROOT) == target;
}

static UINT divisor(int hz,int fps) {
    for (UINT i=1; i<=4; ++i)
        if (fps >= 20 && std::lround(double(hz)/i) == fps) return i;
    return 0;
}

static int run(HWND source, DWORD pid, int initial) {
    using namespace frame_at_time;
    if (!pid || !matches(source,pid) || source == GetDesktopWindow() || source == GetShellWindow()
        || (GetWindowLongPtrW(source,GWL_EXSTYLE)&WS_EX_TOPMOST)) return 2;
    const auto monitor = MonitorFromWindow(source,MONITOR_DEFAULTTONULL);
    MONITORINFOEXW display{};
    display.cbSize = sizeof display;
    DEVMODEW mode{};
    mode.dmSize = sizeof mode;
    if (!monitor || !GetMonitorInfoW(monitor,&display) ||
        !EnumDisplaySettingsW(display.szDevice,ENUM_CURRENT_SETTINGS,&mode)) return 3;
    const auto hz = static_cast<int>(mode.dmDisplayFrequency);
    if (!divisor(hz,initial)) return 4;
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
        DirectXPixelFormat::B8G8R8A8UIntNormalized,8,size);
    auto capture = pool.CreateCaptureSession(item);
    if (auto cursor = capture.try_as<IGraphicsCaptureSession2>()) cursor.IsCursorCaptureEnabled(false);
    if (auto timing = capture.try_as<IGraphicsCaptureSession5>())
        timing.MinUpdateInterval(std::chrono::milliseconds(1));
    auto available = std::make_shared<handle>(CreateEventW(nullptr,FALSE,FALSE,nullptr));
    if (!*available) return 8;
    auto arrival = pool.FrameArrived(auto_revoke,[available](auto&&,auto&&) noexcept {
        SetEvent(available->get());
    });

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
    check_hresult(device->CreateTexture2D(&texture,nullptr,latest.put()));
    int target = initial;
    HANDLE input = GetStdHandle(STD_INPUT_HANDLE);
    if (GetFileType(input) != FILE_TYPE_PIPE) return 1;
    int digits = 0;

    capture.StartCapture();
    const auto start = now(), freq = frequency();
    Tick previous = 0, lastSource = 0, lastFresh = start;
    Tick anchor = 0;
    Direct3D11CaptureFrame pendingFrame{nullptr};
    RECT position{};
    bool visible = false;
    // At a target change the previous interval is still in flight. Keep
    // both the requested and the expected interval in the raw recording.
    auto queued = divisor(hz,initial);
    auto expected = queued;
    std::puts("fps,time_s,present_ms,source_ticks,reused,refreshes,present_id,present_refresh,sync_refresh,sync_qpc,expected_step");
    std::fflush(stdout);
    while (target && matches(source,pid)) {
        DWORD pending = 0;
        if (!PeekNamedPipe(input,nullptr,0,nullptr,&pending,nullptr)) break;
        if (pending) {
            char chunk[64];
            DWORD n = 0;
            if (!ReadFile(input,chunk,std::min<DWORD>(sizeof chunk,pending),&n,nullptr)) break;
            for (DWORD i=0;i<n;++i) {
                if (chunk[i]=='\n') { target = digits; digits = 0; }
                else if (chunk[i]>='0' && chunk[i]<='9' && digits<=1000)
                    digits = digits*10+(chunk[i]-'0');
                else if (chunk[i]!='\r') return 4;
            }
            if (!target) break;
        }
        MSG msg;
        while (PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)) DispatchMessageW(&msg);
        if (!IsWindow(output)) break;
        if (IsIconic(source) || !IsWindowVisible(source)) {
            if (visible) ShowWindow(output,SW_HIDE);
            visible = false;
            previous = 0;
            anchor = 0;
            if (pendingFrame) { pendingFrame.Close(); pendingFrame = nullptr; }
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
        const auto count = divisor(hz,rate);
        if (!count) return 4;
        if (!previous) expected = queued = count;
        if (WaitForSingleObjectEx(ready.get(),500,FALSE)!=WAIT_OBJECT_0) return 10;
        bool fresh = false;
        bool waited = false;
        // Select the frame for a specific refresh, not whichever frame happened
        // to arrive just before this thread woke. Keep one refresh of headroom.
        const Tick period = 10'000'000LL/hz;
        const Tick wanted = anchor && anchor>=lastSource-2*period
            ? anchor+(expected-1)*period : 0;
        const Tick earliest = wanted ? wanted-period/2 : lastSource+(2*count-1)*period/2;
        Direct3D11CaptureFrame chosen{nullptr};
        Tick selected = lastSource;
        ResetEvent(available->get());
        for (int i=0; i<8; ++i) {
            auto frame = pendingFrame ? std::move(pendingFrame) : pool.TryGetNextFrame();
            if (!frame && !waited && (!fresh || selected < earliest)) {
                waited = true;
                if (WaitForSingleObject(available->get(),2)==WAIT_OBJECT_0) frame = pool.TryGetNextFrame();
            }
            if (!frame) break;
            const auto ticks = frame.SystemRelativeTime().count();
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
                if (wanted && selected>=earliest) break;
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
        if (!visible && !fresh) {
            // The first wait consumed a queue slot. Present to the hidden surface to release it.
            check_hresult(chain->Present(1,0));
            continue;
        }
        context->CopyResource(back.get(),latest.get());
        auto above = GetWindow(source,GW_HWNDPREV);
        if (!visible || !EqualRect(&position,&rect) || above != output) {
            if (above == output) above = GetWindow(output,GW_HWNDPREV);
            if (above && (GetWindowLongPtrW(above,GWL_EXSTYLE)&WS_EX_TOPMOST)) above = HWND_TOP;
            if (!SetWindowPos(output,above,rect.left,rect.top,size.Width,size.Height,
                              SWP_NOACTIVATE|SWP_SHOWWINDOW)) return 7;
            position = rect;
            visible = true;
        }
        const auto stamp = now();
        check_hresult(chain->Present(count,0));
        DXGI_FRAME_STATISTICS stats{};
        if (FAILED(chain->GetFrameStatistics(&stats))) stats = {};
        const auto sync = stats.SyncQPCTime.QuadPart;
        anchor = sync > 0 && stats.SyncRefreshCount == stats.PresentRefreshCount &&
            std::abs(stamp-sync) < freq*2*count/hz
            ? (sync/freq)*10'000'000LL+(sync%freq)*10'000'000LL/freq : 0;
        if (previous) {
            if (std::printf("%d,%.7f,%.7f,%lld,%d,%u,%u,%u,%u,%lld,%u\n",rate,double(stamp-start)/freq,
                double(stamp-previous)*1000.0/freq,lastSource,!fresh,count,stats.PresentCount,
                stats.PresentRefreshCount,stats.SyncRefreshCount,stats.SyncQPCTime.QuadPart,expected)<0 || std::fflush(stdout)) break;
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
    if (argc!=4) return 1;
    try {
        SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        init_apartment(apartment_type::multi_threaded);
        return run(reinterpret_cast<HWND>(std::strtoull(argv[1],nullptr,10)),std::strtoul(argv[2],nullptr,10),std::atoi(argv[3]));
    } catch (const hresult_error& ex) {
        std::fwprintf(stderr,L"Capture failed (0x%08x): %ls\n",static_cast<unsigned>(ex.code().value),ex.message().c_str());
        return 12;
    }
}
