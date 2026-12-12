#define NOMINMAX
#include "FramePacer.hpp"
#include "RtxHost.hpp"
#include <wrl/client.h>
#include <DirectXMath.h>
#include <atomic>
#include <cmath>
#include <cstdlib>
#include <thread>
#include <string_view>
#include <algorithm>
#include "RtxScene.h"

using namespace frame_at_time;
using Microsoft::WRL::ComPtr;
using namespace DirectX;
using Marker=sl::PCLMarker;
static constexpr UINT width=1280,height=720;
static constexpr auto readState=D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE;
static constexpr auto writeState=D3D12_RESOURCE_STATE_UNORDERED_ACCESS;
static constexpr auto colorFormat=DXGI_FORMAT_R8G8B8A8_UNORM;

static void check(HRESULT hr) {
    if(FAILED(hr)) {
        char text[64];
        std::snprintf(text,sizeof text,"D3D12 0x%08X",static_cast<unsigned>(hr));
        throw std::runtime_error(text);
    }
}
static sl::float4x4 matrix(FXMMATRIX m) {
    XMFLOAT4X4 v; XMStoreFloat4x4(&v,m);
    sl::float4x4 result{};
    for(int i=0;i<4;i++) result[i]={v.m[i][0],v.m[i][1],v.m[i][2],v.m[i][3]};
    return result;
}
static float halton(unsigned i,unsigned base) {
    float sum=0,weight=1;
    for(;i;i/=base) { weight/=base; sum+=weight*(i%base); }
    return sum-.5f;
}

struct Camera {
    XMFLOAT4X4 world,old;
    XMFLOAT4 eye;
    XMFLOAT2 size,jitter;
    sl::Constants update(unsigned w,unsigned h,unsigned index,float t,XMMATRIX& previous,bool temporal) {
        constexpr float fov=1.04f,aspect=float(width)/height;
        const auto projection=XMMatrixPerspectiveFovLH(fov,aspect,.1f,200);
        const auto orientation=XMMatrixRotationRollPitchYaw(.045f,.16f*std::sin(t*.52f),0);
        eye={.82f*std::sin(t*.84f),1.52f,t*6,1};
        const auto view=XMMatrixTranslation(-eye.x,-eye.y,-eye.z)*XMMatrixTranspose(orientation);
        auto vp=view*projection;
        if(!index) previous=vp;
        auto inv=XMMatrixInverse(nullptr,vp);
        XMStoreFloat4x4(&world,inv);
        XMStoreFloat4x4(&old,previous);
        size={float(w),float(h)};
        jitter=temporal?XMFLOAT2{halton(index%32+1,2),halton(index%32+1,3)}:XMFLOAT2{};
        sl::Constants c{};
        c.cameraViewToClip=matrix(projection);
        c.clipToCameraView=matrix(XMMatrixInverse(nullptr,projection));
        c.clipToLensClip=matrix(XMMatrixIdentity());
        c.clipToPrevClip=matrix(inv*previous);
        c.prevClipToClip=matrix(XMMatrixInverse(nullptr,previous)*vp);
        c.jitterOffset={jitter.x,jitter.y}; c.mvecScale={1,1}; c.cameraPinholeOffset={0,0};
        c.cameraPos={eye.x,eye.y,eye.z};
        auto axis=matrix(orientation);
        c.cameraRight={axis[0].x,axis[0].y,axis[0].z};
        c.cameraUp={axis[1].x,axis[1].y,axis[1].z};
        c.cameraFwd={axis[2].x,axis[2].y,axis[2].z};
        c.cameraNear=.1f; c.cameraFar=200; c.cameraFOV=fov; c.cameraAspectRatio=aspect;
        c.depthInverted=sl::Boolean::eFalse; c.cameraMotionIncluded=sl::Boolean::eTrue;
        c.motionVectors3D=sl::Boolean::eFalse;
        c.reset=index?sl::Boolean::eFalse:sl::Boolean::eTrue;
        previous=vp;
        return c;
    }
};

class Renderer {
    RtxHost& host;
    HWND window{};
    ComPtr<ID3D12Device> device;
    ComPtr<ID3D12CommandQueue> queue;
    ComPtr<IDXGISwapChain3> chain;
    ComPtr<ID3D12CommandAllocator> allocator;
    ComPtr<ID3D12GraphicsCommandList> cmd;
    ComPtr<ID3D12RootSignature> root;
    ComPtr<ID3D12PipelineState> shader;
    ComPtr<ID3D12DescriptorHeap> descriptors;
    ComPtr<ID3D12Resource> input,z,motion,result;
    ComPtr<ID3D12Fence> fence;
    HANDLE done{};
    UINT64 submitted{};
    XMMATRIX previous=XMMatrixIdentity();
    UINT flags{};
    void texture(ComPtr<ID3D12Resource>& tex,UINT w,UINT h,DXGI_FORMAT fmt,int slot) {
        D3D12_HEAP_PROPERTIES heap{};
        heap.Type=D3D12_HEAP_TYPE_DEFAULT;
        D3D12_RESOURCE_DESC shape{};
        shape.Dimension=D3D12_RESOURCE_DIMENSION_TEXTURE2D;
        shape.Width=w; shape.Height=h; shape.DepthOrArraySize=1; shape.MipLevels=1;
        shape.Format=fmt; shape.SampleDesc.Count=1;
        shape.Flags=D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;
        check(device->CreateCommittedResource(&heap,D3D12_HEAP_FLAG_NONE,&shape,writeState,nullptr,IID_PPV_ARGS(&tex)));
        if(slot>=0) {
            auto handle=descriptors->GetCPUDescriptorHandleForHeapStart();
            handle.ptr+=slot*device->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
            device->CreateUnorderedAccessView(tex.Get(),nullptr,nullptr,handle);
        }
    }
    void barrier(ID3D12Resource* tex,D3D12_RESOURCE_STATES from,D3D12_RESOURCE_STATES to) {
        D3D12_RESOURCE_BARRIER b{};
        b.Type=D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
        b.Transition={tex,D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES,from,to};
        cmd->ResourceBarrier(1,&b);
    }
    void pipeline() {
        D3D12_DESCRIPTOR_RANGE range{D3D12_DESCRIPTOR_RANGE_TYPE_UAV,3,0,0,0};
        D3D12_ROOT_PARAMETER params[2]{};
        params[0].ParameterType=D3D12_ROOT_PARAMETER_TYPE_32BIT_CONSTANTS;
        params[0].Constants={0,0,sizeof(Camera)/4};
        params[1].ParameterType=D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
        params[1].DescriptorTable={1,&range};
        D3D12_ROOT_SIGNATURE_DESC binding{2,params};
        ComPtr<ID3DBlob> code;
        check(D3D12SerializeRootSignature(&binding,D3D_ROOT_SIGNATURE_VERSION_1,&code,nullptr));
        check(device->CreateRootSignature(0,code->GetBufferPointer(),code->GetBufferSize(),IID_PPV_ARGS(&root)));
        D3D12_COMPUTE_PIPELINE_STATE_DESC pso{};
        pso.pRootSignature=root.Get();
        pso.CS={g_scene,sizeof g_scene};
        check(device->CreateComputePipelineState(&pso,IID_PPV_ARGS(&shader)));
        D3D12_DESCRIPTOR_HEAP_DESC heap{D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV,3,D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE,0};
        check(device->CreateDescriptorHeap(&heap,IID_PPV_ARGS(&descriptors)));
        texture(input,host.inputW,host.inputH,colorFormat,0);
        texture(z,host.inputW,host.inputH,DXGI_FORMAT_R32_FLOAT,1);
        texture(motion,host.inputW,host.inputH,DXGI_FORMAT_R16G16_FLOAT,2);
        if(host.useSR()) texture(result,width,height,colorFormat,-1);
    }
public:
    explicit Renderer(RtxHost& h):host(h){}
    void open(bool boost) {
        ComPtr<IDXGIFactory6> factory;
        check(CreateDXGIFactory2(0,IID_PPV_ARGS(&factory)));
        ComPtr<IDXGIAdapter1> adapter;
        check(factory->EnumAdapterByGpuPreference(0,DXGI_GPU_PREFERENCE_HIGH_PERFORMANCE,IID_PPV_ARGS(&adapter)));
        DXGI_ADAPTER_DESC1 info{};
        check(adapter->GetDesc1(&info));
        host.checkAdapter(info.AdapterLuid);
        check(D3D12CreateDevice(adapter.Get(),D3D_FEATURE_LEVEL_12_0,IID_PPV_ARGS(&device)));
        verify(slSetD3DDevice(device.Get()),"Set D3D12 device");
        D3D12_COMMAND_QUEUE_DESC q{};
        check(device->CreateCommandQueue(&q,IID_PPV_ARGS(&queue)));
        check(device->CreateCommandAllocator(q.Type,IID_PPV_ARGS(&allocator)));
        check(device->CreateCommandList(0,q.Type,allocator.Get(),nullptr,IID_PPV_ARGS(&cmd)));
        check(cmd->Close());
        check(device->CreateFence(0,D3D12_FENCE_FLAG_NONE,IID_PPV_ARGS(&fence)));
        done=CreateEventW(nullptr,FALSE,FALSE,nullptr);
        if(!done) throw std::runtime_error("Fence event failed");
        RECT frame{0,0,width,height},area{};
        const DWORD style=WS_CAPTION|WS_SYSMENU|WS_CLIPCHILDREN;
        AdjustWindowRect(&frame,style,FALSE);
        SystemParametersInfoW(SPI_GETWORKAREA,0,&area,0);
        window=CreateWindowExW(0,L"STATIC",L"Frame At Time    /    RTX   ·   Starting…",style,
            std::max(area.left,area.right-frame.right-32),std::max(area.top,area.bottom-frame.bottom-64),
            frame.right-frame.left,frame.bottom-frame.top,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
        if(!window) throw std::runtime_error("Window creation failed");
        DXGI_SWAP_CHAIN_DESC1 desc{};
        desc.Width=width; desc.Height=height; desc.Format=colorFormat;
        desc.SampleDesc.Count=1; desc.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;
        desc.BufferCount=3; desc.SwapEffect=DXGI_SWAP_EFFECT_FLIP_DISCARD;
        BOOL tearing=FALSE;
        if(SUCCEEDED(factory->CheckFeatureSupport(DXGI_FEATURE_PRESENT_ALLOW_TEARING,&tearing,sizeof tearing)) && tearing) {
            desc.Flags=DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING;
            flags=DXGI_PRESENT_ALLOW_TEARING;
        }
        ComPtr<IDXGISwapChain1> swap;
        check(factory->CreateSwapChainForHwnd(queue.Get(),window,&desc,nullptr,nullptr,&swap));
        check(swap.As(&chain));
        factory->MakeWindowAssociation(window,DXGI_MWA_NO_ALT_ENTER);
        host.configure(width,height,boost);
        pipeline();
        wchar_t label[192];
        swprintf_s(label,L"Frame At Time    /    %ls    ·    %u × %u → 1280 × 720    ·    Reflex%ls    ·    %ux",
            host.quality==sl::DLSSMode::eDLAA?L"DLAA":host.useSR()?L"DLSS Quality":L"Native",
            host.inputW,host.inputH,boost?L" + Boost":L"",host.multiplier);
        SetWindowTextW(window,label);
        ShowWindow(window,SW_SHOWNORMAL);
        SetForegroundWindow(window);
    }
    void wait() {
        if(fence && fence->GetCompletedValue()<submitted) {
            check(fence->SetEventOnCompletion(submitted,done));
            if(WaitForSingleObject(done,5000)!=WAIT_OBJECT_0) throw std::runtime_error("GPU timeout");
        }
    }
    bool running() {
        MSG msg;
        while(PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)) DispatchMessageW(&msg);
        return IsWindow(window)!=FALSE;
    }
    unsigned draw(unsigned index,Tick start,Tick& stamp) {
        wait();
        host.begin();
        Camera camera{};
        const auto constants=camera.update(host.inputW,host.inputH,index,float(double(now()-start)/frequency()),previous,host.useSR());
        host.marker(Marker::eSimulationEnd);
        host.marker(Marker::eRenderSubmitStart);
        ComPtr<ID3D12Resource> back;
        check(chain->GetBuffer(chain->GetCurrentBackBufferIndex(),IID_PPV_ARGS(&back)));
        check(allocator->Reset());
        check(cmd->Reset(allocator.Get(),shader.Get()));
        if(index) {
            for(auto* tex:{input.Get(),z.Get(),motion.Get(),result.Get()})
                if(tex) barrier(tex,readState,writeState);
        }
        cmd->SetComputeRootSignature(root.Get());
        cmd->SetDescriptorHeaps(1,descriptors.GetAddressOf());
        cmd->SetComputeRoot32BitConstants(0,sizeof camera/4,&camera,0);
        cmd->SetComputeRootDescriptorTable(1,descriptors->GetGPUDescriptorHandleForHeapStart());
        cmd->Dispatch((host.inputW+7)/8,(host.inputH+7)/8,1);
        for(auto* tex:{input.Get(),z.Get(),motion.Get()}) barrier(tex,writeState,readState);
        host.reconstruct(cmd.Get(),constants,input.Get(),z.Get(),motion.Get(),result.Get());
        auto* finalColor=host.useSR()?result.Get():input.Get();
        if(host.useSR()) barrier(finalColor,writeState,readState);
        host.hudless(cmd.Get(),finalColor);
        barrier(finalColor,readState,D3D12_RESOURCE_STATE_COPY_SOURCE);
        barrier(back.Get(),D3D12_RESOURCE_STATE_PRESENT,D3D12_RESOURCE_STATE_COPY_DEST);
        cmd->CopyResource(back.Get(),finalColor);
        barrier(back.Get(),D3D12_RESOURCE_STATE_COPY_DEST,D3D12_RESOURCE_STATE_PRESENT);
        barrier(finalColor,D3D12_RESOURCE_STATE_COPY_SOURCE,readState);
        check(cmd->Close());
        ID3D12CommandList* lists[]={cmd.Get()};
        queue->ExecuteCommandLists(1,lists);
        host.marker(Marker::eRenderSubmitEnd);
        host.marker(Marker::ePresentStart);
        stamp=now();
        check(chain->Present(0,flags));
        host.marker(Marker::ePresentEnd);
        auto shown=host.presented(queue.Get());
        check(queue->Signal(fence.Get(),++submitted));
        return shown;
    }
    ~Renderer() {
        if(queue && fence && done) {
            if(SUCCEEDED(queue->Signal(fence.Get(),++submitted))) {
                try { wait(); } catch(...) {}
            }
        }
        chain.Reset();
        if(window) DestroyWindow(window);
        if(done) CloseHandle(done);
    }
};

int main(int argc,char** argv) try {
    if(argc!=5 && argc!=6) return 1;
    std::string_view profile=argv[1];
    int rate=std::atoi(argv[2]),factor=std::atoi(argv[3]),boost=std::atoi(argv[4]);
    const int seconds=argc==6?std::atoi(argv[5]):0;
    if(rate<20 || rate>1000 || factor<1 || factor>6 || boost<0 || boost>1 ||
        (argc==6 && (seconds<1 || seconds>3600)) ||
        (profile!="quality" && profile!="dlaa" && profile!="native")) return 1;
    static std::atomic<int> target;
    target=rate;
    if(!seconds) std::thread([]{
        char line[32];
        while(std::fgets(line,sizeof line,stdin)) {
            int value=std::atoi(line);
            if(!value) break;
            if(value>=20 && value<=1000) target=value;
        }
        target=0;
    }).detach();
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    RtxHost host(profile=="quality"?sl::DLSSMode::eMaxQuality:profile=="dlaa"?sl::DLSSMode::eDLAA:sl::DLSSMode::eOff,factor);
    host.initialize("3663d46e-87ee-42c0-ac67-164edf78009f");
    Renderer renderer(host);
    renderer.open(boost!=0);
    Pacer pacer;
    std::puts("fps,time_s,interval_ms,sl_presented,input_w,input_h");
    std::fflush(stdout);
    auto start=now(),last=start;
    unsigned count=0,total=0;
    const auto hz=frequency();
    while(renderer.running()) {
        const int next=target;
        if(!next || (seconds && now()-start>=seconds*hz)) break;
        bool changed=next!=rate;
        rate=next;
        pacer.wait(rate,Session::OfflineOptIn);
        Tick stamp{};
        auto presented=renderer.draw(count,start,stamp);
        total+=presented;
        if(count && !changed) {
            if(std::printf("%d,%.7f,%.7f,%u,%u,%u\n",rate,double(stamp-start)/hz,
                (stamp-last)*1000.0/hz,presented,host.inputW,host.inputH)<0 || std::fflush(stdout)) break;
        }
        ++count;
        last=stamp;
    }
    renderer.wait();
    host.release();
    std::fprintf(stderr,"Input %ux%u · Reflex · rendered %u · reported %u\n",host.inputW,host.inputH,count,total);
    if(seconds && (count<2 || (host.useFG() && total<=count))) return 5;
    return 0;
} catch(const std::exception& ex) {
    std::printf("error,%s\n",ex.what());
    std::fprintf(stderr,"%s\n",ex.what());
    return 2;
}
