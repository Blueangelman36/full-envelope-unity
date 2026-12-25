// Everything built: aircraft, houses, towers. Colour comes with the vertices; the fourth channel is
// gloss: 0 a lamp, otherwise 1/255 matt to 1 glass. On the aircraft, gloss 0.25-0.35 marks the skin,
// which gets panel lines, rivets, camouflage and grime worked out from its place on the model.
Shader "FullEnvelope/Solid"
{
    Properties
    {
        _Detail ("Aircraft skin", Float) = 0
        _Skin ("Panel size, sweep, gloss, wear", Vector) = (1.4, 0.8, 0.35, 1)
        _TwoGreys ("Two greys", Float) = 0
        _Curved ("Follows the curve of the Earth", Float) = 0
        _Lamps ("Lamp brightness", Float) = 6
        _Late ("Drawn after the clouds, so hidden by them here", Float) = 0
        _Indoors ("Inside a cockpit: how much daylight gets in", Float) = 0
        [HideInInspector] _Src ("Src", Float) = 1
        [HideInInspector] _Dst ("Dst", Float) = 0
        [HideInInspector] _ZW ("ZWrite", Float) = 1
        [HideInInspector] _Glass ("See-through", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry-10" }
        HLSLINCLUDE
        #pragma target 3.5
        #include "Core.hlsl"
        #include "CloudShape.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Skin;
        float _Detail, _TwoGreys, _Curved, _Lamps, _Src, _Dst, _ZW, _Glass, _Late, _Indoors;
        CBUFFER_END
        struct Attributes { float3 pos : POSITION; float3 normal : NORMAL; float4 colour : COLOR; };
        float3 Where(float3 p)
        {
            float3 rel = TransformObjectToWorld(p);
            return _Curved > 0.5 ? Curve(rel) : rel;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend [_Src] [_Dst]
            ZWrite [_ZW]
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 rel : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 local : TEXCOORD2;
                float3 localN : TEXCOORD3;
                float4 cloud : TEXCOORD4; // light of the cloud between here and the eye, and how much gets through it
                float4 colour : COLOR;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.rel = Where(i.pos);
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.local = i.pos;
                o.localN = i.normal;
                o.colour = i.colour;
                o.pos = mul(UNITY_MATRIX_VP, float4(o.rel, 1.0));
                o.cloud = _Late > 0.5 ? Mist(o.rel) : float4(0.0, 0.0, 0.0, 1.0);
                return o;
            }

            // Panels of uneven size: x the panel's number, y how dark the line here is, z a signed
            // distance from the line in metres. Never thinner than a pixel, but fainter instead.
            float3 Panel(float coord, float size, float seed, float px)
            {
                float c = coord / size;
                float i = floor(c);
                float a = i + 0.33 * Lattice(int2((int)i, (int)seed));
                float b = i + 1.0 + 0.33 * Lattice(int2((int)i + 1, (int)seed));
                float n = c < a ? i - 1.0 : i;
                float da = (c - a) * size, db = (c - b) * size;
                float s = abs(da) < abs(db) ? da : db;
                float d = abs(s);
                return float3(n, (1.0 - smoothstep(0.006, 0.006 + px, d)) * min(1.0, 0.013 / px), s);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float3 shown = i.colour.rgb;
                float gloss = i.colour.a;
                if (gloss < 0.002)
                {
                    float3 lamp = Paint(shown) * _Lamps;
                    return float4(ApplyAir(lamp, i.rel) * i.cloud.a + i.cloud.rgb, 1.0);
                }
                gloss = (gloss * 255.0 - 1.0) / 254.0;
                float3 n = normalize(i.normal);
                float3 v = normalize(-i.rel);
                // Which side is seen comes from the shape itself: going from the models' right-handed axes to
                // Unity's left-handed ones turns every triangle round, so SV_IsFrontFace would say the opposite.
                float3 flat_ = normalize(cross(ddy(i.rel), ddx(i.rel)));
                if (dot(flat_, v) < 0.0) flat_ = -flat_;
                if (dot(n, flat_) < -0.05) n = -n;
                float metal = 0.0;
                float rough = lerp(0.85, 0.08, saturate(gloss));

                if (_Detail > 0.5 && gloss > 0.245 && gloss < 0.355)
                {
                    // Body axes from Unity's: x forward is z here, y right is x, z down is -y.
                    float3 lp = float3(i.local.z, i.local.x, -i.local.y);
                    float3 lnS = normalize(float3(i.localN.z, i.localN.x, -i.localN.y));
                    float3 ln = abs(lnS);
                    bool wing = gloss > 0.295;
                    bool level = ln.z > ln.y;
                    float across = level ? lp.y : lp.z;
                    float back = lp.x + (wing ? _Skin.y * (level ? abs(lp.y) : -0.8 * lp.z) : 0.0);
                    float size = _Skin.x * (wing ? 0.8 : 1.0);
                    float px = max(length(fwidth(lp)), 0.0008);
                    float3 p1 = wing ? Panel(across, size * 1.2, 3.0, px) : Panel(back, size, 5.0, px);
                    float3 p2 = wing ? Panel(back, size * 1.4, 7.0 + p1.x, px) : Panel(across, size * 0.8, 9.0 + p1.x, px);
                    float keep = step(0.33, Lattice(int2((int)p1.x, (int)p2.x * 7 + 3)));
                    float lines = max(p1.y, p2.y * keep);
                    float tone = Lattice(int2((int)p1.x * 3 + 11, keep > 0.5 ? (int)p2.x : 0)) - 0.5;
                    if (_TwoGreys > 0.5)
                    {
                        float2 q = (level ? lp.xy : lp.xz + float2(3.0, 9.0)) * float2(0.34, 0.42);
                        float patches = ValueNoise(q + 40.0) + 0.35 * ValueNoise(q * 2.3 + 90.0);
                        shown *= lerp(1.0, 0.70, smoothstep(0.62, 0.74, patches));
                    }
                    // Grime drawn out along the airflow, stains that start at the joints, and paint
                    // that has weathered unevenly from panel to panel.
                    float streaks = ValueNoise(float2(lp.x * 0.22 + 60.0, across * 3.1 + 60.0));
                    float fine = ValueNoise(float2(lp.x * 0.9 + 20.0, across * 13.0 + 160.0));
                    float blotch = ValueNoise(lp.xy * 0.45 + lp.z * 0.3 + 80.0);
                    float worn = (streaks - 0.5) * 0.13 + (fine - 0.5) * 0.07 * (1.0 - smoothstep(0.02, 0.15, px)) + (blotch - 0.5) * 0.12 + tone * 0.09;
                    // Dirt gathers just behind a joint.
                    float behind = saturate(1.0 - abs(p1.z + 0.05) / 0.10) * (wing ? 0.0 : 1.0) + saturate(1.0 - abs(p2.z + 0.05) / 0.10) * keep * (wing ? 1.0 : 0.0);
                    shown *= (1.0 + worn * _Skin.w) * (1.0 - 0.34 * lines) * (1.0 - 0.07 * behind * _Skin.w);
                    // Rivets in a row beside each joint, close to.
                    if (px < 0.008)
                    {
                        float along = wing ? across : back;
                        float r = length(float2(frac(along / 0.055) - 0.5, (abs(wing ? p2.z : p1.z) - 0.030) / 0.055));
                        shown *= 1.0 - 0.20 * smoothstep(0.17, 0.10, r) * (1.0 - smoothstep(0.003, 0.008, px));
                    }
                    // Metal sheet between frames is never quite flat, and no two panels lie at quite the same
                    // angle: it shows in what they mirror. At a joint each sheet's edge turns down into the gap.
                    float close = 1.0 - smoothstep(0.01, 0.12, px);
                    float3 bent = (float3(ValueNoise(lp.xy * 2.2 + 11.0), ValueNoise(lp.yx * 2.2 + 31.0), ValueNoise(lp.xz * 2.2 + 71.0)) - 0.5) * 0.016 * close;
                    bent += (float3(Lattice(int2((int)p1.x + 3, (int)p2.x + 17)), Lattice(int2((int)p1.x + 29, (int)p2.x + 5)), Lattice(int2((int)p1.x + 43, (int)p2.x + 61))) - 0.5) * 0.022 * _Skin.w;
                    float2 lip = float2(p1.z, p2.z);
                    lip = sign(lip) * (1.0 - smoothstep(0.004, 0.022 + px, abs(lip))) * float2(1.0, keep) * -0.30 * saturate(0.012 / px);
                    float3 out1 = level ? float3(0.0, 1.0, 0.0) : float3(0.0, 0.0, 1.0);
                    bent += wing ? out1 * lip.x + float3(lip.y, 0.0, 0.0) : float3(lip.x, 0.0, 0.0) + out1 * lip.y;
                    n = normalize(n + TransformObjectToWorldDir(float3(bent.y, -bent.z, bent.x), false));
                    rough = saturate(lerp(0.78, 0.22, _Skin.z) + (blotch - 0.5) * 0.16 + (tone * 0.10) + 0.12 * lines);
                    metal = 0.12 * _Skin.z;
                }

                float3 albedo = Paint(saturate(shown));
                Light sun = SunAt(i.rel, _FE_Cam.z * 1000.0 + i.rel.y);
                float nl = saturate(dot(n, sun.direction));
                float lit = sun.shadowAttenuation;
                float nv = saturate(dot(n, v));
                float3 r = reflect(-v, n);
                bool glass = gloss > 0.95;
                float3 f0 = lerp(0.04, albedo, metal);
                float3 fres = f0 + (max(1.0 - rough, f0) - f0) * pow(1.0 - nv, 5.0);
                float3 around = Ambient(n);
                float3 mirror = Mirrored(r, rough);
                // In a cockpit the walls are what is mirrored, and half the sky is behind them.
                if (_Indoors > 0.5) { around = dot(around, 0.333) * float3(0.62, 0.62, 0.64) * _Indoors; mirror = around * 0.4; }
                float3 spec = min(SpecularGgx(n, v, sun.direction, rough), 60.0) * f0;
                float3 col;
                float alpha = 1.0;
                if (glass)
                {
                    float f = 0.05 + 0.95 * pow(1.0 - nv, 5.0);
                    col = albedo * 0.25 * (sun.color * nl * lit + Ambient(n)) + mirror * f + sun.color * nl * lit * spec;
                    alpha = _Glass > 0.5 ? saturate(lerp(0.32, 1.0, f) + dot(sun.color * nl * lit * spec, 0.2)) : 1.0;
                    if (_Glass > 0.5) col /= max(alpha, 0.3) ;
                    else col += albedo * 0.2 * Ambient(n);
                }
                else
                {
                    col = albedo * (1.0 - metal) * (sun.color * nl * lit + around) + sun.color * nl * lit * spec + mirror * fres;
                }
                return float4(ApplyAir(col, i.rel) * i.cloud.a + i.cloud.rgb, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull Off ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(Attributes i) : SV_POSITION
            {
                float3 w = Where(i.pos);
                float3 n = TransformObjectToWorldNormal(i.normal);
                float4 p = TransformWorldToHClip(ApplyShadowBias(w, n, _LightDirection));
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
            Cull Off ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(Attributes i) : SV_POSITION { return mul(UNITY_MATRIX_VP, float4(Where(i.pos), 1.0)); }
            float Frag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }
    }
}
