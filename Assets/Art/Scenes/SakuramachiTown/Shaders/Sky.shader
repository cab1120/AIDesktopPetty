Shader "SakuramachiTown/SpringSky" {
 Properties { _Tex("Clouds", Cube) = "" {} }
 SubShader {
  Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
  Cull Off ZWrite Off
  Pass {
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURECUBE(_Tex); SAMPLER(sampler_Tex);
   struct V {float4 pos:SV_POSITION;float3 ray:TEXCOORD0;};
   V vert(float3 p:POSITION) { V o;o.pos=TransformObjectToHClip(p);o.ray=p;return o; }
   half4 frag(V i):SV_Target {
    float3 ray=normalize(i.ray);
    half3 c=SAMPLE_TEXTURECUBE(_Tex,sampler_Tex,ray).rgb;
    float height=smoothstep(-.04,.65,ray.y);
    half3 clear=lerp(half3(.79,.88,.99),half3(.295,.567,.854),height);
    half cloud=smoothstep(.14,.86,c.r);
    return half4(lerp(clear,half3(1,.993,.99),cloud*.94),1);
   }
   ENDHLSL
  }
 }
}