// Clouds with depth: light is followed through a field of density, a few dozen steps to a pixel, at a
// fraction of the screen's size (pass 0), then laid over the picture (pass 1). The field is a map
// of one 32 km square (CloudField.cs), rounded into heaps and eaten into by a block of 3D noise.
Shader "Hidden/FullEnvelope/Clouds"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        HLSLINCLUDE
        #pragma target 3.5
        #include "Core.hlsl"
        #include "CloudShape.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        float4 _FE_CloudSize;   // the small picture's width and height, and one over each
        TEXTURE2D(_FE_CloudPicture); SAMPLER(sampler_FE_CloudPicture);

        struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
        Varyings Vert(uint id : SV_VertexID)
        {
            Varyings o;
            o.pos = GetFullScreenTriangleVertexPosition(id);
            o.uv = GetFullScreenTriangleTexCoord(id);
            return o;
        }
        // Not a unit vector: one metre along it is one metre deeper into the picture.
        float3 Ray(float2 uv)
        {
            return ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP) / _ProjectionParams.y;
        }
        float DepthAt(float2 uv) { return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); }
        ENDHLSL

        Pass
        {
            Name "March"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 _FE_CloudSteps; // steps, light steps, reach (m), how near they begin (m)

            float TwoLobes(float c) { return lerp(PhaseM(c), 1.0 / (4.0 * PI), 0.55); }

            float4 Frag(Varyings i) : SV_Target
            {
                float3 ray = Ray(i.uv);
                float len = length(ray);
                float3 d = ray / len;
                float stop = min(DepthAt(i.uv) * len, _FE_CloudSteps.z);
                float eye = _FE_Cam.z * 1000.0;
                float low = _FE_CloudLayer.x, high = low + _FE_CloudLayer.y;
                // Where the line of sight is between the bottom and the top of the layer, on a round Earth.
                float a = max((1.0 - d.y * d.y) / 12742000.0, 1e-9);
                float2 span;
                {
                    // height(t) = eye + d.y t + a t^2
                    float bl = d.y * d.y - 4.0 * a * (eye - low), bh = d.y * d.y - 4.0 * a * (eye - high);
                    if (eye < low)
                    {
                        span.x = (-d.y + sqrt(max(bl, 0.0))) / (2.0 * a);
                        span.y = (-d.y + sqrt(max(bh, 0.0))) / (2.0 * a);
                    }
                    else if (eye > high)
                    {
                        if (d.y >= 0.0 || bh <= 0.0) return float4(0, 0, 0, 1);
                        span.x = (-d.y - sqrt(bh)) / (2.0 * a);
                        span.y = bl > 0.0 ? (-d.y - sqrt(bl)) / (2.0 * a) : (-d.y + sqrt(bh)) / (2.0 * a);
                    }
                    else
                    {
                        span.x = 0.0;
                        span.y = d.y < 0.0 && bl > 0.0 ? (-d.y - sqrt(bl)) / (2.0 * a) : (-d.y + sqrt(max(bh, 0.0))) / (2.0 * a);
                    }
                }
                span.x = max(span.x, _FE_CloudSteps.w);
                span.y = min(span.y, stop);
                if (span.x >= span.y) return float4(0, 0, 0, 1);

                int steps = (int)_FE_CloudSteps.x;
                float3 sun = _FE_SunDir.xyz;
                float cosSun = dot(d, sun);
                float forward = TwoLobes(cosSun);
                // Each of 16 neighbours starts a sixteenth of a step further on, in an order that hides it; the
                // next pass takes the mean of the 16.
                uint2 px = (uint2)i.pos.xy & 3u;
                uint2 qx = px ^ px.yx;
                float grain = (((qx.x & 1u) << 3 | (px.y & 1u) << 2 | (qx.x & 2u) | (px.y & 2u) >> 1) + 0.5) / 16.0;

                float t = span.x, through = 1.0;
                float3 light = 0.0;
                float where_ = 0.0, weight = 0.0;
                // Never longer than all there is to see through, or the cockpit of an aircraft in a cloud fills with it.
                float fineStep = max((span.y - span.x) / steps, min(45.0, span.y - span.x));
                t += fineStep * grain;
                [loop] for (int k = 0; k < steps; k++)
                {
                    // Steps lengthen with distance, where detail is too small to see.
                    float dt = max(min(fineStep, 45.0 + t * 0.02), fineStep * 0.35 + t * 0.004);
                    if (t > span.y || through < 0.02) break;
                    float3 p = d * t;
                    float h = Height(p);
                    float dens = Density(p, h, t < 25000.0) * (1.0 - smoothstep(0.7, 1.0, t / _FE_CloudSteps.z));
                    if (dens > 0.0)
                    {
                        // Towards the sun, in lengthening strides.
                        float depth = 0.0, s = 45.0, at = 0.0;
                        int ln = (int)_FE_CloudSteps.y;
                        [loop] for (int j = 0; j < ln; j++)
                        {
                            float3 q = p + sun * (at + s * 0.5);
                            depth += Density(q, Height(q), false) * s;
                            at += s;
                            s *= 2.0;
                        }
                        // The very edge facing you is darker than just inside it.
                        float powder = 1.0 - 0.45 * exp(-dens * 160.0) * saturate(0.5 - cosSun * 0.5);
                        float3 l = CloudLight(depth, h, forward, powder);
                        float keep = exp(-dens * dt);
                        light += through * (1.0 - keep) * l;
                        where_ += through * (1.0 - keep) * t;
                        weight += through * (1.0 - keep);
                        through *= keep;
                    }
                    else dt *= 1.35;
                    t += dt;
                }
                if (weight > 0.0)
                {
                    float3 rel = d * (where_ / weight);
                    float3 clear = Clearness(rel);
                    light = light * clear + HazeLight(d) * (1.0 - clear) * weight;
                }
                return float4(light, through);
            }
            ENDHLSL
        }

        Pass
        {
            // The mean of 16 neighbours, leaving out those at another depth.
            Name "Smooth"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float2 own = (floor(i.uv * _FE_CloudSize.xy) + 0.5) * _FE_CloudSize.zw;
                float here = DepthAt(own);
                // Always itself: a mountain top one pixel high has no neighbour at its own depth.
                float4 sum = SAMPLE_TEXTURE2D_LOD(_FE_CloudPicture, sampler_FE_CloudPicture, own, 0) * 0.01; float w = 0.01;
                for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                {
                    float2 uv = clamp(i.uv + float2(x - 1.5, y - 1.5) * _FE_CloudSize.zw + _FE_CloudSize.zw * 0.01, _FE_CloudSize.zw * 0.5, 1.0 - _FE_CloudSize.zw * 0.5);
                    uv = (floor(uv * _FE_CloudSize.xy) + 0.5) * _FE_CloudSize.zw;
                    float there = DepthAt(uv);
                    float like = abs(here - there) < 0.35 * min(here, there) ? 1.0 : 0.0;
                    sum += SAMPLE_TEXTURE2D_LOD(_FE_CloudPicture, sampler_FE_CloudPicture, uv, 0) * like;
                    w += like;
                }
                return sum / w;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Lay"
            Blend One SrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // Each of the four nearest small pixels counts by how near its depth is to this one's, or
            // clouds would leave a rim round the aircraft.
            float4 Frag(Varyings i) : SV_Target
            {
                // The depths round this pixel too, so that the clouds stop at an edge as softly as the edge is drawn.
                float2 s = _ScreenSize.zw * 0.75;
                float4 here = float4(DepthAt(i.uv + float2(-s.x, -s.y * 0.4)), DepthAt(i.uv + float2(s.x * 0.4, -s.y)), DepthAt(i.uv + float2(s.x, s.y * 0.4)), DepthAt(i.uv + float2(-s.x * 0.4, s.y)));
                float2 g = i.uv * _FE_CloudSize.xy - 0.5;
                float2 b = floor(g), f = g - b;
                float4 c[4]; float4 like[4]; float4 w = 1e-6;
                for (int k = 0; k < 4; k++)
                {
                    float2 o = float2(k & 1, k >> 1);
                    float2 uv = clamp((b + o + 0.5) * _FE_CloudSize.zw, _FE_CloudSize.zw * 0.5, 1.0 - _FE_CloudSize.zw * 0.5);
                    float there = DepthAt(uv);
                    float2 bi = lerp(1.0 - f, f, o);
                    like[k] = (bi.x * bi.y + 0.002) / (0.02 + abs(here - there) / max(min(here, there), 1.0));
                    c[k] = SAMPLE_TEXTURE2D_LOD(_FE_CloudPicture, sampler_FE_CloudPicture, uv, 0);
                    w += like[k];
                }
                float4 sum = 0.0;
                for (int n = 0; n < 4; n++) sum += c[n] * dot(like[n] / w, 0.25);
                return sum;
            }
            ENDHLSL
        }
    }
}
