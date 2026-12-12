#pragma once
#include <d3dcompiler.h>
#include <algorithm>
#pragma comment(lib,"d3dcompiler.lib")

// A two-pass experiment in the probe's own D3D11 context. Lens and camera
// position stay fixed. The source image covers a wider frustum than the output.
class LateWarp {
    ComPtr<ID3D11VertexShader> vertex;
    ComPtr<ID3D11PixelShader> scene, resolve;
    ComPtr<ID3D11RenderTargetView> source;
    ComPtr<ID3D11ShaderResourceView> texture;
    ComPtr<ID3D11Buffer> params;
    ComPtr<ID3D11SamplerState> sampler;
    struct Params { float original, latest, aspect, width, pitch, latePitch, pad[2]; } pose{};
    float height{};
    HWND window{};
    static constexpr char shaders[] = R"(
        cbuffer Camera : register(b0) { float original, latest, aspect, width, pitch, latePitch; }
        Texture2D frame : register(t0);
        SamplerState interp : register(s0);
        struct V { float4 position:SV_Position; float2 uv:TEXCOORD0; };
        V vs(uint id:SV_VertexID) {
            V o;
            o.uv=float2((id<<1)&2,id&2);
            o.position=float4(o.uv*float2(2,-2)+float2(-1,1),0,1);
            return o;
        }
        float3 rotateY(float3 r,float a) {
            float s,c;
            sincos(a,s,c);
            return float3(c*r.x+s*r.z,r.y,c*r.z-s*r.x);
        }
        float3 rotateX(float3 r,float a) {
            float s,c;
            sincos(a,s,c);
            return float3(r.x,c*r.y-s*r.z,s*r.y+c*r.z);
        }
        static const float overscan=1.3;
        float4 draw(V p):SV_Target {
            float3 ray=rotateY(rotateX(float3((p.uv-.5)*float2(aspect,-1)*overscan,1),pitch),original);
            float2 wall=ray.xy/ray.z;
            float2 q=abs(frac(wall*8+.5)-.5);
            float gridLine=1-smoothstep(.003,.014,min(q.x,q.y));
            float3 col=lerp(float3(.035,.07,.115),float3(.12,.22,.30),gridLine);
            float d=length(wall);
            col+=float3(.05,.78,.57)*(1-smoothstep(.003,.006,abs(d-.165)));
            col+=float3(.04,.65,.55)*exp(-55*abs(d-.165));
            col+=float3(1,.7,.26)*(1-smoothstep(.023,.027,d));
            col+=float3(.17,.45,.9)*(1-smoothstep(.005,.011,abs(abs(wall.x)-.44)));
            return float4(col,1);
        }
        float4 warp(V p):SV_Target {
            // Map destination rays back into the render-time camera. Left is the
            // uncorrected view, right the late view. Draw the reticle *after* this pass.
            bool right=p.uv.x>=.5;
            float2 uv=float2(frac(p.uv.x*2),p.uv.y);
            float2 lens=float2(aspect,-1);
            float3 ray=float3((uv-.5)*lens,1);
            if(right) ray=rotateX(rotateY(rotateX(ray,latePitch),latest-original),-pitch);
            float2 projected=.5+ray.xy/(ray.z*lens*overscan);
            float3 col=frame.Sample(interp,projected).rgb;
            float2 delta=abs(uv-.5)*float2(width*.5,width*.5/aspect);
            if (min(delta.x,delta.y)<1 && max(delta.x,delta.y)<10) col=1;
            if (abs(p.uv.x-.5)*width<1) col=.42;
            if (p.position.y<4) col=right ? float3(0,.8,.6) : float3(.6,.6,.6);
            return float4(col,1);
        }
    )";
    static ComPtr<ID3DBlob> compile(const char* entry,const char* model) {
        ComPtr<ID3DBlob> code, errors;
        const auto result = D3DCompile(shaders, sizeof(shaders)-1, nullptr, nullptr, nullptr,
            entry, model, D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &code, &errors);
        if (FAILED(result) && errors) std::fputs(static_cast<char*>(errors->GetBufferPointer()),stderr);
        check(result);
        return code;
    }
    void angles(double seconds,float& yaw,float& pitch) const {
        POINT pos{};
        RECT r{};
        if (GetCursorPos(&pos) && ScreenToClient(window,&pos) && GetClientRect(window,&r) && PtInRect(&r,pos)) {
            yaw=(static_cast<float>(pos.x)/pose.width - .5f)*.76f;
            pitch=(static_cast<float>(pos.y)/height - .5f)*.48f;
        } else {
            yaw=static_cast<float>(.34 * std::sin(seconds*3.8));
            pitch=static_cast<float>(.16 * std::sin(seconds*2.2));
        }
    }
    void draw(ID3D11DeviceContext* ctx, ID3D11RenderTargetView* dst, ID3D11PixelShader* ps, float w,float h) {
        D3D11_VIEWPORT viewport{0,0,w,h,0,1};
        ctx->RSSetViewports(1,&viewport);
        ctx->OMSetRenderTargets(1,&dst,nullptr);
        ctx->UpdateSubresource(params.Get(),0,nullptr,&pose,0,0);
        ctx->PSSetShader(ps,nullptr,0);
        ctx->Draw(3,0);
    }
public:
    void setup(ID3D11Device* device,ID3D11DeviceContext* ctx, HWND hwnd,ID3D11Texture2D* back) {
        window=hwnd;
        D3D11_TEXTURE2D_DESC desc;
        back->GetDesc(&desc);
        height=static_cast<float>(desc.Height);
        pose.width=static_cast<float>(desc.Width);
        pose.aspect=pose.width*.5f/height;
        desc.Width=desc.Width*3/4;
        desc.Height=desc.Height*3/2;
        desc.BindFlags=D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        desc.MiscFlags=0;
        ComPtr<ID3D11Texture2D> surface;
        check(device->CreateTexture2D(&desc,nullptr,&surface));
        check(device->CreateRenderTargetView(surface.Get(),nullptr,&source));
        check(device->CreateShaderResourceView(surface.Get(),nullptr,&texture));
        auto vs=compile("vs","vs_5_0"), ps=compile("draw","ps_5_0"), warp=compile("warp","ps_5_0");
        check(device->CreateVertexShader(vs->GetBufferPointer(),vs->GetBufferSize(),nullptr,&vertex));
        check(device->CreatePixelShader(ps->GetBufferPointer(),ps->GetBufferSize(),nullptr,&scene));
        check(device->CreatePixelShader(warp->GetBufferPointer(),warp->GetBufferSize(),nullptr,&resolve));
        D3D11_BUFFER_DESC buffer{};
        buffer.ByteWidth=sizeof(Params);
        buffer.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
        check(device->CreateBuffer(&buffer,nullptr,&params));
        D3D11_SAMPLER_DESC sd{};
        sd.Filter=D3D11_FILTER_MIN_MAG_MIP_LINEAR;
        sd.AddressU=sd.AddressV=sd.AddressW=D3D11_TEXTURE_ADDRESS_CLAMP;
        sd.ComparisonFunc=D3D11_COMPARISON_NEVER;
        check(device->CreateSamplerState(&sd,&sampler));
        ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ctx->VSSetShader(vertex.Get(),nullptr,0);
        ctx->PSSetSamplers(0,1,sampler.GetAddressOf());
        ctx->PSSetConstantBuffers(0,1,params.GetAddressOf());
    }
    void render(ID3D11DeviceContext* ctx,double time) {
        angles(time,pose.original,pose.pitch);
        draw(ctx,source.Get(),scene.Get(),std::floor(pose.width*.75f),std::floor(height*1.5f));
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
        ctx->Flush();
    }
    float present(ID3D11DeviceContext* ctx,ID3D11RenderTargetView* dst,double time) {
        // Limit correction to the guard band. No stretched borders or invented pixels.
        float yaw,pitch;
        angles(time,yaw,pitch);
        const float dx=yaw-pose.original,dy=pitch-pose.pitch;
        const float scale=.065f/std::max(.065f,std::hypot(dx,dy));
        pose.latest=pose.original+dx*scale;
        pose.latePitch=pose.pitch+dy*scale;
        ctx->PSSetShaderResources(0,1,texture.GetAddressOf());
        draw(ctx,dst,resolve.Get(),pose.width,height);
        ID3D11ShaderResourceView* unbind=nullptr;
        ctx->PSSetShaderResources(0,1,&unbind);
        return std::hypot(dx,dy)*scale;
    }
};
