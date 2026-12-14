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
#include <mutex>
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
    bool render(double time,int pointer=-1,bool highlight=false) {
        // This probe owns the queue. Do not consume a game's waitable signal.
        if(ready && WaitForSingleObjectEx(ready,100,FALSE)!=WAIT_OBJECT_0) {
            std::fprintf(stderr,"DXGI queue wait: disabled after timeout or error\n");
            CloseHandle(ready);
            ready=nullptr;
        }
        MSG msg;
        while (PeekMessageW(&msg, nullptr, 0, 0, PM_REMOVE)) DispatchMessageW(&msg);
        if (!IsWindow(window)) return false;
        constexpr float bg[]{.115f,.115f,.115f,1}, grid[]{.24f,.24f,.24f,1};
        constexpr float mint[]{0,.8f,.6f,1}, amber[]{1,.65f,.12f,1};
        const auto color=highlight?amber:mint;
        RECT ticks[11];
        for (int i=0; i<11; ++i) ticks[i] = {32 + i*40, 39, 34 + i*40, 52};
        const int x = pointer>=0?pointer:232+static_cast<int>(200*std::sin(time*3.14159265));
        const RECT bar{x-3,14,x+4,77};
        if (!context) {
            native12.render(bg,grid,color,ticks,bar);
            return true;
        }
        context->ClearRenderTargetView(target.Get(), bg);
        context->ClearView(target.Get(), grid, ticks, 11);
        context->ClearView(target.Get(), color, &bar, 1);
        return true;
    }
    HRESULT present() { return chain->Present(0, flags); }
    ~Scene() { if(ready) CloseHandle(ready); if (window) DestroyWindow(window); }
};

#include "PacerClient.hpp"
#include "InputSampler.hpp"

// Every 13 polls shifts the press through all eight sample slots at 30 FPS.
// Keep edges even if a press and release both occur between game updates.
struct ProbeInput {
    struct Sample { Tick time=0, pressedAt=0; unsigned polls=0, presses=0; int x=232; } latest;
    std::mutex lock;
    bool held=false, wasInside=false;
    void poll(HWND mouseWindow) {
        POINT point{};
        RECT bounds{};
        const bool inside=mouseWindow && GetForegroundWindow()==mouseWindow &&
            GetCursorPos(&point) && ScreenToClient(mouseWindow,&point) &&
            GetClientRect(mouseWindow,&bounds) && PtInRect(&bounds,point);
        const bool clicked=inside && (GetAsyncKeyState(VK_LBUTTON)&0x8000);
        std::lock_guard guard(lock);
        latest.time=now();
        if(inside) latest.x=point.x;
        const bool down=mouseWindow?clicked:latest.polls%13<2;
        if(down && !held && (!mouseWindow || wasInside)) {
            if(!latest.presses) latest.pressedAt=latest.time;
            ++latest.presses;
        }
        held=down;
        wasInside=inside;
        ++latest.polls;
    }
    Sample consume() {
        std::lock_guard guard(lock);
        const auto sample=latest;
        latest.presses=0;
        return sample;
    }
};

// Benchmark: --d3d FPS seconds. Live preview: --clock or --d3d FPS, stdin updates.
int main(int argc, char** argv) {
    if (argc != 3 && argc != 4) return 1;
    // --plain/--plain12: a renderer without integration, for the injector tests.
    // --mouse is interactive. --input uses repeatable pulses without accessing devices.
    const std::string_view mode=argv[1];
    const bool mouse=mode=="--mouse" || mode=="--mouse12";
    const bool input=mouse || mode=="--input" || mode=="--input12";
    const bool plain=mode=="--plain" || mode=="--plain12";
    const bool waitable=mode=="--queue" || mode=="--queue12";
    const bool source=waitable || input || mode=="--source" || mode=="--source12";
    const bool dx12=mode.ends_with("12");
    const bool graphics=source || plain || mode=="--d3d";
    if (!graphics && mode!="--clock") return 1;
    const bool live = argc == 3;
    const int seconds = live ? 0 : std::atoi(argv[3]);
    // Live sources accept a second rate for every fifth frame ("125 70").
    // Publish both together so a scene change cannot mix two workloads.
    struct Workload { int normal, fifth; };
    const int fps=std::atoi(argv[2]);
    static std::atomic<Workload> workload{Workload{fps,0}};
    if ((!live && (seconds < 1 || seconds > 3600)) || fps > 1000 ||
        (fps < 20 && !(graphics && !live && fps == 0))) return 1;
    if (live) {
        std::thread([] {
            char buf[32];
            while (std::fgets(buf, sizeof buf, stdin)) {
                Workload next{};
                if (sscanf_s(buf,"%d %d",&next.normal,&next.fifth)<1 || next.normal==0) break;
                if (next.normal>=20 && next.normal<=1000 &&
                    (!next.fifth || (next.fifth>=20 && next.fifth<=1000))) workload.store(next);
            }
            workload.store({-1,0});
        }).detach();
    }
    Scene scene;
    if (graphics) scene.open(source || plain, dx12,waitable);
    PacerClient plugin;
    if(source && !plugin.connect(scene.handle(),Session::OfflineOptIn)) return 5;
    ProbeInput buttons;
    std::jthread sampler;
    if(input) sampler=sampleInput240(Session::OfflineOptIn,[&]{ buttons.poll(mouse?scene.handle():nullptr); });
    unsigned presses=0;
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_HIGHEST);
    Pacer pacer;
    const auto hz = frequency(), start = now();
    Tick last = 0;
    int previous = -1;
    unsigned frame=0;
    std::puts(input?"fps,time_s,interval_ms,polls,presses,sample_age_ms,press_age_ms,qpc":"fps,time_s,interval_ms");
    for (;;) {
        const auto load=workload.load();
        const int rate=load.normal;
        const auto update=now();
        const double time = double(update - start) / hz;
        if (rate < 0 || (!live && time >= seconds)) break;
        const auto sample=input?buttons.consume():ProbeInput::Sample{};
        presses+=sample.presses;
        if (graphics && !scene.render(input?presses*13.0/240:time,mouse?sample.x:-1,mouse && (presses&1))) break;
        if(source) {
            // Simulate a known render workload independently of the limiter's own delay.
            const int workRate=load.fifth && ++frame%5==0 ? load.fifth : rate;
            if(last && workRate) pacer.waitUntil((input?update:last)+hz/workRate);
            plugin.beforePresent();
        } else pacer.wait(rate, Session::OfflineOptIn);
        const auto timestamp = now();
        if (graphics) {
            const HRESULT hr=scene.present();
            if(source) plugin.afterPresent(hr);
            check(hr);
        }
        if (previous == rate) {
            const double secondsSinceStart=double(timestamp-start)/hz, ms=(timestamp-last)*1000.0/hz;
            if(input) {
                const double age=sample.presses?(timestamp-sample.pressedAt)*1000.0/hz:0;
                if(std::printf("%d,%.7f,%.7f,%u,%u,%.7f,%.7f,%lld\n",rate,secondsSinceStart,ms,
                    sample.polls,presses,(timestamp-sample.time)*1000.0/hz,age,timestamp)<0) return 4;
            } else if(std::printf("%d,%.7f,%.7f\n",rate,secondsSinceStart,ms)<0) return 4;
            if (live && std::fflush(stdout)) return 4;
        }
        previous = rate;
        last = timestamp;
    }
    return 0;
}
