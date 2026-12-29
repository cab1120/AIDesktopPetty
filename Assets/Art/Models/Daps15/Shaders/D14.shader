Shader "Daps15/InkCotton"
{
 Properties {
  _MainTex("Base",2D)="white" {}
  [NoScaleOffset] _FaceShadowMap("D15 Face SDF",2D)="white" {}
  [HideInInspector] _StationHeadForwardWS("Head forward",Vector)=(0,0,1,0)
  [HideInInspector] _StationHeadUpWS("Head up",Vector)=(0,1,0,0)
  _Mark("Detail",2D)="black" {}
  _Veil("Cloth or skin mask",2D)="white" {}
  [ToggleUI] _Art("Atelier shading",Float)=1
  _Occlusion("Local depth",Range(0,1.5))=1
  _Rim("Grazing light",Range(0,1.6))=1
  _Fiber("Surface detail",Range(0,1.6))=1
  [HideInInspector] _Finish("Material family",Float)=0
  [NoScaleOffset] _Fringe("Fringe contact",2D)="black" {}
  _Ink("Contour",Range(0,1.8))=1
  _Look("Surface",Float)=0
  _Spec("Sheen",Float)=0.04
  _Threshold("Cutout",Range(0,1))=0
  _TwoTone("Warm shadow",Color)=(0.8,0.755,0.83,1)
 }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
  Cull Off ZWrite On
  HLSLINCLUDE

   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   struct In {float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float2 p:TEXCOORD1;float4 tangent:TANGENT;float3 rest:TEXCOORD2;float4 occ:COLOR;float4 hair:TEXCOORD3;};
   struct Interp {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 n:TEXCOORD1; float3 wp:TEXCOORD2;float2 p:TEXCOORD3;float4 tang:TEXCOORD4;float3 rest:TEXCOORD5;half3 occ:TEXCOORD6;float4 hair:TEXCOORD7;};
   sampler2D _Fringe,_FaceShadowMap, _MainTex, _Mark, _Veil;
   CBUFFER_START(UnityPerMaterial)
   half4 _TwoTone;
   float4 _StationHeadForwardWS, _StationHeadUpWS;
   float _Look,_Spec,_Threshold,_Ink,_Finish,_Art,_Occlusion,_Rim,_Fiber;
   CBUFFER_END
   Interp vert(In a) {
    Interp o;
    o.pos=TransformObjectToHClip(a.vertex.xyz);o.wp=mul(unity_ObjectToWorld,a.vertex).xyz;
    o.n=TransformObjectToWorldNormal(a.normal);o.uv=a.uv;o.p=(a.p-.5)*512;
    o.tang=float4(TransformObjectToWorldDir(a.tangent.xyz),a.tangent.w*GetOddNegativeScale());
    o.hair=a.hair;o.rest=a.rest;o.occ=a.occ.rgb;return o;
   }
   float sq(float x) {return x*x;}
   float sat(float x,float a,float b) {return saturate((x-a)/(b-a));}
   float slow(float a,float b,float k){return min(a,b)-.25/k*sq(max(0,k-abs(a-b)));}
   float fast(float a,float b,float k){return -slow(-a,-b,k);}
   float lash(float2 pt,float a,float b,float3 top,float3 bottom) {
    float t=sat(pt.x,a,b);float3 p=float3(1,t,t*t);
    return min(min(pt.x-a,b-pt.x),min(dot(top,p)-pt.y,pt.y-dot(bottom,p)));
   }
   float lid(float u,float z) {
    float t=sat(u,22.7,69);
    float top=3.55+t*(35.8-26.9*t)+.72*smoothstep(0,.12,t);
    float bottom=3.55+t*(16.7-11.85*t)-3.95*sq(sat(u,54,68));
    float outer=68.18+z*(.62-.023*z);
    float inside=63.1+z*(.4-.041*z)-1.25*sq(sat(z,3,8));
    float wing=min(z+6.65,min(u-inside,z+6.16+.63*(61.4-u)));
    float mainLine=min(u-22.7,slow(slow(top-z,outer-u,5),fast(z-bottom,wing,3.35),.68));
    float2 pt=float2(u,z);
    float flare=lash(pt,59,78.25,float3(14.55,.58,-1.1),float3(7.65,1.43,4.95));
    float a=lash(pt,59.2,69.3,float3(14.8,1.3,1.95),float3(11.5,-4.55,11.1));
    float b=lash(pt,49.3,56.9,float3(15.4,.5,2.25),float3(12.2,-2.3,8.25));
    float c=lash(pt,22.75,43.8,float3(6.03,16.27,-7.95),float3(6.03,11.8,-6.05));
    return fast(fast(fast(fast(mainLine,flare,3.05),a,1),b,.86),c,.58);
   }
   float3 displayColor(float3 col) {
    #ifndef UNITY_COLORSPACE_GAMMA
    col=SRGBToLinear(col);
    #endif
    return col;
   }
   half4 eye(float2 pt,half4 raw) {
    float u=abs(pt.x),z=pt.y;
    float x=u-39.8,y=z-1;
    float r=sq(x/11.65)+sq(y/12.25);
    if(_Look==6){
     clip(1-r);
     float3 g=lerp(float3(20,56,60),float3(97,199,182),sat(y,8,-11));
     g=lerp(float3(23,36,51),g,sat(y,8,2.9));
     g=lerp(g,float3(145,228,204),sat(y,-3,-11)*sat(r,.15,.78));
     g=lerp(g,float3(143,228,206),sat(y,-3,-10)*sat(r,.38,.6));
     float ang=atan2(y,x+1e-6);
     g=lerp(g,float3(61,153,143),.22*sat(y,1,-8)*sat(r,.13,.34)*sat(sin(ang*26+sin(ang*11)*1.7),-.3,.95));
     g=lerp(g,float3(25,55,56),sat(r,.64,1));
     g=lerp(g,float3(231,255,245),.15*sat(sq((abs(x)-6.7)/1.55)+sq((y+6)/2.4),1.08,.91));
     g=lerp(g,float3(16,35,45),sat(sq(x/2.88)+sq((y-1)/5.87),1.08,.91));
     if(_Art>.5){
      float caustic=exp2(-80*sq(r-.54))*smoothstep(.2,8.,-y);
      g+=float3(39,41,18)*caustic;
      float ray=smoothstep(.45,.78,sin(ang*25+sin(ang*8)*1.7));
      g+=float3(32,34,17)*ray*(1-smoothstep(.09,.26,abs(r-.45)))*sat(y,.1,-5);
      g+=float3(20,30,17)*exp2(-120*sq(r-.41))*sat(y,-3,-7)*(.5+.5*sin(ang*8+1.3));
      g=lerp(g,float3(24,21,49),.4*smoothstep(0.,8.,y));
     }
     return half4(displayColor(saturate(g/255.)),1);
    }
    if(_Look==7){
     float d=x*sign(pt.x);
     clip(1-min(sq((d+6.25)/1.65)+sq((y-4.75)/2.05),sq((d-6.1)/.99)+sq((y+5.6)/1.05)));
     return half4(displayColor(float3(1,.992,.965)),1);
    }
    if(_Look==8)return half4(displayColor(lerp(float3(255,250,246),float3(189,185,206),sat(z,-6,10))/255.),1);
    if(_Look==9){
     float a=sat(raw.a,.2,.95)*sat(z,11.1,14.7);
     clip(max(lid(u,z),a-.46));
     return half4(displayColor(float3(36,24,34)/255.),1);
    }
    if(_Look==10)clip(-1);
    clip(raw.a-.48);return half4(displayColor(float3(41,32,57)/255.),1);
   }
   // Station face-lighting convention, with a new two-sided UV0 atlas baked on D14Face.
   float faceSDF(float4 gate, float3 L,float3 n){
    float3 f=normalize(_StationHeadForwardWS.xyz);
    float3 up=normalize(_StationHeadUpWS.xyz);
    float2 ray=float2(dot(L,normalize(cross(up,f))),dot(L,f));
    float az=atan2(abs(ray.x),ray.y+.001)*.318309886*smoothstep(.015,.18,length(ray));
    float onset=lerp(gate.g,gate.r,smoothstep(-.12,.12,ray.x));
    float d=az+.038-onset;
    float k=max(.036,fwidth(d)*.65);
    float shadow=max(smoothstep(-k,k,d),.78*smoothstep(.8,1.,az));
    float form=gate.b*(.48+.11*dot(up,L));
    float nose=gate.a*(.48+.28*dot(L,up));
    return saturate(max(nose,lerp(form,1.,shadow*.87)));
   }
   #include "Atelier.hlsl"
     half4 surfacePaint(Interp i):SV_Target {
    half4 c=tex2D(_MainTex,i.uv);
    if(_Look>=6)return eye(i.p,c);
    if(_Threshold>0)clip(c.a-_Threshold);
    if(_Look==3)return half4(c.rgb,1);
    half4 m=tex2D(_Mark,i.uv);
    half3 mask=tex2D(_Veil,i.uv).rgb;
    if(_Look==1||_Look==2) {
     if(_Look==2)c.rgb*=mask;
     c.rgb=lerp(c.rgb,m.rgb,m.a);
    }
    float3 v=normalize(_WorldSpaceCameraPos-i.wp);
    float3 n=normalize(i.n); if(dot(n,v)<0)n=-n;
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.wp));
    float3 l=normalize(sun.direction+float3(.06,.17,.04));
    if(_Art>.5)return half4(finishArt(i,c.rgb,mask,m,sun,n,v,l),1);
    half ndl=dot(n,l);
    half3 lt=lerp(_TwoTone.rgb,half3(1.0,1.0,1.0),smoothstep(-.25,.34,ndl));
    if(_Look==1){
     float depth=faceSDF(tex2D(_FaceShadowMap,i.uv),normalize(sun.direction+float3(0,0,.00001)),n);
     lt=lerp(half3(1,1,1),half3(.96,.815,.855),depth);
    }
    half3 rgb=c.rgb*lt*lerp(half3(1,1,1),clamp(sun.color,.55,1.18),.24);
    if(_Look==5)rgb*=1+(mask.r-.5)*.55;
    if(_Look==5)rgb*=.82+.18*saturate(ndl+.08);
    float rim=pow(1-saturate(dot(v,n)),3)*saturate(ndl+.1);
    float glint=pow(saturate(dot(n,normalize(v+l))),_Look==4?26:52);
    rgb+=_Spec*(.33*rim+glint)*half3(.89,.89,1.0);
    return half4(rgb*lerp(0.88,1.0,sun.shadowAttenuation),1);
   }
ENDHLSL
  Pass {
   Name "Tinted silhouette"
   Tags { "LightMode"="SRPDefaultUnlit" }
   Cull Front ZWrite On
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex outlineVert
   #pragma fragment outlineFrag
   Interp outlineVert(In a){
    Interp o=vert(a);
    if(_Finish==0||_Art<.5||_Ink<=0){o.pos=float4(0,0,-2,1);return o;}
    float3 vn=mul((float3x3)UNITY_MATRIX_V,o.n);
    float2 dir=vn.xy/max(.1,length(vn.xy));
    float f=(_Finish==1?.84:(_Finish==3?.725:1.05));
    float scale=clamp(abs(UNITY_MATRIX_P._m11)*_ScreenParams.y/max(.01,o.pos.w)*.00037,(_Finish==3?.31:.48),1.42);
    o.pos.xy+=dir*(2*f*scale*_Ink/_ScreenParams.xy)*o.pos.w;
    float zoff=.0036*lerp(_ProjectionParams.y/max(.025,o.pos.w),abs(UNITY_MATRIX_P._m22),unity_OrthoParams.w);
    #if UNITY_REVERSED_Z
    o.pos.z-=max(.0000006,zoff);
    #else
    o.pos.z+=max(.0000006,zoff);
    #endif
    return o;
   }
   half4 outlineFrag(Interp i):SV_Target {
    float3 c=perceptual(tex2D(_MainTex,i.uv).rgb);
    float3 edge=lerp(c*float3(.28,.18,.36),float3(.107,.079,.136),.37);
    if(_Finish==1||_Finish==2)edge=(_Finish==1?float3(.72,.472,.459):float3(.60,.31,.32));
    if(_Finish==3)edge=lerp(edge,c*float3(.62,.56,.68),.58);
    if(_Finish==19||_Finish==20)edge=lerp(edge,c*.70,.57);
    return half4(displayColor(edge),1);
   }
   ENDHLSL
  }
  Pass {
   Tags { "LightMode"="UniversalForward" }
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   half4 frag(Interp i):SV_Target {return surfacePaint(i);}
   ENDHLSL
  }
  Pass {
   Name "SpringContact"
   Tags { "LightMode"="DapsSpringContact" }
   ZTest Equal ZWrite Off ColorMask RGB
   Blend SrcAlpha OneMinusSrcAlpha
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment springColor
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   half4 springColor(Interp i):SV_Target {
    half4 c=surfacePaint(i);
    // Recover contact locally at the bridge and tip, leaving eyes and cheeks unchanged.
    float2 bridge=(i.rest.xy-float2(0,1.446))/float2(.014,.024);
    float nose=(1.-smoothstep(.09,1.4,dot(bridge,bridge)))*smoothstep(.047,.072,i.rest.z);
    c.a=_Finish==1?(.90-.12*nose):(_Finish==2?.78*smoothstep(1.16,1.31,i.rest.y):(_Finish==6?.69:(_Look>=6?.93:.56)));
    return c;
   }
   ENDHLSL
  }
  Pass {
   Name "DepthOnly"
   Tags { "LightMode"="DepthOnly" }
   ColorMask 0
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment fragOnly
   half4 fragOnly(Interp i):SV_Target {
    half4 c=tex2D(_MainTex,i.uv);
    if(_Look>=6)return eye(i.p,c);
    if(_Threshold>0)clip(c.a-_Threshold);
    return 0;
   }
   ENDHLSL
  }
  Pass {
   Name "DepthNormals"
   Tags { "LightMode"="DepthNormals" }
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment fragNormal
   #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
   half4 fragNormal(Interp i):SV_Target {
    half4 c=tex2D(_MainTex,i.uv);
    if(_Look>=6)eye(i.p,c);
    else if(_Threshold>0)clip(c.a-_Threshold);
    float3 n=normalize(i.n);
    if(dot(n,GetWorldSpaceViewDir(i.wp))<0)n=-n;
    #if defined(_GBUFFER_NORMALS_OCT)
    float2 enc=PackNormalOctQuadEncode(n);
    return half4(PackFloat2To888(saturate(enc*.5+.5)),0);
    #else
    return half4(n,0);
    #endif
   }
   ENDHLSL
  }
  Pass {
   Name "ShadowCaster"
   Tags { "LightMode"="ShadowCaster" }
   ColorMask 0
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vertDepth
   #pragma fragment fragDepth
   #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
   float3 _LightDirection;
   float3 _LightPosition;
   Interp vertDepth(In a) {
    Interp v=vert(a);
    #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
    float3 l=normalize(_LightPosition-v.wp);
    #else
    float3 l=_LightDirection;
    #endif
    v.pos=TransformWorldToHClip(ApplyShadowBias(v.wp,normalize(v.n),l));
    #if UNITY_REVERSED_Z
    v.pos.z=min(v.pos.z,v.pos.w*UNITY_NEAR_CLIP_VALUE);
    #else
    v.pos.z=max(v.pos.z,v.pos.w*UNITY_NEAR_CLIP_VALUE);
    #endif
    return v;
   }
   half4 fragDepth(Interp i):SV_Target {
    half4 c=tex2D(_MainTex,i.uv);
    if(_Look>=6)return eye(i.p,c);
    if(_Threshold>0)clip(c.a-_Threshold);
    return 0;
   }
   ENDHLSL
  }
 }
 Fallback Off
}
