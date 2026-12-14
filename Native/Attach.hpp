#pragma once
#include "PresentLimiter.hpp"
#include "Shield.hpp"
#include <d3d11.h>
#include <d3d12.h>
#include <dxgi1_4.h>
#include <wrl/client.h>
#include <atomic>
#include <bit>

// Loaded by FrameAtTime.exe into the one game the user chose. Paces IDXGISwapChain::Present
// for the chosen top-level window only. It exposes no loader, no code execution and no memory
// access: the desktop still only writes an FPS integer and a heartbeat into the channel.
namespace frame_at_time::attach {
using Microsoft::WRL::ComPtr;

enum Result : DWORD {
    Ok=0, BadWindow=10, NoGrant=11, NoGraphics=12, Protected=13, HookFailed=14, Full=15
};

using PresentFn=HRESULT(STDMETHODCALLTYPE *)(IDXGISwapChain *,UINT,UINT);
using Present1Fn=HRESULT(STDMETHODCALLTYPE *)(IDXGISwapChain1 *,UINT,UINT,const DXGI_PRESENT_PARAMETERS *);
constexpr int presentSlot=8, present1Slot=22;

struct Table { void **vtable; PresentFn present; Present1Fn present1; };
inline Table tables[4];
inline std::atomic<int> tableCount{0};

inline SRWLOCK lock=SRWLOCK_INIT;
inline HWND windows[8];
inline Stream *streams[8];
inline int windowCount=0;
inline std::atomic<LONG> generation{0};

inline const Table &tableFor(void *chain) noexcept {
    void **vtable=*static_cast<void ***>(chain);
    const int count=tableCount.load(std::memory_order_acquire);
    for(int i=0;i<count;++i) if(tables[i].vtable==vtable) return tables[i];
    return tables[0];
}

inline Stream *streamFor(IDXGISwapChain *chain) noexcept {
    thread_local IDXGISwapChain *lastChain=nullptr;
    thread_local Stream *lastStream=nullptr;
    thread_local LONG lastGeneration=-1;
    const LONG current=generation.load(std::memory_order_acquire);
    if(chain==lastChain && current==lastGeneration) return lastStream;
    lastChain=chain;
    lastGeneration=current;
    lastStream=nullptr;
    DXGI_SWAP_CHAIN_DESC desc{};
    if(FAILED(chain->GetDesc(&desc)) || !desc.OutputWindow) return nullptr;
    const HWND root=GetAncestor(desc.OutputWindow,GA_ROOT);
    AcquireSRWLockExclusive(&lock);
    for(int i=0;i<windowCount;++i) {
        if(windows[i]!=root && windows[i]!=desc.OutputWindow) continue;
        if(!streams[i]) {
            auto *created=new(std::nothrow) Stream(windows[i]);
            if(created && !created->channel) {delete created; created=nullptr;}
            streams[i]=created;
        }
        lastStream=streams[i];
        break;
    }
    ReleaseSRWLockExclusive(&lock);
    return lastStream;
}

inline thread_local int depth=0;
inline Stream *pace(IDXGISwapChain *chain,UINT flags) noexcept {
    // Present1 can route through Present inside DXGI: pace the outermost call only.
    if(depth!=1 || (flags & DXGI_PRESENT_TEST)) return nullptr;
    auto *stream=streamFor(chain);
    if(stream) stream->present();
    return stream;
}

inline HRESULT STDMETHODCALLTYPE hookPresent(IDXGISwapChain *chain,UINT sync,UINT flags) {
    ++depth;
    auto *stream=pace(chain,flags);
    const HRESULT hr=tableFor(chain).present(chain,sync,flags);
    if(stream) stream->completed(hr==S_OK);
    --depth;
    return hr;
}

inline HRESULT STDMETHODCALLTYPE hookPresent1(IDXGISwapChain1 *chain,UINT sync,UINT flags,
    const DXGI_PRESENT_PARAMETERS *parameters) {
    ++depth;
    auto *stream=pace(chain,flags);
    const HRESULT hr=tableFor(chain).present1(chain,sync,flags,parameters);
    if(stream) stream->completed(hr==S_OK);
    --depth;
    return hr;
}

inline bool patch(IDXGISwapChain1 *chain) noexcept {
    void **vtable=*reinterpret_cast<void ***>(chain);
    const int count=tableCount.load();
    for(int i=0;i<count;++i) if(tables[i].vtable==vtable) return true;
    if(count==static_cast<int>(std::size(tables))) return false;
    if(vtable[presentSlot]==std::bit_cast<void *>(&hookPresent)) return true;
    tables[count]={vtable,std::bit_cast<PresentFn>(vtable[presentSlot]),
        std::bit_cast<Present1Fn>(vtable[present1Slot])};
    tableCount.store(count+1,std::memory_order_release);
    DWORD old=0;
    void **first=vtable+presentSlot;
    const SIZE_T span=sizeof(void *)*(present1Slot-presentSlot+1);
    if(!VirtualProtect(first,span,PAGE_READWRITE,&old)) return false;
    InterlockedExchangePointer(vtable+presentSlot,std::bit_cast<void *>(&hookPresent));
    InterlockedExchangePointer(vtable+present1Slot,std::bit_cast<void *>(&hookPresent1));
    VirtualProtect(first,span,old,&old);
    return true;
}

// Short-lived hidden window used only to read the swap chain vtable of the loaded DXGI.
struct Scratch {
    HWND window=nullptr;
    Scratch() noexcept {
        WNDCLASSEXW wc{sizeof wc};
        wc.lpfnWndProc=DefWindowProcW;
        wc.hInstance=GetModuleHandleW(nullptr);
        wc.lpszClassName=L"FrameAtTimeScratch";
        RegisterClassExW(&wc);
        window=CreateWindowExW(0,wc.lpszClassName,L"",WS_OVERLAPPED,0,0,64,64,nullptr,nullptr,wc.hInstance,nullptr);
    }
    ~Scratch() { if(window) DestroyWindow(window); }
};

inline DXGI_SWAP_CHAIN_DESC1 scratchDesc() noexcept {
    DXGI_SWAP_CHAIN_DESC1 desc{};
    desc.Width=desc.Height=64;
    desc.Format=DXGI_FORMAT_B8G8R8A8_UNORM;
    desc.SampleDesc.Count=1;
    desc.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;
    desc.BufferCount=2;
    desc.SwapEffect=DXGI_SWAP_EFFECT_FLIP_DISCARD;
    return desc;
}

inline ComPtr<IDXGIFactory2> factory() noexcept {
    using Create=HRESULT(WINAPI *)(REFIID,void **);
    ComPtr<IDXGIFactory2> result;
    const HMODULE dxgi=GetModuleHandleW(L"dxgi.dll");
    auto create=dxgi?std::bit_cast<Create>(GetProcAddress(dxgi,"CreateDXGIFactory1")):nullptr;
    if(create) create(IID_PPV_ARGS(&result));
    return result;
}

inline bool hook11(HWND window) noexcept {
    const HMODULE d3d11=GetModuleHandleW(L"d3d11.dll");
    auto create=d3d11?std::bit_cast<PFN_D3D11_CREATE_DEVICE>(GetProcAddress(d3d11,"D3D11CreateDevice")):nullptr;
    auto dxgi=factory();
    if(!create || !dxgi) return false;
    ComPtr<ID3D11Device> device;
    for(auto type:{D3D_DRIVER_TYPE_HARDWARE,D3D_DRIVER_TYPE_WARP})
        if(SUCCEEDED(create(nullptr,type,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&device,nullptr,nullptr))) break;
    if(!device) return false;
    const auto desc=scratchDesc();
    ComPtr<IDXGISwapChain1> chain;
    return SUCCEEDED(dxgi->CreateSwapChainForHwnd(device.Get(),window,&desc,nullptr,nullptr,&chain)) && patch(chain.Get());
}

inline bool hook12(HWND window) noexcept {
    const HMODULE d3d12=GetModuleHandleW(L"d3d12.dll");
    auto create=d3d12?std::bit_cast<PFN_D3D12_CREATE_DEVICE>(GetProcAddress(d3d12,"D3D12CreateDevice")):nullptr;
    auto dxgi=factory();
    if(!create || !dxgi) return false;
    ComPtr<ID3D12Device> device;
    if(FAILED(create(nullptr,D3D_FEATURE_LEVEL_11_0,IID_PPV_ARGS(&device)))) return false;
    D3D12_COMMAND_QUEUE_DESC commands{};
    commands.Type=D3D12_COMMAND_LIST_TYPE_DIRECT;
    ComPtr<ID3D12CommandQueue> queue;
    if(FAILED(device->CreateCommandQueue(&commands,IID_PPV_ARGS(&queue)))) return false;
    const auto desc=scratchDesc();
    ComPtr<IDXGISwapChain1> chain;
    return SUCCEEDED(dxgi->CreateSwapChainForHwnd(queue.Get(),window,&desc,nullptr,nullptr,&chain)) && patch(chain.Get());
}

inline DWORD run(HWND window) noexcept {
    DWORD owner=0;
    if(!window || !IsWindow(window) || GetAncestor(window,GA_ROOT)!=window
        || !GetWindowThreadProcessId(window,&owner) || owner!=GetCurrentProcessId()) return BadWindow;
    // Created by FrameAtTime.exe just before loading us, for this process only.
    wchar_t name[64];
    swprintf_s(name,L"Local\\FrameAtTime_Grant_%lu",GetCurrentProcessId());
    const HANDLE grant=OpenEventW(SYNCHRONIZE,FALSE,name);
    if(!grant) return NoGrant;
    CloseHandle(grant);
    if(shield::protectedProcess()) return Protected;
    const bool has11=GetModuleHandleW(L"d3d11.dll"), has12=GetModuleHandleW(L"d3d12.dll");
    if(!GetModuleHandleW(L"dxgi.dll") || (!has11 && !has12)) return NoGraphics;

    static SRWLOCK setup=SRWLOCK_INIT;
    AcquireSRWLockExclusive(&setup);
    DWORD result=Ok;
    if(!tableCount.load()) {
        // Once hooked, the module must outlive every game thread that can enter it.
        HMODULE self=nullptr;
        GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
            reinterpret_cast<LPCWSTR>(&run),&self);
        Scratch scratch;
        bool hooked=false;
        if(scratch.window) {
            if(has11) hooked|=hook11(scratch.window);
            if(has12) hooked|=hook12(scratch.window);
        }
        if(!hooked) result=HookFailed;
    }
    if(result==Ok) {
        AcquireSRWLockExclusive(&lock);
        bool known=false;
        for(int i=0;i<windowCount;++i) known|=windows[i]==window;
        if(!known) {
            if(windowCount==static_cast<int>(std::size(windows))) result=Full;
            else windows[windowCount++]=window;
        }
        ReleaseSRWLockExclusive(&lock);
        generation.fetch_add(1,std::memory_order_release);
    }
    ReleaseSRWLockExclusive(&setup);
    return result;
}
}
