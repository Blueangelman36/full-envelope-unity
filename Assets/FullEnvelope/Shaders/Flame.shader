// Afterburner and rocket flames: light added to the picture, no surface. The mesh is a tube along
// -z from the nozzle, one unit long and one in radius at the nozzle, scaled per aircraft.
Shader "FullEnvelope/Flame"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Core.hlsl"
            float4 _Burn; // how strong, 1 for a rocket, flicker, length in metres
            struct Attributes { float3 pos : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 pos : SV_POSITION; float3 rel : TEXCOORD0; float3 normal : TEXCOORD1; float2 uv : TEXCOORD2; float3 axis : TEXCOORD3; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.rel = TransformObjectToWorld(i.pos);
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.axis = normalize(TransformObjectToWorldDir(float3(0, 0, 1)));
                o.uv = i.uv;
                o.pos = mul(UNITY_MATRIX_VP, float4(o.rel, 1.0));
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float3 v = normalize(i.rel);
                float along = dot(v, i.axis);
                float across = sqrt(max(1.0 - along * along, 0.0));
                float facing = saturate(abs(dot(normalize(i.normal), v)) / max(across, 0.05));
                float x = i.uv.x;       // 0 at the nozzle to 1 at the tip
                float layer = i.uv.y;   // 0 the outer sheath, 1 the core
                float body = pow(saturate(1.0 - x), lerp(1.4, 0.9, layer)) * smoothstep(0.0, 0.03, x);
                // Shock diamonds: bright knots at even spacing, fading along the flame.
                float knots = 0.5 + 0.5 * cos((x * (5.0 + 2.0 * _Burn.y) - 0.12) * 6.2831853);
                knots = pow(knots, 3.0) * exp(-x * 2.6);
                float3 hot = lerp(float3(0.75, 0.55, 1.0), float3(1.0, 0.86, 0.60), _Burn.y);
                float3 cool = lerp(float3(1.0, 0.36, 0.10), float3(1.0, 0.50, 0.16), _Burn.y);
                float3 c = lerp(hot, cool, smoothstep(0.0, 0.55, x + (1.0 - layer) * 0.25));
                float power = body * (layer > 0.5 ? 1.6 + 7.0 * knots : 0.55) * facing * facing;
                float3 light = c * power * _Burn.x * (0.9 + 0.1 * _Burn.z) * lerp(3.0, 9.0, _Burn.y);
                return float4(light * Clearness(i.rel), 0.0);
            }
            ENDHLSL
        }
    }
}
