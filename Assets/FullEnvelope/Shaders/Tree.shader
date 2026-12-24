// Trees near the camera, planted by Woods.cs where the ground shader paints woods and hedges.
Shader "FullEnvelope/Tree"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry-5" }
        HLSLINCLUDE
        #pragma target 3.5
        #include "Core.hlsl"
        float4 _Reach; // trees sink into the ground between x and y metres from the camera
        struct Attributes { float3 pos : POSITION; float3 normal : NORMAL; float4 colour : COLOR; };
        // The colour's fourth channel is the height above the tree's foot, in quarter metres.
        float3 Where(Attributes i)
        {
            float3 rel = TransformObjectToWorld(i.pos);
            float up = i.colour.a * 63.75;
            float sway = up * up * 0.0006;
            float t = _FE_Cam.w;
            float2 en = _FE_Cam.xy + rel.xz;
            rel.x += sway * sin(t * 1.3 + en.x * 0.05) * 0.5;
            rel.z += sway * sin(t * 1.1 + en.y * 0.06) * 0.5;
            rel.y -= up * smoothstep(_Reach.x, _Reach.y, length(rel.xz));
            return Curve(rel);
        }
        ENDHLSL
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            struct Varyings { float4 pos : SV_POSITION; float3 rel : TEXCOORD0; float3 normal : TEXCOORD1; float4 colour : COLOR; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.rel = Where(i);
                o.normal = i.normal;
                o.colour = i.colour;
                o.pos = mul(UNITY_MATRIX_VP, float4(o.rel, 1.0));
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 v = normalize(-i.rel);
                float2 en = _FE_Cam.xy + i.rel.xz;
                float h = _FE_Cam.z * 1000.0 + i.rel.y;
                float dist = length(i.rel);
                // Clumps of leaves, bright and dark.
                float leaf = 0.0;
                if (dist < 500.0)
                {
                    leaf = fnoise(float2(en.x + en.y, h * 1.3) * 1.7) + 0.6 * fnoise(float2(en.x - en.y, h) * 4.1) - 0.8;
                    leaf *= 1.0 - smoothstep(150.0, 500.0, dist);
                    n = normalize(n + float3(leaf, leaf * 0.7, -leaf) * 0.6);
                }
                float up = saturate(i.colour.a * 63.75 / 12.0);
                float3 albedo = Paint(i.colour.rgb) * (1.0 + 0.55 * leaf);
                Light sun = SunAt(i.rel, h);
                float wrap = saturate((dot(n, sun.direction) + 0.3) / 1.3);
                float through = pow(saturate(dot(-v, sun.direction)), 3.0) * 0.5;
                float3 col = albedo * (sun.color * (wrap * 0.9 + through) * sun.shadowAttenuation + Ambient(n)) * lerp(0.45, 1.0, up);
                return float4(ApplyAir(col, i.rel), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(Attributes i) : SV_POSITION
            {
                float4 p = TransformWorldToHClip(ApplyShadowBias(Where(i), i.normal, _LightDirection));
                #if UNITY_REVERSED_Z
                p.z = min(p.z, UNITY_NEAR_CLIP_VALUE);
                #else
                p.z = max(p.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return p;
            }
            float4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(Attributes i) : SV_POSITION { return mul(UNITY_MATRIX_VP, float4(Where(i), 1.0)); }
            float Frag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }
    }
}
