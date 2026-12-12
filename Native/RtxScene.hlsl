// Static canyon and elevated guideway. All visible features are in world space,
// including the sky at the far plane. Motion vectors exclude temporal jitter.
cbuffer Scene : register(b0) {
    row_major float4x4 clipToWorld;
    row_major float4x4 worldToOldClip;
    float4 eye;
    float2 size;
    float2 jitter;
};
RWTexture2D<float4> color : register(u0);
RWTexture2D<float> depth : register(u1);
RWTexture2D<float2> motion : register(u2);

float stripe(float x, float w, float aa) {
    return 1-smoothstep(w,w+aa,abs(x));
}
[numthreads(8,8,1)]
void scene(uint3 id:SV_DispatchThreadID) {
    if (any(float2(id.xy)>=size)) return;
    float2 uv=(id.xy+.5+jitter)/size;
    float4 farPoint=mul(float4(uv*float2(2,-2)+float2(-1,1),1,1),clipToWorld);
    float3 ray=(farPoint.xyz/farPoint.w-eye.xyz)/200;
    float3 view=normalize(ray);
    float horizon=saturate(view.y*2.2);
    float3 sky=lerp(float3(.88,.36,.32),float3(.028,.033,.13),pow(horizon,.5));
    float sun=distance(view.xy,float2(-.14,.17));
    sky+=float3(.36,.23,.07)*exp(-8*sun);
    if (sun<.107 && (view.y>.145 || frac(view.y*82)>.17)) sky=float3(1,.79,.38);
    float3 col=sky;
    float distanceZ=200;
    if (ray.y<-.00001) {
        float t=-eye.y/ray.y;
        if(t<distanceZ) {
            distanceZ=t;
            float3 p=eye.xyz+t*ray;
            float x=abs(p.x);
            float aa=.002*t;
            float2 grid=abs(frac(p.xz*float2(.5,.25)+.5)-.5);
            float marks=max(stripe(grid.x,.004,.17*aa),stripe(grid.y,.006,aa));
            col=float3(.038,.054,.12)+marks*float3(.05,.12,.16);
            col+=float3(.03,.94,.72)*(stripe(x-4,.046,aa)+.38*exp(-4*abs(x-4)));
            col+=float3(1,.64,.26)*stripe(x-1.4,.025,aa)*step(.56,frac(p.z/6));
            col+=float3(.09,.2,.23)*exp(-.4*abs(x-4));
        }
    }
    // Alternating fins along the track.
    float first=floor(eye.z/5)*5+5;
    [loop] for(int i=0;i<32;i++) {
        float z=first+i*5;
        float t=(z-eye.z)/ray.z;
        if (t>=distanceZ) break;
        float3 p=eye.xyz+ray*t;
        float x=abs(p.x)-5;
        float h=3.2+2.7*sin(.12*z+sign(p.x))+1.8*cos(.31*z);
        if(x>0 && p.y>=0 && p.y<h+x*.36) {
            bool light=x<.09 || h+x*.36-p.y<.08;
            col=light ? lerp(float3(.02,.97,.8),float3(.92,.28,.31),step(0,p.x)) :
                float3(.05,.056,.14)+float3(.16,.1,.14)*exp(-.4*x);
            distanceZ=t;
            break;
        }
    }
    if(distanceZ<200) col=lerp(col,float3(.98,.5,.43),smoothstep(12,160,distanceZ));
    float4 old=mul(float4(eye.xyz+distanceZ*ray,1),worldToOldClip);
    motion[id.xy]=old.xy/old.w*float2(.5,-.5)+.5-uv;
    depth[id.xy]=saturate((200.0-20.0/distanceZ)/199.9);
    color[id.xy]=float4(saturate(col),1);
}
