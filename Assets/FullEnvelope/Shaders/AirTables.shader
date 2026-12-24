// Works out the tables the sky is read from: how much light gets through the air (pass 0), light
// scattered more than once (1), the whole sky from where the camera is (2), and the light it
// casts on a surface facing each way (3).
Shader "Hidden/FullEnvelope/AirTables"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Scatter.hlsl"

        sampler2D _FE_Transmittance, _FE_MultiScatter, _FE_SkyView;
        float4 _FE_SunDir;      // towards the sun, Unity axes
        float4 _FE_SunIlluminance; // rgb before any air
        float4 _FE_Cam;         // height in km in z
        float4 _FE_Overcast;    // the light of a closed layer of cloud, and how much of the sky it shuts
        float4 _FE_GroundBounce;

        struct Attributes { float4 pos : POSITION; float2 uv : TEXCOORD0; };
        struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
        // Drawn by Sky.Fill with a quad already in clip space.
        Varyings Vert(Attributes i)
        {
            Varyings o;
            o.pos = float4(i.pos.xy, 0.5, 1.0);
            o.uv = i.uv;
            #if UNITY_UV_STARTS_AT_TOP
            o.pos.y = -o.pos.y;
            #endif
            return o;
        }

        float3 SunThrough(float radius, float mu) { return tex2Dlod(_FE_Transmittance, float4(TransmittanceUv(radius, mu), 0, 0)).rgb; }

        float3 Multiple(float radius, float mu)
        {
            float2 uv = float2(mu * 0.5 + 0.5, saturate((radius - FE_GROUND_KM) / (FE_TOP_KM - FE_GROUND_KM)));
            uv = (uv * 31.0 + 0.5) / 32.0;
            return tex2Dlod(_FE_MultiScatter, float4(uv, 0, 0)).rgb;
        }
        ENDHLSL

        Pass
        {
            Name "Transmittance"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float r, mu;
                UvToTransmittance(i.uv, r, mu);
                float3 o = float3(0, r, 0);
                float3 d = float3(sqrt(1.0 - mu * mu), mu, 0);
                float tMax = RaySphere(o, d, FE_TOP_KM);
                float3 depth = 0;
                const int N = 40;
                for (int k = 0; k < N; k++)
                {
                    float t = tMax * (k + 0.5) / N;
                    depth += SampleAir(length(o + d * t) - FE_GROUND_KM).extinction * (tMax / N);
                }
                return float4(exp(-depth), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "MultiScatter"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float2 uv = saturate((i.uv * 32.0 - 0.5) / 31.0);
                float muS = uv.x * 2.0 - 1.0;
                float3 sun = float3(sqrt(saturate(1.0 - muS * muS)), muS, 0);
                float r = FE_GROUND_KM + clamp(uv.y, 0.0005, 0.9995) * (FE_TOP_KM - FE_GROUND_KM);
                float3 o = float3(0, r, 0);
                float3 lum = 0, fms = 0;
                const int DIRS = 48, STEPS = 16;
                for (int j = 0; j < DIRS; j++)
                {
                    float y = 1.0 - 2.0 * (j + 0.5) / DIRS;
                    float a = 2.39996323 * j;
                    float s = sqrt(1.0 - y * y);
                    float3 d = float3(s * cos(a), y, s * sin(a));
                    float tTop = RaySphere(o, d, FE_TOP_KM);
                    float b = dot(o, d), disc = b * b - (r * r - FE_GROUND_KM * FE_GROUND_KM);
                    bool hits = disc > 0.0 && b < 0.0;
                    float tMax = hits ? -b - sqrt(disc) : tTop;
                    float dt = tMax / STEPS;
                    float3 through = 1.0;
                    for (int k = 0; k < STEPS; k++)
                    {
                        float3 p = o + d * dt * (k + 0.5);
                        float pr = length(p);
                        AirAt air = SampleAir(pr - FE_GROUND_KM);
                        float3 scatter = air.scatterR + air.scatterM;
                        float3 stepT = exp(-air.extinction * dt);
                        float up = dot(p, sun) / pr;
                        float lit = RaySphere(p, sun, FE_GROUND_KM) > 0.0 && up < 0.0 ? 0.0 : 1.0;
                        float3 inS = scatter * SunThrough(pr, up) * lit / (4.0 * PI);
                        float3 ext = max(air.extinction, 1e-7);
                        lum += through * (inS - inS * stepT) / ext;
                        fms += through * (scatter - scatter * stepT) / ext;
                        through *= stepT;
                    }
                    if (hits)
                    {
                        float3 p = normalize(o + d * tMax);
                        float up = dot(p, sun);
                        lum += through * SunThrough(FE_GROUND_KM + 0.001, up) * saturate(up) * 0.12 / PI;
                    }
                }
                lum /= DIRS;
                fms /= DIRS;
                return float4(lum / (1.0 - fms), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "SkyView"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float r = FE_GROUND_KM + clamp(_FE_Cam.z, 0.002, 99.0);
                float mu, az;
                UvToSkyView(i.uv, r, mu, az);
                float s = sqrt(saturate(1.0 - mu * mu));
                float3 d = float3(s * az, mu, s * sqrt(saturate(1.0 - az * az)));
                float sy = _FE_SunDir.y;
                float3 sun = float3(sqrt(saturate(1.0 - sy * sy)), sy, 0);
                float3 o = float3(0, r, 0);
                float b = dot(o, d), disc = b * b - (r * r - FE_GROUND_KM * FE_GROUND_KM);
                bool hits = disc > 0.0 && b < 0.0;
                float tMax = hits ? -b - sqrt(disc) : RaySphere(o, d, FE_TOP_KM);
                float c = dot(d, sun);
                float pr0 = PhaseR(c), pm0 = PhaseM(c);
                float3 through = 1.0, lum = 0;
                const int N = 30;
                float last = 0.0;
                for (int k = 0; k < N; k++)
                {
                    float x = (k + 1.0) / N;
                    float t1 = tMax * x * x;
                    float t = lerp(last, t1, 0.5), dt = t1 - last;
                    last = t1;
                    float3 p = o + d * t;
                    float pr = length(p);
                    AirAt air = SampleAir(pr - FE_GROUND_KM);
                    float3 stepT = exp(-air.extinction * dt);
                    float up = dot(p, sun) / pr;
                    // The Earth's own shadow, with a soft edge the width of the sun.
                    float horizon = -sqrt(saturate(1.0 - FE_GROUND_KM * FE_GROUND_KM / (pr * pr)));
                    float lit = smoothstep(horizon - 0.006, horizon + 0.006, up);
                    float3 inS = SunThrough(pr, max(up, horizon + 0.001)) * lit * (air.scatterR * pr0 + air.scatterM * pm0)
                        + Multiple(pr, up) * (air.scatterR + air.scatterM);
                    lum += through * (inS - inS * stepT) / max(air.extinction, 1e-7);
                    through *= stepT;
                }
                return float4(lum * _FE_SunIlluminance.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Ambient"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // Light from the whole sky and the ground on a surface, divided by pi, for a surface facing
            // straight down at the left edge to straight up at the right. Averaged round the compass.
            float4 Frag(Varyings i) : SV_Target
            {
                float r = FE_GROUND_KM + clamp(_FE_Cam.z, 0.002, 99.0);
                float ny = i.uv.x * 2.0 - 1.0;
                float3 n = float3(sqrt(saturate(1.0 - ny * ny)), ny, 0);
                float3 sum = 0; float w = 0;
                for (int a = 0; a < 12; a++)
                for (int e = 0; e < 10; e++)
                {
                    float y = (e + 0.5) / 5.0 - 1.0;
                    float s = sqrt(1.0 - y * y);
                    float phi = 2.0 * PI * (a + 0.5) / 12.0;
                    float3 d = float3(s * cos(phi), y, s * sin(phi));
                    float c = saturate(dot(n, d));
                    float3 l;
                    if (y > 0.0)
                    {
                        // A surface may face the sun's side or the other: the average of both.
                        l = 0.5 * (tex2Dlod(_FE_SkyView, float4(SkyViewUv(r, y, cos(phi)), 0, 0)).rgb + tex2Dlod(_FE_SkyView, float4(SkyViewUv(r, y, sin(phi)), 0, 0)).rgb);
                        l = lerp(l, _FE_Overcast.rgb * (0.7 + 0.5 * y), _FE_Overcast.a);
                    }
                    else l = _FE_GroundBounce.rgb;
                    sum += l * c; w += c;
                }
                return float4(sum / max(w, 1e-3), 1);
            }
            ENDHLSL
        }
    }
}
