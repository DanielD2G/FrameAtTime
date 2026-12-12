#pragma once
#include "Rotation.hpp"
#include <d3dcompiler.h>
#pragma comment(lib,"d3dcompiler.lib")

// Only for the opt-in capture window. No keyboard events, mouse buttons,
// absolute positions or input logs. Relative motion expires after 100 ms.
class WindowWarp {
    winrt::com_ptr<ID3D11VertexShader> vs;
    winrt::com_ptr<ID3D11PixelShader> ps;
    winrt::com_ptr<ID3D11RenderTargetView> dst;
    winrt::com_ptr<ID3D11ShaderResourceView> src;
    winrt::com_ptr<ID3D11SamplerState> sampler;
    winrt::com_ptr<ID3D11Buffer> params;
    frame_at_time::RecentMotion history;
    HWND game{},sink{};
    bool listening=false;
    bool cursorMode=false,hadCursor=false;
    POINT lastPoint{};
    float scale{},tanX{},aspect{};
    std::int64_t delay{};
    static constexpr char code[]=R"(
        cbuffer Params : register(b0) { float2 angle; float2 lens; }
        Texture2D picture : register(t0);
        SamplerState filtering : register(s0);
        struct V { float4 position:SV_Position; float2 uv:TEXCOORD0; };
        V vertex(uint id:SV_VertexID) {
            V o;
            o.uv=float2((id<<1)&2,id&2);
            o.position=float4(o.uv*float2(2,-2)+float2(-1,1),0,1);
            return o;
        }
        float4 pixel(V v):SV_Target {
            float2 axes=lens*float2(2,-2);
            float2 xy=(v.uv-.5)*axes*.92;
            float2 s,c;
            sincos(angle,s,c);
            float z=c.y+s.y*xy.y;
            float3 ray=float3(c.x*xy.x+s.x*z,c.y*xy.y-s.y,c.x*z-s.x*xy.x);
            return picture.SampleLevel(filtering,.5+ray.xy/(axes*ray.z),0);
        }
    )";
    static winrt::com_ptr<ID3DBlob> compile(const char* entry,const char* target) {
        winrt::com_ptr<ID3DBlob> blob;
        winrt::check_hresult(D3DCompile(code,sizeof(code)-1,nullptr,nullptr,nullptr,entry,target,
            D3DCOMPILE_OPTIMIZATION_LEVEL3,0,blob.put(),nullptr));
        return blob;
    }
    void listen(bool enable) {
        if(enable==listening) return;
        history.clear();
        RAWINPUTDEVICE mouse{1,2,enable?DWORD(RIDEV_INPUTSINK):DWORD(RIDEV_REMOVE),enable?sink:nullptr};
        winrt::check_bool(RegisterRawInputDevices(&mouse,1,sizeof mouse));
        listening=enable;
    }
public:
    void setup(HWND window,HWND target,ID3D11Device* device,ID3D11DeviceContext* ctx,
               ID3D11Texture2D* input,ID3D11Texture2D* output,int fov,int counts,int latencyMs,bool cursor=false) {
        game=window; sink=target; cursorMode=cursor;
        D3D11_TEXTURE2D_DESC desc{};
        output->GetDesc(&desc);
        const auto w=float(desc.Width),h=float(desc.Height);
        aspect=w/h;
        tanX=std::tan(float(fov)*.00872664626f);
        scale=6.283185307f/float(counts);
        delay=latencyMs*10000LL;
        auto vertex=compile("vertex","vs_5_0"),pixel=compile("pixel","ps_5_0");
        winrt::check_hresult(device->CreateVertexShader(vertex->GetBufferPointer(),vertex->GetBufferSize(),nullptr,vs.put()));
        winrt::check_hresult(device->CreatePixelShader(pixel->GetBufferPointer(),pixel->GetBufferSize(),nullptr,ps.put()));
        winrt::check_hresult(device->CreateRenderTargetView(output,nullptr,dst.put()));
        winrt::check_hresult(device->CreateShaderResourceView(input,nullptr,src.put()));
        D3D11_BUFFER_DESC b{};
        b.ByteWidth=sizeof(frame_at_time::Rotation);
        b.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
        winrt::check_hresult(device->CreateBuffer(&b,nullptr,params.put()));
        D3D11_SAMPLER_DESC s{};
        s.Filter=D3D11_FILTER_MIN_MAG_MIP_LINEAR;
        s.AddressU=s.AddressV=s.AddressW=D3D11_TEXTURE_ADDRESS_CLAMP;
        s.ComparisonFunc=D3D11_COMPARISON_NEVER;
        winrt::check_hresult(device->CreateSamplerState(&s,sampler.put()));
        D3D11_VIEWPORT viewport{0,0,w,h,0,1};
        ctx->RSSetViewports(1,&viewport);
        ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ctx->VSSetShader(vs.get(),nullptr,0);
        ctx->PSSetShader(ps.get(),nullptr,0);
        auto* state=sampler.get();
        ctx->PSSetSamplers(0,1,&state);
        auto* block=params.get();
        ctx->PSSetConstantBuffers(0,1,&block);
    }
    void poll() {
        if(cursorMode) {
            POINT point{};
            RECT bounds{};
            if(!game || GetForegroundWindow()!=game || IsIconic(game) || !GetCursorPos(&point) ||
                !ScreenToClient(game,&point) || !GetClientRect(game,&bounds) || !PtInRect(&bounds,point)) {
                hadCursor=false;
                history.clear();
                return;
            }
            if(hadCursor && (lastPoint.x!=point.x || lastPoint.y!=point.y)) {
                auto t=frame_at_time::now(),hz=frame_at_time::frequency();
                history.add((t/hz)*10000000+(t%hz)*10000000/hz,point.x-lastPoint.x,point.y-lastPoint.y);
            }
            hadCursor=true;
            lastPoint=point;
            return;
        }
        listen(game && GetForegroundWindow()==game && !IsIconic(game));
        MSG msg{};
        while(PeekMessageW(&msg,sink,WM_INPUT,WM_INPUT,PM_REMOVE)) {
            if(listening && GetForegroundWindow()==game) {
                RAWINPUT raw{};
                UINT bytes=sizeof raw;
                UINT received=GetRawInputData(reinterpret_cast<HRAWINPUT>(msg.lParam),RID_INPUT,&raw,&bytes,
                    sizeof(RAWINPUTHEADER));
                if(received!=UINT(-1) && received>=sizeof(RAWINPUTHEADER)+sizeof(RAWMOUSE) &&
                    raw.header.dwType==RIM_TYPEMOUSE &&
                    !(raw.data.mouse.usFlags&MOUSE_MOVE_ABSOLUTE)) {
                    const DWORD age=GetTickCount()-msg.time;
                    auto t=frame_at_time::now(),hz=frame_at_time::frequency();
                    if(age<=100) history.add((t/hz)*10000000+(t%hz)*10000000/hz-age*10000LL,
                        raw.data.mouse.lLastX,raw.data.mouse.lLastY);
                }
            }
            DispatchMessageW(&msg);
        }
    }
    bool draw(ID3D11DeviceContext* ctx,std::int64_t timestamp) {
        poll();
        auto t=frame_at_time::now(),hz=frame_at_time::frequency();
        auto r=history.estimate(timestamp-delay,(t/hz)*10000000+(t%hz)*10000000/hz,scale,tanX,aspect);
        project(ctx,r);
        return r.yaw!=0 || r.pitch!=0;
    }
    void project(ID3D11DeviceContext* ctx,const frame_at_time::Rotation& r) {
        ctx->UpdateSubresource(params.get(),0,nullptr,&r,0,0);
        auto* out=dst.get();
        ctx->OMSetRenderTargets(1,&out,nullptr);
        auto* in=src.get();
        ctx->PSSetShaderResources(0,1,&in);
        ctx->Draw(3,0);
        in=nullptr;
        ctx->PSSetShaderResources(0,1,&in);
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
    }
    ~WindowWarp() {
        if(listening) {
            RAWINPUTDEVICE off{1,2,RIDEV_REMOVE,nullptr};
            RegisterRawInputDevices(&off,1,sizeof off);
        }
    }
};
