// The sky behind everything, with the sun's disc, ice cloud high up, and stars once the air thins.
Shader "FullEnvelope/Sky"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+400" "RenderType"="Background" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Core.hlsl"
            struct Varyings { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            // A big ball round the eye, pushed back to the far plane.
            Varyings Vert(float3 p : POSITION)
            {
                Varyings o;
                o.dir = p;
                o.pos = mul(UNITY_MATRIX_VP, float4(p * 1000.0, 1.0));
                #if UNITY_REVERSED_Z
                o.pos.z = 1e-9 * o.pos.w;
                #else
                o.pos.z = o.pos.w * 0.9999999;
                #endif
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 col = SkyLutRaw(d) + _FE_Flash.rgb * 0.3;
                float toSun = dot(d, _FE_SunDir.xyz);
                float sun = smoothstep(0.999958, 0.999974, toSun);
                float h = _FE_Cam.z * 1000.0;
                float ice = 0.0;
                if (d.y > 0.02 && h < 8800.0 && _FE_CloudLook.w > 0.01)
                {
                    // Cirrus: ice cloud 9.5 km up, combed out into streaks by the wind.
                    float2 at = _FE_Cam.xy + d.xz * ((9500.0 - h) / d.y);
                    float2 c = float2(at.x * 0.8 + at.y * 0.6, at.y * 0.8 - at.x * 0.6) / float2(9000.0, 3800.0) + 60.0;
                    float4 broad = tnoise(c * 0.45);
                    c += (broad.zw - 0.5) * float2(0.8, 2.2);
                    float wisps = 0.45 * tnoise(c).x + 0.28 * tnoise(c * float2(2.0, 3.1)).y + 0.17 * tnoise(c * float2(3.0, 8.3)).z + 0.10 * tnoise(c * float2(7.0, 21.0)).w;
                    ice = smoothstep(0.40, 0.86, wisps) * smoothstep(0.35, 0.72, broad.x);
                    ice *= smoothstep(0.02, 0.22, d.y) * (1.0 - smoothstep(6000.0, 8800.0, h)) * _FE_CloudLook.w;
                    float3 white = _MainLightColor.rgb * (0.16 + 0.5 * PhaseM(toSun)) + Ambient(float3(0, 1, 0)) * 0.6;
                    col = lerp(col, white, 0.55 * ice);
                }
                // Stars, where the sky is black.
                float dark = 1.0 - smoothstep(0.0, 0.03, dot(col, 0.333));
                if (dark > 0.0)
                {
                    float3 g = d * 180.0;
                    float3 id = floor(g);
                    float k = fhash(id.xy + id.z * 37.0);
                    float3 at = frac(g) - 0.5 - (float3(fhash(id.yz + 3.0), fhash(id.zx + 9.0), fhash(id.xy + 27.0)) - 0.5) * 0.6;
                    if (k > 0.985) col += dark * smoothstep(0.12, 0.0, length(at)) * 0.35 * frac(k * 991.0);
                }
                float3 disc = _MainLightColor.rgb * 60.0 * sun * (1.0 - 0.5 * ice);
                col = lerp(col + disc, OvercastLight(d.y), _FE_Overcast.a);
                return float4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
