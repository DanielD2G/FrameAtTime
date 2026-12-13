#pragma once
// For an opt-in D3D12 host. One viewport, direct presenting queue, SDR.
// Include before creating DXGI, link sl.interposer.lib before the graphics libraries.
#include <d3d12.h>
#include <dxgi1_6.h>
#include <sl.h>
#include <sl_dlss.h>
#include <sl_dlss_g.h>
#include <sl_reflex.h>
#include <sl_pcl.h>
#include <stdexcept>
#include <string>
#include <cstdio>

namespace frame_at_time {
inline void verify(sl::Result value,const char* operation) {
    if (value!=sl::Result::eOk)
        throw std::runtime_error(std::string(operation)+" (Streamline "+std::to_string(static_cast<int>(value))+")");
}

class RtxHost {
    sl::ViewportHandle view{0};
    sl::FrameToken* frame{};
    sl::Feature requested[4]{sl::kFeaturePCL,sl::kFeatureReflex,sl::kFeatureDLSS,sl::kFeatureDLSS_G};
    sl::ReflexOptions latency{};
    bool initialized=false;
public:
    const sl::DLSSMode quality;
    const unsigned multiplier;
    unsigned inputW{},inputH{};
    bool useSR() const { return quality!=sl::DLSSMode::eOff; }
    bool useFG() const { return multiplier>1; }
    RtxHost(sl::DLSSMode mode,unsigned factor): quality(mode),multiplier(factor) {}
    RtxHost(const RtxHost&)=delete;
    RtxHost& operator=(const RtxHost&)=delete;

    void initialize(const char* projectId) {
        sl::Preferences prefs{};
        prefs.projectId=projectId;
        prefs.engineVersion="1.0";
        prefs.renderAPI=sl::RenderAPI::eD3D12;
        prefs.flags=sl::PreferenceFlags::eUseDXGIFactoryProxy |
            sl::PreferenceFlags::eUseFrameBasedResourceTagging | sl::PreferenceFlags::eDisableCLStateTracking;
        prefs.featuresToLoad=requested;
        prefs.numFeaturesToLoad=useFG()?4:useSR()?3:2;
        prefs.showConsole=false;
        prefs.logMessageCallback=[](sl::LogType type,const char* message) {
            if (type==sl::LogType::eError) std::fprintf(stderr,"%s\n",message);
        };
        verify(slInit(prefs),"Streamline init");
        initialized=true;
    }
    void checkAdapter(LUID id) const {
        sl::AdapterInfo adapter{};
        adapter.deviceLUID=reinterpret_cast<uint8_t*>(&id);
        adapter.deviceLUIDSizeInBytes=sizeof id;
        verify(slIsFeatureSupported(sl::kFeatureReflex,adapter),"Reflex unavailable");
        verify(slIsFeatureSupported(sl::kFeaturePCL,adapter),"PCL unavailable");
        if(useSR()) verify(slIsFeatureSupported(sl::kFeatureDLSS,adapter),"DLSS unavailable");
        if(useFG()) verify(slIsFeatureSupported(sl::kFeatureDLSS_G,adapter),"Frame Generation unavailable");
    }
    void configure(unsigned w,unsigned h,int reflex) {
        sl::ReflexState state{};
        verify(slReflexGetState(state),"Reflex state");
        if (reflex>=0 && !state.lowLatencyAvailable) throw std::runtime_error("Low latency unavailable");
        sl::PCLOptions pcl{};
        pcl.idThread=GetCurrentThreadId();
        verify(slPCLSetOptions(pcl),"PCL options");
        latency.mode=reflex<0?sl::ReflexMode::eOff:reflex?sl::ReflexMode::eLowLatencyWithBoost:sl::ReflexMode::eLowLatency;
        // Keep the driver cap off. The host paces simulation, independently
        // of the number of generated frames. Reflex manages queue depth.
        latency.frameLimitUs=0;
        verify(slReflexSetOptions(latency),"Reflex options");
        inputW=w; inputH=h;
        if (useSR()) {
            sl::DLSSOptions options{};
            options.mode=quality;
            options.outputWidth=w;
            options.outputHeight=h;
            options.colorBuffersHDR=sl::Boolean::eFalse;
            options.useAutoExposure=sl::Boolean::eTrue;
            sl::DLSSOptimalSettings settings{};
            verify(slDLSSGetOptimalSettings(options,settings),"DLSS size");
            inputW=settings.optimalRenderWidth;
            inputH=settings.optimalRenderHeight;
            if(!inputW || !inputH || inputW>w || inputH>h) throw std::runtime_error("Invalid DLSS size");
            verify(slDLSSSetOptions(view,options),"DLSS options");
        }
        if (useFG()) {
            sl::DLSSGOptions opt{};
            opt.mode=sl::DLSSGMode::eOn;
            opt.numFramesToGenerate=multiplier-1;
            opt.colorWidth=w; opt.colorHeight=h;
            opt.mvecDepthWidth=inputW; opt.mvecDepthHeight=inputH;
            opt.colorBufferFormat=opt.hudLessBufferFormat=DXGI_FORMAT_R8G8B8A8_UNORM;
            opt.depthBufferFormat=DXGI_FORMAT_R32_FLOAT;
            opt.mvecBufferFormat=DXGI_FORMAT_R16G16_FLOAT;
            sl::DLSSGState support{};
            verify(slDLSSGGetState(view,support,&opt),"FG capability");
            if (support.numFramesToGenerateMax<multiplier-1 || w<support.minWidthOrHeight || h<support.minWidthOrHeight)
                throw std::runtime_error("Unsupported FG multiplier or resolution");
            verify(slDLSSGSetOptions(view,opt),"FG options");
        }
    }
    void marker(sl::PCLMarker m) { verify(slPCLSetMarker(m,*frame),"Reflex marker"); }
    void begin() {
        verify(slGetNewFrameToken(frame),"Frame token");
        if(latency.mode!=sl::ReflexMode::eOff) verify(slReflexSleep(*frame),"Reflex sleep");
        marker(sl::PCLMarker::eSimulationStart);
        marker(sl::PCLMarker::eControllerInputSample);
    }
    // The host keeps the four resources alive through Present, in the specified states.
    void reconstruct(ID3D12GraphicsCommandList* cmd,const sl::Constants& camera,
                     ID3D12Resource* color,ID3D12Resource* depth,ID3D12Resource* motion,ID3D12Resource* target) {
        if(!useFG() && !useSR()) return;
        verify(slSetConstants(camera,*frame,view),"Camera data");
        constexpr auto read=D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE;
        constexpr auto tex=sl::ResourceType::eTex2d;
        constexpr auto life=sl::ResourceLifecycle::eValidUntilPresent;
        sl::Resource z(tex,depth,read),mv(tex,motion,read),src(tex,color,read),
                     dst(tex,target,D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
        const sl::ResourceTag tags[]={{&z,sl::kBufferTypeDepth,life},{&mv,sl::kBufferTypeMotionVectors,life},
            {&src,sl::kBufferTypeScalingInputColor,life},{&dst,sl::kBufferTypeScalingOutputColor,life}};
        verify(slSetTagForFrame(*frame,view,tags,useSR()?4:2,cmd),"Tag scene");
        if (useSR()) {
            const sl::BaseStructure* inputs[]={&view};
            verify(slEvaluateFeature(sl::kFeatureDLSS,*frame,inputs,1,cmd),"DLSS evaluation");
        }
    }
    void hudless(ID3D12GraphicsCommandList* cmd, ID3D12Resource* finalColor) {
        if(!useFG()) return;
        sl::Resource color(sl::ResourceType::eTex2d,finalColor,D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
        const sl::ResourceTag tag{&color,sl::kBufferTypeHUDLessColor,sl::ResourceLifecycle::eValidUntilPresent};
        verify(slSetTagForFrame(*frame,view,&tag,1,cmd),"Tag HUD-less color");
    }
    unsigned presented(ID3D12CommandQueue* queue) {
        if(!useFG()) return 1;
        sl::DLSSGState state{};
        verify(slDLSSGGetState(view,state,nullptr),"FG counters");
        if(state.status!=sl::DLSSGStatus::eOk)
            throw std::runtime_error("FG state "+std::to_string(static_cast<unsigned>(state.status)));
        if(state.inputsProcessingCompletionFence && FAILED(queue->Wait(
            static_cast<ID3D12Fence*>(state.inputsProcessingCompletionFence),state.lastPresentInputsProcessingCompletionFenceValue)))
            throw std::runtime_error("FG fence wait failed");
        return state.numFramesActuallyPresented;
    }
    void release() {
        if(useFG()) {
            sl::DLSSGOptions off{};
            verify(slDLSSGSetOptions(view,off),"Stop FG");
            verify(slFreeResources(sl::kFeatureDLSS_G,view),"Release FG");
        }
        if(useSR()) verify(slFreeResources(sl::kFeatureDLSS,view),"Release DLSS");
    }
    ~RtxHost() { if(initialized) slShutdown(); }
};
}
