#define NOMINMAX
#include "FramePacer.hpp"
#include <d3d11_1.h>
#include <d3d12.h>
#include <dxgi1_5.h>
#include <wrl/client.h>
#include <atomic>
#include <cstdio>
#include <cstdlib>
#include <thread>
#include <cmath>
#include <string_view>

using Microsoft::WRL::ComPtr;
using namespace frame_at_time;

static void check(HRESULT hr) {
    if (FAILED(hr)) {
        std::fprintf(stderr, "Direct3D error 0x%08lX\n", hr);
        std::exit(2);
    }
}

#include "SceneWindow.hpp"
#include "Probe12.hpp"

class Scene {
    HWND window = nullptr;
    ComPtr<ID3D11DeviceContext1> context;
    ComPtr<IDXGISwapChain1> chain;
    ComPtr<ID3D11RenderTargetView> target;
    Probe12 native12;
    UINT flags = 0;
    HANDLE ready=nullptr;
    void enableQueueWait() {
        ComPtr<IDXGISwapChain2> swap;
        DXGI_SWAP_CHAIN_DESC1 desc{};
        if(SUCCEEDED(chain->GetDesc1(&desc)) && (desc.Flags&DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT)
            && SUCCEEDED(chain.As(&swap)) && SUCCEEDED(swap->SetMaximumFrameLatency(1)))
            ready=swap->GetFrameLatencyWaitableObject();
        std::fprintf(stderr,"DXGI queue wait: %s\n",ready?"enabled":"unavailable");
    }
public:
    HWND handle() const { return window; }
    void open(bool source, bool dx12,bool waitable) {
        constexpr int w = 480, h = 132;
        RECT work{};
        SystemParametersInfoW(SPI_GETWORKAREA, 0, &work, 0);
        window = sceneWindow(source ? 0 : WS_EX_TOOLWINDOW,
            dx12 ? L"Frame At Time   /   D3D12" : L"Frame At Time   /   D3D11",
            work.right - w - 32, work.bottom - h - 48, w, h);
        if (!window) std::exit(3);
        if (dx12) {
            native12.open(window, chain, flags,waitable);
            if(waitable) enableQueueWait();
            ShowWindow(window, waitable ? SW_SHOWNOACTIVATE : SW_SHOWNORMAL);
            return;
        }
        ComPtr<ID3D11Device> device;
        ComPtr<ID3D11DeviceContext> base;
        check(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, 0, nullptr, 0,
            D3D11_SDK_VERSION, &device, nullptr, &base));
        check(base.As(&context));
        ComPtr<IDXGIDevice> dxgi;
        ComPtr<IDXGIAdapter> adapter;
        ComPtr<IDXGIFactory2> factory;
        check(device.As(&dxgi));
        check(dxgi->GetAdapter(&adapter));
        check(adapter->GetParent(IID_PPV_ARGS(&factory)));
        DXGI_ADAPTER_DESC info{};
        check(adapter->GetDesc(&info));
        std::fwprintf(stderr, L"%ls\n", info.Description);
        ComPtr<IDXGIFactory5> modern;
        BOOL tearing = FALSE;
        if (SUCCEEDED(factory.As(&modern)))
            modern->CheckFeatureSupport(DXGI_FEATURE_PRESENT_ALLOW_TEARING, &tearing, sizeof tearing);
        DXGI_SWAP_CHAIN_DESC1 desc{};
        desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.SampleDesc.Count = 1;
        desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
        desc.BufferCount = 3;
        desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
        if (tearing) {
            desc.Flags = DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING;
            flags = DXGI_PRESENT_ALLOW_TEARING;
        }
        if(waitable) desc.Flags |= DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT;
        HRESULT result=factory->CreateSwapChainForHwnd(device.Get(),window,&desc,nullptr,nullptr,&chain);
        if(FAILED(result) && waitable) {
            desc.Flags &= ~DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT;
            result=factory->CreateSwapChainForHwnd(device.Get(),window,&desc,nullptr,nullptr,&chain);
        }
        check(result);
        if(waitable) enableQueueWait();
        factory->MakeWindowAssociation(window, DXGI_MWA_NO_ALT_ENTER);
        ComPtr<ID3D11Texture2D> buffer;
        check(chain->GetBuffer(0, IID_PPV_ARGS(&buffer)));
        check(device->CreateRenderTargetView(buffer.Get(), nullptr, &target));
        ShowWindow(window, source && !waitable ? SW_SHOWNORMAL : SW_SHOWNOACTIVATE);
    }
    bool render(double time) {
        // This probe owns the queue. Do not consume a game's waitable signal.
        if(ready && WaitForSingleObjectEx(ready,100,FALSE)!=WAIT_OBJECT_0) {
            std::fprintf(stderr,"DXGI queue wait: disabled after timeout or error\n");
            CloseHandle(ready);
            ready=nullptr;
        }
        MSG msg;
        while (PeekMessageW(&msg, nullptr, 0, 0, PM_REMOVE)) DispatchMessageW(&msg);
        if (!IsWindow(window)) return false;
        constexpr float bg[]{.115f,.115f,.115f,1}, grid[]{.24f,.24f,.24f,1}, mint[]{0,.8f,.6f,1};
        RECT ticks[11];
        for (int i=0; i<11; ++i) ticks[i] = {32 + i*40, 39, 34 + i*40, 52};
        const int x = 232 + static_cast<int>(200 * std::sin(time * 3.14159265));
        const RECT bar{x-3,14,x+4,77};
        if (!context) {
            native12.render(bg,grid,mint,ticks,bar);
            return true;
        }
        context->ClearRenderTargetView(target.Get(), bg);
        context->ClearView(target.Get(), grid, ticks, 11);
        context->ClearView(target.Get(), mint, &bar, 1);
        return true;
    }
    HRESULT present() { return chain->Present(0, flags); }
    ~Scene() { if(ready) CloseHandle(ready); if (window) DestroyWindow(window); }
};

#include "PacerClient.hpp"

// Benchmark: --d3d FPS seconds. Live preview: --clock or --d3d FPS, stdin updates.
int main(int argc, char** argv) {
    if (argc != 3 && argc != 4) return 1;
    // --plain/--plain12: a renderer without integration, for the injector tests.
    const bool plain12 = std::string_view(argv[1]) == "--plain12";
    const bool queue12=std::string_view(argv[1])=="--queue12";
    const bool waitable=queue12 || std::string_view(argv[1])=="--queue";
    const bool dx12 = plain12 || queue12 || std::string_view(argv[1]) == "--source12";
    const bool source = !plain12 && (dx12 || waitable || std::string_view(argv[1]) == "--source");
    const bool plain = plain12 || std::string_view(argv[1]) == "--plain";
    const bool graphics = source || plain || std::string_view(argv[1]) == "--d3d";
    if (!graphics && std::string_view(argv[1]) != "--clock") return 1;
    const bool live = argc == 3;
    const int seconds = live ? 0 : std::atoi(argv[3]);
    static std::atomic<int> fps{std::atoi(argv[2])};
    if ((!live && (seconds < 1 || seconds > 3600)) || fps > 1000 ||
        (fps < 20 && !(graphics && !live && fps == 0))) return 1;
    if (live) {
        std::thread([] {
            char buf[32];
            while (std::fgets(buf, sizeof buf, stdin)) {
                const int rate = std::atoi(buf);
                if (rate == 0) break;
                if (rate >= 20 && rate <= 1000) fps = rate;
            }
            fps = -1;
        }).detach();
    }
    Scene scene;
    if (graphics) scene.open(source || plain, dx12,waitable);
    PacerClient plugin;
    if(source && !plugin.connect(scene.handle(),Session::OfflineOptIn)) return 5;
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_HIGHEST);
    Pacer pacer;
    const auto hz = frequency(), start = now();
    Tick last = 0;
    int previous = -1;
    std::puts("fps,time_s,interval_ms");
    for (;;) {
        const int rate = fps;
        const double time = double(now() - start) / hz;
        if (rate < 0 || (!live && time >= seconds) || (graphics && !scene.render(time))) break;
        if(source) {
            // Simulate a known render workload independently of the limiter's own delay.
            if(last && rate) pacer.waitUntil(last+hz/rate);
            plugin.beforePresent();
        } else pacer.wait(rate, Session::OfflineOptIn);
        const auto timestamp = now();
        if (graphics) {
            const HRESULT hr=scene.present();
            if(source) plugin.afterPresent(hr);
            check(hr);
        }
        if (previous == rate) {
            if (std::printf("%d,%.7f,%.7f\n", rate, double(timestamp-start)/hz,
                    (timestamp-last)*1000.0/hz) < 0) return 4;
            if (live && std::fflush(stdout)) return 4;
        }
        previous = rate;
        last = timestamp;
    }
    return 0;
}
