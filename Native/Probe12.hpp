#pragma once

// Native DXGI swap chain backed by a Direct3D 12 command queue.
// Only used by the test scene. FrameAtTime.Pacer.dll has no graphics API dependency.
class Probe12 {
    static constexpr UINT buffers=3;
    struct Frame {
        ComPtr<ID3D12CommandAllocator> allocator;
        ComPtr<ID3D12Resource> color;
        D3D12_CPU_DESCRIPTOR_HANDLE rtv{};
        UINT64 submitted=0;
    } frames[buffers];
    ComPtr<ID3D12CommandQueue> queue;
    ComPtr<IDXGISwapChain3> swap;
    ComPtr<ID3D12GraphicsCommandList> list;
    ComPtr<ID3D12DescriptorHeap> heap;
    ComPtr<ID3D12Fence> fence;
    UINT64 serial=0;
    void wait(UINT64 completed) {
        if(completed && fence->GetCompletedValue()<completed)
            check(fence->SetEventOnCompletion(completed,nullptr));
    }
public:
    void open(HWND window,ComPtr<IDXGISwapChain1>& chain,UINT& flags,bool waitable) {
        ComPtr<IDXGIFactory5> factory;
        ComPtr<ID3D12Device> device;
        check(CreateDXGIFactory2(0,IID_PPV_ARGS(&factory)));
        check(D3D12CreateDevice(nullptr,D3D_FEATURE_LEVEL_11_0,IID_PPV_ARGS(&device)));
        D3D12_COMMAND_QUEUE_DESC commands{};
        commands.Type=D3D12_COMMAND_LIST_TYPE_DIRECT;
        check(device->CreateCommandQueue(&commands,IID_PPV_ARGS(&queue)));
        DXGI_SWAP_CHAIN_DESC1 desc{};
        desc.Format=DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.SampleDesc.Count=1;
        desc.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;
        desc.BufferCount=buffers;
        desc.SwapEffect=DXGI_SWAP_EFFECT_FLIP_DISCARD;
        BOOL tearing=FALSE;
        if(SUCCEEDED(factory->CheckFeatureSupport(DXGI_FEATURE_PRESENT_ALLOW_TEARING,&tearing,sizeof tearing)) && tearing) {
            desc.Flags=DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING;
            flags=DXGI_PRESENT_ALLOW_TEARING;
        }
        if(waitable) desc.Flags |= DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT;
        HRESULT result=factory->CreateSwapChainForHwnd(queue.Get(),window,&desc,nullptr,nullptr,&chain);
        if(FAILED(result) && waitable) {
            desc.Flags &= ~DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT;
            result=factory->CreateSwapChainForHwnd(queue.Get(),window,&desc,nullptr,nullptr,&chain);
        }
        check(result);
        check(chain.As(&swap));
        factory->MakeWindowAssociation(window,DXGI_MWA_NO_ALT_ENTER);
        D3D12_DESCRIPTOR_HEAP_DESC views{};
        views.Type=D3D12_DESCRIPTOR_HEAP_TYPE_RTV;
        views.NumDescriptors=buffers;
        check(device->CreateDescriptorHeap(&views,IID_PPV_ARGS(&heap)));
        auto handle=heap->GetCPUDescriptorHandleForHeapStart();
        for(UINT i=0;i<buffers;++i) {
            auto& frame=frames[i];
            check(device->CreateCommandAllocator(commands.Type,IID_PPV_ARGS(&frame.allocator)));
            check(swap->GetBuffer(i,IID_PPV_ARGS(&frame.color)));
            device->CreateRenderTargetView(frame.color.Get(),nullptr,handle);
            frame.rtv=handle;
            handle.ptr+=device->GetDescriptorHandleIncrementSize(views.Type);
        }
        check(device->CreateCommandList(0,commands.Type,frames[0].allocator.Get(),nullptr,IID_PPV_ARGS(&list)));
        check(list->Close());
        check(device->CreateFence(0,D3D12_FENCE_FLAG_NONE,IID_PPV_ARGS(&fence)));
    }
    void render(const float* bg,const float* grid,const float* mint,const RECT (&ticks)[11],const RECT& bar) {
        auto& frame=frames[swap->GetCurrentBackBufferIndex()];
        wait(frame.submitted);
        check(frame.allocator->Reset());
        check(list->Reset(frame.allocator.Get(),nullptr));
        D3D12_RESOURCE_BARRIER barrier{};
        barrier.Type=D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
        barrier.Transition.pResource=frame.color.Get();
        barrier.Transition.StateBefore=D3D12_RESOURCE_STATE_PRESENT;
        barrier.Transition.StateAfter=D3D12_RESOURCE_STATE_RENDER_TARGET;
        list->ResourceBarrier(1,&barrier);
        list->ClearRenderTargetView(frame.rtv,bg,0,nullptr);
        list->ClearRenderTargetView(frame.rtv,grid,11,ticks);
        list->ClearRenderTargetView(frame.rtv,mint,1,&bar);
        barrier.Transition.StateBefore=D3D12_RESOURCE_STATE_RENDER_TARGET;
        barrier.Transition.StateAfter=D3D12_RESOURCE_STATE_PRESENT;
        list->ResourceBarrier(1,&barrier);
        check(list->Close());
        ID3D12CommandList* batch[]={list.Get()};
        queue->ExecuteCommandLists(1,batch);
        frame.submitted=++serial;
        check(queue->Signal(fence.Get(),serial));
    }
    ~Probe12() { wait(serial); }
};
