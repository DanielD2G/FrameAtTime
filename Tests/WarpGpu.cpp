#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <winrt/base.h>
#include <cstdio>
#include "../Native/FramePacer.hpp"
#include "../Native/WindowWarp.hpp"

// Use an XY coordinate image to check the actual shader against analytic
// projections. This path never registers for desktop input or starts capture.
int main() {
    using namespace winrt;
    using namespace frame_at_time;
    com_ptr<ID3D11Device> gpu;
    com_ptr<ID3D11DeviceContext> ctx;
    check_hresult(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,nullptr,0,D3D11_SDK_VERSION,
                                    gpu.put(),nullptr,ctx.put()));
    constexpr int n=128;
    uint32_t pixels[n][n];
    for(int y=0;y<n;y++) for(int x=0;x<n;x++) pixels[y][x]=0xff000000u+2*x+512*y;
    D3D11_TEXTURE2D_DESC desc{};
    desc.Width=desc.Height=n;
    desc.MipLevels=desc.ArraySize=desc.SampleDesc.Count=1;
    desc.Format=DXGI_FORMAT_B8G8R8A8_UNORM;
    desc.BindFlags=D3D11_BIND_SHADER_RESOURCE;
    D3D11_SUBRESOURCE_DATA init{pixels,sizeof pixels[0],0};
    com_ptr<ID3D11Texture2D> input,output,readback;
    check_hresult(gpu->CreateTexture2D(&desc,&init,input.put()));
    desc.BindFlags=D3D11_BIND_RENDER_TARGET;
    check_hresult(gpu->CreateTexture2D(&desc,nullptr,output.put()));
    desc.Usage=D3D11_USAGE_STAGING;
    desc.BindFlags=0;
    desc.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
    check_hresult(gpu->CreateTexture2D(&desc,nullptr,readback.put()));
    WindowWarp warp;
    warp.setup(nullptr,nullptr,gpu.get(),ctx.get(),input.get(),output.get(),90,12000,0);
    int checked=0;
    for(int direction:{0,1,-1}) {
        RecentMotion motion;
        motion.add(123,50*direction,40*direction);
        auto r=motion.estimate(120,125,.0005f,1,1);
        warp.project(ctx.get(),r);
        ctx->CopyResource(readback.get(),output.get());
        D3D11_MAPPED_SUBRESOURCE data{};
        check_hresult(ctx->Map(readback.get(),0,D3D11_MAP_READ,0,&data));
        for(int y:{0,64,127}) for(int x:{0,64,127}) {
            auto p=static_cast<uint8_t*>(data.pData)+y*data.RowPitch+4*x;
            double a=((x+.5)/64-1)*.92,b=(1-(y+.5)/64)*.92;
            double z=std::cos(r.pitch)+b*std::sin(r.pitch);
            double invZ=1/(std::cos(r.yaw)*z-std::sin(r.yaw)*a);
            double u=127+128*(a*std::cos(r.yaw)+z*std::sin(r.yaw))*invZ;
            double v=127-128*(b*std::cos(r.pitch)-std::sin(r.pitch))*invZ;
            if(std::abs(p[0]-u)>1 || std::abs(p[1]-v)>1 || p[3]!=255) return 1;
            checked++;
        }
        ctx->Unmap(readback.get(),0);
    }
    std::printf("Window warp: %d D3D11 pixel checks passed.\n",checked);
}
