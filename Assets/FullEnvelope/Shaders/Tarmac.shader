// Runway, taxiways and apron, just over the ground. uv0 is metres along and across; uv1.x the kind.
Shader "FullEnvelope/Tarmac"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+200" }
        HLSLINCLUDE
        #pragma target 3.5
        #include "Core.hlsl"
        struct Attributes { float3 pos : POSITION; float2 local : TEXCOORD0; float2 kind : TEXCOORD1; };
        ENDHLSL
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Offset -1, -2
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            struct Varyings { float4 pos : SV_POSITION; float3 rel : TEXCOORD0; float3 local : TEXCOORD1; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.rel = Curve(TransformObjectToWorld(i.pos));
                o.local = float3(i.local, i.kind.x);
                o.pos = mul(UNITY_MATRIX_VP, float4(o.rel, 1.0));
                return o;
            }
            // Soft-edged painting: 1 inside a to b, blurred over the width of a pixel.
            float In(float x, float a, float b, float px) { return saturate((x - a) / px + 0.5) * saturate((b - x) / px + 0.5); }
            float Bar(float2 q, float x0, float x1, float y0, float y1, float2 px) { return In(q.x, x0, x1, px.y) * In(q.y, y0, y1, px.x); }
            // The runway's number as a pilot landing on it reads it, 5 m wide figures 16 m tall.
            float Number(float2 q, bool south, float2 px)
            {
                bool left = q.x < 0.0;
                float2 f = float2(q.x + (left ? 6.5 : -1.5), q.y + 8.0);
                if (!south && left) return Bar(f, 1.9, 3.1, 0.0, 16.0, px);
                float a = max(max(Bar(f, 0.0, 5.0, 0.0, 1.6, px), Bar(f, 0.0, 5.0, 7.2, 8.8, px)), Bar(f, 0.0, 5.0, 14.4, 16.0, px));
                a = max(a, Bar(f, 3.8, 5.0, 0.0, 8.8, px));
                if (left || !south) a = max(a, Bar(f, 3.8, 5.0, 8.8, 16.0, px));
                if (!left) a = max(a, Bar(f, 0.0, 1.2, 0.0, 16.0, px));
                return a;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float2 at = i.local.xy;
                float x = at.x, y = at.y, ay = abs(y);
                float2 px = max(fwidth(at), 0.003);
                float worst = max(px.x, px.y);
                int kind = (int)(i.local.z + 0.5);
                float grain = 0.94 + 0.12 * fnoise(at / 9.0);
                float bump = 0.0;
                if (worst < 0.5)
                {
                    float k = 1.0 - smoothstep(0.05, 0.5, worst);
                    float g = fnoise(at * 7.0) - 0.5;
                    float g2 = fnoise(at * 31.0) - 0.5;
                    grain += (g * 0.14 + g2 * 0.12) * k;
                    bump = (g + g2) * k;
                }
                float3 col;
                float paint = 0.0;
                float3 paintCol = float3(0.86, 0.86, 0.86);
                float rough = 0.62;
                if (kind == 1)
                {
                    col = float3(0.27, 0.27, 0.27) * grain;
                    paintCol = float3(0.86, 0.68, 0.12);
                    paint = max(In(y, -0.25, 0.25, px.y), In(ay, 10.6, 11.0, px.y));
                }
                else if (kind == 2)
                {
                    col = float3(0.50, 0.50, 0.48) * grain;
                    float2 g = abs(frac(at / 7.5 + 0.5) - 0.5) * 7.5;
                    float2 j = 1.0 - smoothstep(0.03, 0.03 + px, g);
                    col *= 1.0 - 0.35 * max(j.x * min(1.0, 0.08 / px.x), j.y * min(1.0, 0.08 / px.y));
                    col *= 0.95 + 0.10 * fhash(floor(at / 7.5));
                    float d = min(min(abs(x - 760.0), abs(x - 786.0)), min(abs(x - 812.0), abs(x - 950.0)));
                    paintCol = float3(0.80, 0.64, 0.12);
                    paint = In(d, -1.0, 0.18, px.x) * step(y, 133.0);
                    // Oil and tyre marks where aircraft stand.
                    float stain = smoothstep(0.6, 0.8, fnoise(at / 14.0));
                    col *= 1.0 - 0.18 * stain;
                    rough -= 0.12 * stain;
                }
                else
                {
                    col = float3(0.21, 0.21, 0.22) * grain * (0.90 + 0.20 * fhash(float2(floor((y + 22.5) / 7.5), floor((x + 60.0) / 520.0))));
                    float seam = abs(frac((y + 22.5) / 7.5 + 0.5) - 0.5) * 7.5;
                    col *= 1.0 - 0.3 * (1.0 - smoothstep(0.05, 0.05 + px.y, seam)) * min(1.0, 0.1 / px.y);
                    float tyre = (smoothstep(250.0, 400.0, x) * (1.0 - smoothstep(700.0, 1000.0, x))
                        + smoothstep(2000.0, 2300.0, x) * (1.0 - smoothstep(2600.0, 2750.0, x))) * (1.0 - smoothstep(4.0, 9.0, ay));
                    float rubber = tyre * (0.7 + 0.6 * fnoise(at * float2(0.05, 1.5)));
                    col *= 1.0 - 0.40 * rubber;
                    rough -= 0.15 * rubber;
                    float dash = In(fmod1(x, 60.0), 0.0, 30.0, px.x) * step(120.0, x) * step(x, 2880.0);
                    paint = max(paint, In(y, -0.45, 0.45, px.y) * dash);
                    paint = max(paint, In(ay, 21.3, 22.2, px.y));
                    float ends = max(In(x, 6.0, 54.0, px.x), In(x, 2946.0, 2994.0, px.x));
                    paint = max(paint, ends * step(ay, 18.0) * In(fmod1(y + 18.0, 3.0), 0.0, 1.8, px.y));
                    paint = max(paint, max(In(x, 400.0, 460.0, px.x), In(x, 2540.0, 2600.0, px.x)) * In(ay, 5.0, 9.5, px.y));
                    paint = max(paint, max(In(x, 150.0, 172.0, px.x), In(x, 2828.0, 2850.0, px.x)) * In(ay, 5.0, 8.0, px.y));
                    if (abs(x - 78.0) < 9.0) paint = max(paint, Number(float2(y, x - 78.0), true, px));
                    if (abs(x - 2922.0) < 9.0) paint = max(paint, Number(float2(-y, 2922.0 - x), false, px));
                    if (x < 0.0 || x > 3000.0) col = float3(0.33, 0.33, 0.32) * grain;
                    paint *= 1.0 - 0.45 * rubber;
                }
                // Paint worn through to the surface in places.
                paint *= 1.0 - 0.30 * smoothstep(0.45, 0.95, 0.55 * fnoise(at * 6.1) + 0.45 * fnoise(at * 17.0)) * (1.0 - smoothstep(0.03, 0.3, worst)) - 0.10 * fnoise(at / 5.0);
                col = lerp(col, paintCol * (0.92 + 0.08 * grain), paint);
                rough = lerp(rough, 0.5, paint);
                // Rain leaves it dark and shining.
                float wet = saturate(_FE_CloudLook.y * 0.0 + _FE_SunIlluminance.w);
                float puddle = wet * smoothstep(0.35, 0.65, fnoise(at / 11.0) * 0.7 + fnoise(at / 3.0) * 0.3);
                col *= lerp(1.0, 0.62, wet);
                rough = lerp(rough, lerp(0.35, 0.05, puddle), wet);

                float3 n = normalize(float3(bump * 0.05 * (1.0 - puddle), 1.0, bump * 0.04 * (1.0 - puddle)));
                float3 v = normalize(-i.rel);
                Light sun = SunAt(i.rel, 0.0);
                float nl = saturate(dot(n, sun.direction)) * sun.shadowAttenuation;
                float3 albedo = Paint(saturate(col));
                float nv = saturate(dot(n, v));
                float3 light = albedo * (sun.color * nl + Ambient(n));
                light += sun.color * nl * min(SpecularGgx(n, v, sun.direction, rough), 40.0) * 0.04;
                light += Mirrored(reflect(-v, n), rough) * (0.04 + (max(1.0 - rough, 0.04) - 0.04) * pow(1.0 - nv, 5.0)) * lerp(0.6, 1.0, wet);
                return float4(ApplyAir(light, i.rel), 1.0);
            }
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
            float4 Vert(Attributes i) : SV_POSITION { return mul(UNITY_MATRIX_VP, float4(Curve(TransformObjectToWorld(i.pos)), 1.0)); }
            float Frag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }
    }
}
