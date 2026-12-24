// Thin things that face the camera: contrails, vapour, smoke, tracers, rain, lightning, and wisps.
// uv.x is the place across (-1 to 1); colour's alpha the opacity. _Lit: 1 lit by the sun and sky,
// 0 light of its own.
Shader "FullEnvelope/Ribbon"
{
    Properties { _Lit ("Lit", Float) = 1 _Bright ("Brightness", Float) = 1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Core.hlsl"
            #include "CloudShape.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Lit, _Bright;
            CBUFFER_END
            struct Attributes { float3 pos : POSITION; float4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 pos : SV_POSITION; float3 rel : TEXCOORD0; float4 colour : COLOR; float2 uv : TEXCOORD1; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.rel = i.pos;
                o.colour = i.colour;
                // In a cloud they are soon lost.
                o.colour.a *= Mist(i.pos).a;
                o.uv = i.uv;
                o.pos = mul(UNITY_MATRIX_VP, float4(i.pos, 1.0));
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float a = saturate(1.0 - i.uv.x * i.uv.x);
                a *= a;
                float alpha = saturate(i.colour.a * a);
                float3 c = Paint(i.colour.rgb);
                if (_Lit > 0.5)
                {
                    float3 v = normalize(i.rel);
                    float toSun = dot(v, _FE_SunDir.xyz);
                    float shade = SunThroughClouds(i.rel, _FE_Cam.z * 1000.0 + i.rel.y);
                    c *= _MainLightColor.rgb * shade * (0.42 + 1.6 * PhaseM(toSun)) + Ambient(float3(0, 1, 0));
                    c = ApplyAir(c, i.rel);
                }
                else c *= _Bright;
                return float4(c * alpha, _Lit > 0.5 ? alpha : alpha * 0.4);
            }
            ENDHLSL
        }
    }
}
