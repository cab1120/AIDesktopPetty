Shader "Hidden/SakuramachiTown/Ink" {
 Properties { _MainTex ("Color",2D) = "white" {} }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" }
  Pass {
   Cull Off ZWrite Off ZTest Always
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   float4 _MainTex_TexelSize;
   struct V {float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
   V vert(float4 p:POSITION, float2 uv:TEXCOORD0) {V o;o.p=TransformObjectToHClip(p.xyz);o.uv=uv;return o;}
   float Eye(float2 p){return LinearEyeDepth(SampleSceneDepth(p),_ZBufferParams);}
   half4 frag(V i):SV_Target{
    float2 uv=i.uv;
    float2 dx=float2(abs(_MainTex_TexelSize.x),0);
    float2 dy=float2(0,abs(_MainTex_TexelSize.y));
    half4 c=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv);
    float z=Eye(uv);
    float4 adj=float4(Eye(uv-dx),Eye(uv+dx),Eye(uv-dy),Eye(uv+dy));
    float2 edge=abs(adj.xz+adj.yw-2*z)/max(z,.1);
    float stroke=smoothstep(.003,.026,max(edge.x,edge.y));
    float weight=(1-smoothstep(13,51,z))*.34+.082;
    half petals=smoothstep(.055,.2,c.r-c.g)*smoothstep(.036,.105,c.b-c.g);
    weight*=1-.965*max(petals,smoothstep(.012,.062,min(c.r-c.g,c.b-c.g))*smoothstep(.10,.29,c.r));
    half3 ink=c.rgb*half3(.24,.22,.34)+half3(.044,.038,.074);
    return half4(lerp(c.rgb,ink,stroke*weight),c.a);
   }
   ENDHLSL
  }
 }
}