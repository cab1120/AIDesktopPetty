Shader "SakuramachiTown/Spring"
{
 Properties {
  _Finish("Town finish", Float)=0
  [MainTexture] _BaseMap("Texture",2D)="white"{}
  [MainColor] _BaseColor("Tint", Color)=(1,1,1,1)
  _EmissionColor("Glow", Color)=(0,0,0,0)
  _EmissionStrength("Intensity",Float)=0
  _Style("0 surface 1 leaf 2 water 3 glass 4 fabric 5 opaque glass",Float)=0
  _Cutoff("Alpha clip",Float)=0
  _Lens("Signal role",Float)=0
  _Surface("Surface response",Float)=0
  _SignGlow("Light box",Float)=0
  _Petal("Cherry blossom",Float)=0
  _Inside("Interior",Float)=0
  _Cull("Cull",Float)=2
  _Dst("Destination",Float)=0
  _Src("Source",Float)=1
  _Write("Depth write",Float)=1
  _TunnelClip("Tunnel",Float)=0
  _TunnelPlaneMin("Near plane",Vector)=(0,0,0,1)
  _TunnelPlaneMax("Far plane",Vector)=(0,0,0,1)
 }
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
  CBUFFER_START(UnityPerMaterial)
  float4 _BaseColor,_BaseMap_ST,_EmissionColor,_TunnelPlaneMin,_TunnelPlaneMax;
  float _Finish,_Surface,_SignGlow,_Lens,_Petal,_EmissionStrength,_Style,_Cutoff,_Inside,_Cull,_Dst,_Src,_Write,_TunnelClip;
  CBUFFER_END
  TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
  float _TownEco;
  float4 _TownBypass;
  struct Input {float4 vertex:POSITION;half3 normal:NORMAL;float2 uv:TEXCOORD0;float2 lm:TEXCOORD1;};
  struct V {float4 clipPos:SV_POSITION;float3 world:TEXCOORD0;float2 uv:TEXCOORD1;half3 normal:TEXCOORD2;half fog:TEXCOORD3;float2 lm:TEXCOORD4;};
  V vert(Input i) {
   V o;
   float3 p=TransformObjectToWorld(i.vertex.xyz);
   float wind=sin(p.x*1.31+p.z*.74+_Time.y*1.85)+.4*sin(p.z*2.1+_Time.y*3.1);
   if(_Style==1) p.x+=.035*wind*(1-_TownEco*.72);
   if(_Style==4) p.z+=.07*wind*saturate((2.469-p.y)*1.4);
   o.world=p;o.clipPos=TransformWorldToHClip(p);
   o.normal=TransformObjectToWorldNormal(i.normal);o.uv=i.uv;
   o.lm=i.lm*unity_LightmapST.xy+unity_LightmapST.zw;
   if(_Style==1 && _TownBypass.z<.5){
    float3 radial=p-TransformObjectToWorld(float3(0,0,0));
    o.normal=normalize(o.normal+lerp(.44,1.62,_Petal)*normalize(radial+float3(.001,.31,0)));
   }
   o.fog=ComputeFogFactor(o.clipPos.z);
   return o;
  }
  half4 Base(V i){
   if(_TunnelClip>.5){
    clip(dot(_TunnelPlaneMin,float4(i.world,1)));
    clip(dot(_TunnelPlaneMax,float4(i.world,1)));
   }
   half4 col=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv)*_BaseColor;
   clip(col.a-_Cutoff);
   return col;
  }
  float Grain(float2 p){
    float2 grid=floor(p),f=frac(p);
    f=f*f*(3.-2.*f);
    float4 h=dot(grid,float2(71.41,15.37))+float4(0,71.41,15.37,86.78);
    h=frac(sin(h)*4375.17);
    return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
  }
  float Stroke(float2 q,float2 a,float2 b){
    float2 v=b-a;
    return length(q-a-v*saturate(dot(q-a,v)/dot(v,v)));
  }
  half3 BicyclePaint(half3 road,float2 p,float wear){
    // Left-hand traffic. The arrow and the symbol turn together on the return side.
    float dir=sign(p.y-19);
    float2 q=float2(-dir*(p.y-19)+1.78,dir*(p.x-25.6));
    float aa=clamp(fwidth(q.x)+fwidth(q.y),.004,.045);
    if(abs(q.x)>.55||abs(q.y)>1.04)return road;
    float border=max(abs(q.x)-.42,max(q.y+abs(q.x)*.85-.955,-.84-q.y));
    float paint=(1-smoothstep(-aa,aa,border))*(.74+.22*wear);
    float2 z=float2(q.x,q.y*.62+.033);
    float ink=abs(length(float2(abs(z.x)-.169,z.y+.091))-.111);
    ink=min(ink,Stroke(z,float2(.17,-.09),float2(.102,.135)));
    ink=min(ink,Stroke(z,float2(.111,.13),float2(.171,.13)));
    ink=min(ink,Stroke(z,float2(-.17,-.09),float2(-.063,.071)));
    ink=min(ink,Stroke(z,float2(-.17,-.09),float2(-.018,-.09)));
    ink=min(ink,Stroke(z,float2(-.018,-.09),float2(.124,.065)));
    ink=min(ink,Stroke(z,float2(-.018,-.09),float2(-.074,.125)));
    ink=min(ink,Stroke(z,float2(-.076,.061),float2(.12,.061)));
    ink=min(ink,Stroke(z,float2(-.119,.125),float2(-.042,.125)));
    half3 dye=lerp(half3(.083,.31,.586),half3(.905,.918,.962),1-smoothstep(.012,.012+aa*.54,ink));
    return lerp(road,dye*clamp(road.g*2.5+.13,.68,1),paint);
  }
  // World-space asphalt. The FBX road pieces do not share a UV origin.
  half3 Pavement(half3 rgb,float3 world,half3 view,float asphalt){
    float2 p=world.xz;
    float footprint=max(length(ddx(p)),length(ddy(p)));
    if(_TownEco>.5){
      half3 quick=rgb*(.962+.07*Grain(p*2.9));
      return asphalt>.5?BicyclePaint(quick,p,.5):quick;
    }
    float fine=1-smoothstep(.009,.08,footprint);
    float broad=Grain(p*.47);
    float mid=Grain(p*3.8);
    float grit=(Grain(p*88)-.5)*fine;
    float chip=Grain(p*16);
    float blend=Grain(p*float2(.82,.26));
    float x=abs(p.x);
    float avenue=step(18,p.y)*(1-smoothstep(3.1,3.7,x));
    if(asphalt>.5){
      float wear=1-smoothstep(.09,.35,abs(abs(x-1.45)-.79));
      float2 loop=p*float2(1.17,.53)+float2(broad,blend)*.31+mid*.082+chip*.026;
      float crack=abs(Grain(loop)-.49);
      float thick=max(.0028,fwidth(crack)*.52);
      float seam=(1-smoothstep(.001,.001+thick,crack))*saturate(.013/thick);
      seam*=smoothstep(.48,.76,Grain(p*.58+31.2));
      float2 repair=abs(frac(p*float2(.126,.087)+.08)-.5)+mid*.004;
      float patch=(1-smoothstep(.085,.089,repair.x))*(1-smoothstep(.052,.056,repair.y));
      rgb=lerp(rgb,half3(.248,.275,.363),.54);
      rgb*=.934+.082*broad+.065*mid+.032*chip+.195*grit-.049*wear*avenue-.083*patch-.42*seam;
      rgb+=half3(.035,.041,.056)*pow(1-abs(view.y),4)*mid;
    }else{
      rgb*=.965+.049*broad+.019*mid+.064*grit;
    }
    // Banks of fallen blossom break up at the edge, then thin to individual petals.
    float shoulder=abs(x-2.68);
    float gutter=avenue*(1-smoothstep(.04,.36,shoulder+.14*(mid-.5)));
    float crossStreet=1-smoothstep(.02,.31,abs(abs(p.y-19)-2.67)+.194*(mid-.5));
    gutter=max(gutter,crossStreet*step(4,x)*step(x,47));
    float station=step(-11.9,p.y)*step(p.y,-6.7)*step(abs(p.x-5),19);
    float pile=gutter*(.09+.78*smoothstep(.26,.73,blend))+station*smoothstep(.72,.98,broad)*.265;
    float scatter=Grain(p*54+mid);
    float path=pile*(.52+chip*.65);
    float fleck=smoothstep(.73,.91,scatter)*smoothstep(.48,.84,mid);
    float petal=lerp(path*.4,smoothstep(.65,.85,scatter+path*.48)*saturate(path*2),fine);
    petal+=fleck*fine*.18;
    rgb=lerp(rgb,half3(.986,.737,.85)*(.76+.26*mid),saturate(petal)*.91);
    return asphalt>.5?BicyclePaint(rgb,p,chip):rgb;
  }
  half4 frag(V i):SV_Target {
   half4 col=Base(i);
   float3 n=normalize(i.normal);
   float3 v=GetWorldSpaceNormalizeViewDir(i.world);
   Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
   half nl=dot(n,sun.direction);
   if(_Style==1)nl=abs(nl)*.65+.3;
   half facing=smoothstep(-.04,.21,nl)*.34+smoothstep(.27,.55,nl)*.66;
   half light=(.7*facing+.30*saturate(.38+nl*.65))*sun.shadowAttenuation;
   half3 cool=half3(.708,.745,.854)+n.y*.067;
   cool*=lerp(.91,1.06,saturate(nl*.5+.5));
   half3 tint=lerp(cool,half3(1.05,1.012,.966)*sun.color,light);
   if(_Style==1)tint=lerp(tint,half3(1.05,1,.99),.16);
   half window=saturate(dot(n,normalize(float3(-.32,.8,.48)))*.58+.42);
   tint=lerp(tint,half3(.70,.626,.59)+half3(.41,.398,.37)*window,_Inside*.79);
   #if defined(LIGHTMAP_ON)
    half3 indirect=SampleLightmap(i.lm,n);
   #else
    half3 indirect=SampleSH(n);
   #endif
   tint*=lerp(half3(.84,.84,.88),half3(1.085,1.075,1.06),lerp(saturate(indirect*1.12),half3(.653,.68,.667),_TownBypass.x));
   if(_Style==1 && _TownBypass.z<.5) tint+=half3(.14,.094,.065)*saturate(dot(-sun.direction,v))*saturate(1-nl);
   float3 bulb=0;
   #ifdef _ADDITIONAL_LIGHTS
   for(uint k=0;k<GetAdditionalLightsCount();k++) {
    Light l=GetAdditionalLight(k,i.world);
    half att=min(.29,l.distanceAttenuation*.79);
    tint+=att*l.color*(.23+.77*saturate(dot(l.direction,n)));
    bulb+=att*l.color*pow(saturate(dot(n,normalize(v+l.direction))),26)*.62;
   }
   #endif
   if(_Style==1 && _Cutoff<.01 && _TownEco<.5){
    float3 w=n*n;w*=w;w/=max(.0001,w.x+w.y+w.z);
    float3 anchor=i.world*(_Petal>.5?.69:.45);
    half3 canopy=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,anchor.zy).rgb*w.x+
                 SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,anchor.xz).rgb*w.y+
                 SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,anchor.xy).rgb*w.z;
    col.rgb=lerp(col.rgb,canopy*_BaseColor.rgb,.87);
   }
   half3 rgb=col.rgb*tint;
   float3 p=i.world;
   float3 sheenDir=normalize(v+float3(-.39,.78,.49));
   float shine=saturate(dot(n,sheenDir));
   if(_Surface==0 && _Style==0 && _Inside<.5){
    float2 planeUV=abs(n.y)>.66?p.xz:(abs(n.x)>.66?p.zy:p.xy);
    half tintNoise=Grain(planeUV*12.26);
    rgb*=.988+.024*tintNoise;
   }
   if(_Surface==1){
    half speck=Grain(float2(p.x+p.z*.54,p.y+p.z*.72)*113);
    half variation=Grain(p.xz*5.83);
    rgb*=half3(.84,.805,.74)+variation*half3(.19,.25,.26)+speck*.079;
    rgb+=half3(1,.88,.72)*(.125*pow(shine,10)+.245*pow(shine,55))+bulb;
   }else if(_Surface==2){
    float2 coord=float2(abs(n.x)>.66?p.z:p.x,abs(n.y)>.66?p.z:p.y);
    float warp=Grain(coord*float2(2.1,5.3));
    float lines=Grain(float2(coord.x*3.4,coord.y*96+warp*4));
    rgb*=.83+.16*lines+.125*warp;
    rgb+=.039*pow(shine,16)+bulb*.37;
   }else if(_Surface==3){
    rgb+=.22*pow(shine,38)+bulb+.055*max(0,n.y);
   }
   if((_Surface==4||_Surface==5)&&n.y>.62){
    rgb=Pavement(rgb,p,v,_Surface==4?1:0);
   }
   float2 plane=p.xz+float2(.58,.91)*p.y;
   if(_Surface==6||_Style==1){
    half dapple=Grain(plane*2.6);
    half value=Grain(plane*.54);
    half veins=Grain(plane*14.2);
    half soften=1-smoothstep(19,68,length(_WorldSpaceCameraPos-p));
    half cover=smoothstep(.335,.61,dapple+.24*(veins-.5));
    rgb*=.83+.173*value+.134*cover+.105*(veins-.5)*soften;
    rgb+=half3(.045,.055,.03)*saturate(n.y*.48+.52)*smoothstep(.49,.83,value);
    if(_Petal<.5)rgb=lerp(rgb,rgb*half3(.78,.942,1.065),.58);
   }else if(_Surface==7){
    float2 wall=abs(n.z)>abs(n.x)?p.xy:p.zy;
    float fleck=Grain(wall*24);
    rgb*=.955+.034*fleck+.048*Grain(wall*1.85);
    rgb*=lerp(half3(.82,.797,.83),half3(1,1,1),smoothstep(.0,.82,p.y));
   }
   if(_SignGlow>0)rgb+=col.rgb*_SignGlow;
   if(_Petal>0){
    half gradient=saturate(n.y*.35+.57);
    half3 soft=lerp(half3(.805,.615,.76),half3(1,.915,.976),gradient);
    float cloud=Grain(p.xz*2.7+p.yy);
    soft=lerp(half3(.685,.405,.58),half3(1,.81,.86),saturate(.22+.42*gradient+.34*cloud));
    rgb=lerp(rgb,soft,.57);
    rgb+=half3(.055,.04,.04)*pow(saturate(1-abs(dot(n,v))),3);
   }
   if(_Style==2){
    float2 xz=i.world.xz;float t=_Time.y;
    float w=sin(xz.y*7.6+xz.x*1.22+t*1.14)+.57*sin(xz.x*3.7-xz.y*10.3+t*.86);
    float f=pow(1-saturate(abs(v.y)),3);
    float2 flow=xz*float2(1.3,5.4)+float2(t*.12,t*.44);
    float ripples=Grain(flow)*.7+Grain(flow*.46-t*.29)*.3;
    float reflectedZ=p.z-v.z*max(0.,1.15-p.y)/max(.06,v.y)+(ripples-.5)*2.35;
    float bridge=1-smoothstep(1.1,1.6,min(abs(reflectedZ+5),abs(reflectedZ-81)));
    float edge=smoothstep(3.8,9.5,abs(xz.x+90)+ripples*1.8);
    rgb=lerp(rgb*half3(.49,.81,.89),half3(.45,.77,.96),.13+.52*f);
    rgb=lerp(rgb,half3(.055,.245,.326),bridge*.57+edge*.28);
    rgb+=smoothstep(.74,.87,ripples)*.37+smoothstep(1.44,1.56,w)*.105;
   }
   if(_Style==3||_Style==5){
    float fres=pow(1-saturate(abs(dot(n,v))),3);
    float phase=(i.world.y-(i.world.x+i.world.z)*.68+v.x*.28)*2.5;
    half stripe=pow(saturate(sin(phase)),61)+.54*pow(saturate(sin(phase+.39)),170);
    if(_Style==5){
     half env=.09+.092*sin(p.y*3.9)+fres*.17;
     rgb=lerp(rgb,half3(.68,.755,.911),env)+stripe*.205;
    }else rgb=lerp(rgb,half3(.74,.84,1),.47+fres*.42)+stripe*.6;
    col.a=saturate(col.a+fres*.22+stripe*.19);
   }
   if(_TownBypass.y<.5 && _TownEco<.5 && (_Surface==3||_Style==3||_Style==5||_Style==2)){
    float3 rn=n;
    if(_Style==2)rn=normalize(n+float3(sin(i.world.x*4+_Time.y),0,cos(i.world.z*6+_Time.y))*.074);
    half3 env=GlossyEnvironmentReflection(reflect(-v,rn),i.world,_Surface==3?.41:.205,1);
    half rim=pow(1-saturate(abs(dot(v,rn))),3);
    rgb=lerp(rgb,min(1.24,env),(_Style==2?.33:_Surface==3?.135:.195)+.19*rim);
   }
   rgb*=lerp(half3(.735,.811,.964),half3(1.06,1.035,1.015),sun.shadowAttenuation)*(1-_Inside)+half3(1.045,1.012,.981)*_Inside;
   // Low-frequency atmospheric perspective breaks up the far forest in depth.
   float dist8=distance(_WorldSpaceCameraPos,p);
   if(_Inside<.5 && _Style!=2){
    float air=smoothstep(29.,160.,dist8);
    if(_Finish==2 || (_Style==1 && _Petal<.5 && dist8>28)){
     float mass=Grain(p.xz*.42+p.y*.245);
     float fleck=Grain(p.xz*1.9+p.y*.94);
     float crowns=smoothstep(.25,.76,mass*.64+fleck*.36);
     rgb=lerp(rgb,half3(.096,.235,.185)+crowns*half3(.115,.185,.086),.32);
     rgb*=.875+.24*crowns+.09*fleck;
     air=max(air,.15);
    }
    rgb=lerp(rgb,half3(.43,.635,.85),air*.51*(1-smoothstep(35.,125.,_WorldSpaceCameraPos.y)));
   }
   if(_Finish==1){
    half rim8=pow(1-saturate(abs(dot(n,v))),3);
    float band=smoothstep(.62,.83,p.y)*exp2(-abs(p.y-1.32)*3.3);
    rgb=lerp(rgb,half3(.28,.41,.59),.11*band+.09*rim8);
    rgb+=half3(.11,.105,.096)*(pow(shine,28)+.41*rim8);
    if(_TownEco<.5 && _TownBypass.y<.5)rgb=lerp(rgb,min(1,GlossyEnvironmentReflection(reflect(-v,n),p,.28,1)),.065+.085*rim8);
   }
   if(_Inside>.5){
    float pool=pow(saturate(.5+.25*cos((p.x+39.15)*2.12)+.25*cos((p.z-10.55)*2.36)),3);
    rgb*=half3(1.06,1.015,.948)+pool*half3(.135,.079,.035);
    rgb+=half3(.036,.019,.008)*pool;
   }
   rgb+=_EmissionColor.rgb*_EmissionStrength;
   if(_Lens>0 && ((_Lens==1 && _BaseColor.g>=_BaseColor.r)||(_Lens==2 && _BaseColor.r>=_BaseColor.g)))
    rgb=half3(.108,.132,.184);
   float dist=length(_WorldSpaceCameraPos-i.world);
   half skyLight=smoothstep(5,103,dist);
   rgb=lerp(rgb,half3(.72,.77,.875),.102*skyLight);
   rgb=lerp(rgb,half3(.42,.4,.53),.039);
   return half4(MixFog(rgb,i.fog),col.a);
  }
  half4 depth(V i):SV_Target {Base(i);return 0;}
  ENDHLSL
  Pass {
   Name "Meta"
   Tags { "LightMode"="Meta" }
   Cull Off
   HLSLPROGRAM
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MetaInput.hlsl"
   #pragma vertex bakeVert
   #pragma fragment bakeFrag
   V bakeVert(Input i){
    V o=(V)0;
    o.clipPos=MetaVertexPosition(i.vertex,i.lm,i.lm,unity_LightmapST,unity_DynamicLightmapST);
    o.uv=i.uv;
    return o;
   }
   half4 bakeFrag(V i):SV_Target {
    MetaInput surface=(MetaInput)0;
    surface.Albedo=Base(i).rgb;
    surface.Emission=_EmissionColor.rgb*_EmissionStrength;
    return MetaFragment(surface);
   }
   ENDHLSL
  }
  Pass {
   Name "SpringForward"
   Tags {"LightMode"="UniversalForwardOnly"}
   Cull [_Cull] ZWrite [_Write] Blend [_Src] [_Dst]
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #pragma multi_compile _ _ADDITIONAL_LIGHTS
   #pragma multi_compile_fog
   #pragma multi_compile _ LIGHTMAP_ON
   #pragma multi_compile _ DIRLIGHTMAP_COMBINED
   #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
   #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
   ENDHLSL
  }
  Pass {
   Name "ShadowCaster"
   Tags {"LightMode"="ShadowCaster"}
   Cull [_Cull] ZWrite On ColorMask 0
   HLSLPROGRAM
   #pragma vertex castVert
   #pragma fragment depth
   float3 _LightDirection;
   V castVert(Input i){
    V o=vert(i);
    o.clipPos=TransformWorldToHClip(ApplyShadowBias(o.world,o.normal,_LightDirection));
    #if UNITY_REVERSED_Z
    o.clipPos.z=min(o.clipPos.z,o.clipPos.w*UNITY_NEAR_CLIP_VALUE);
    #else
    o.clipPos.z=max(o.clipPos.z,o.clipPos.w*UNITY_NEAR_CLIP_VALUE);
    #endif
    return o;
   }
   ENDHLSL
  }
  Pass {
   Name "DepthOnly"
   Tags {"LightMode"="DepthOnly"}
   Cull [_Cull] ZWrite [_Write] ColorMask 0
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment depth
   ENDHLSL
  }
 }
}

