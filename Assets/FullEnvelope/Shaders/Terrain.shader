// The ground: one square ring of a set of nested grids round the camera, each twice as coarse as
// the one inside it. Heights come from TerrainHeight() at every vertex, so they are the heights the
// wheels stand on. Finer grids draw first and mark the stencil; coarser ones fill in round them.
Shader "FullEnvelope/Terrain"
{
    Properties { [HideInInspector] _Ref ("Stencil", Float) = 1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #pragma target 3.5
        #include "Core.hlsl"
        #include "TerrainHeight.hlsl"

        // One of each per grid: see Ground.Draw.
        float4 _Centre;   // the middle of this grid from the camera, east and north; and in the world, east and north
        float4 _Wrap;     // the same place wrapped at 48 km (x east, y south), spacing, unused

        struct Attributes { float3 grid : POSITION; };

        float3 Place(float2 grid, out float2 en, out float h)
        {
            float2 local = grid * _Wrap.z;
            en = _Centre.zw + local;
            h = TerrainHeight(en, _Wrap.z);
            float2 rel = _Centre.xy + local;
            return Curve(float3(rel.x, h - _FE_Cam.z * 1000.0, rel.y));
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Stencil { Ref [_Ref] Comp GEqual Pass Replace }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "GroundColour.hlsl"

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 rel : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 wrapWorld : TEXCOORD2;
                float4 more : TEXCOORD3; // height, mountains, bend
            };

            float2 Bend(float2 p)
            {
                float2 q = p / 2400.0;
                return float2(ValueNoise(q + 311.0), ValueNoise(q + 157.0)) - 0.5;
            }

            Varyings Vert(Attributes i)
            {
                Varyings o;
                float2 en; float h;
                o.rel = Place(i.grid.xz, en, h);
                float s = _Wrap.z;
                float he = TerrainHeight(en + float2(s, 0), s);
                float hn = TerrainHeight(en + float2(0, s), s);
                o.normal = normalize(float3(-(he - h) / s, 1.0, -(hn - h) / s));
                o.wrapWorld = float4(_Wrap.xy + float2(i.grid.x, -i.grid.z) * s, en);
                o.more = float4(h, MountainRegion(en, DistanceToRunway(en)), Bend(float2(en.x, -en.y)) * 460.0);
                o.pos = mul(UNITY_MATRIX_VP, float4(o.rel, 1.0));
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                Ground g = GroundAt(i.wrapWorld.xy, i.wrapWorld.zw, normalize(i.normal), i.more.x, i.more.y, i.more.zw);
                float3 v = normalize(-i.rel);
                Light sun = SunAt(i.rel, i.more.x);
                float lit = sun.shadowAttenuation;
                float3 l = sun.direction;
                float nl = saturate(dot(g.normal, l));
                // Woods and crops let some light through and shade themselves.
                float soft = lerp(nl, saturate((dot(g.normal, l) + 0.25) / 1.25) * 0.85, g.trees);
                float3 col = g.albedo * (sun.color * soft * lit + Ambient(g.normal) * lerp(1.0, 0.75, g.trees));
                // Grass and leaves shine a little against the light.
                float grazing = pow(1.0 - saturate(dot(g.normal, v)), 4.0) * saturate(dot(-v, l) * 0.5 + 0.5);
                col += g.albedo * sun.color * lit * nl * grazing * 0.5 * (1.0 - g.snow);
                col += sun.color * lit * nl * SpecularGgx(g.normal, v, l, lerp(0.75, 0.45, g.snow)) * 0.02 * (1.0 + g.snow);

                if (g.water > 0.0)
                {
                    float3 wn = g.waterNormal;
                    float3 r = reflect(-v, wn);
                    r.y = abs(r.y) + 0.002;
                    r = normalize(r);
                    float fres = 0.02 + 0.98 * pow(1.0 - saturate(dot(wn, v)), 5.0) * (1.0 - 0.35 * g.breeze);
                    float3 water = g.waterBody * (Ambient(float3(0, 1, 0)) + sun.color * 0.5 * saturate(l.y) * lit);
                    water = lerp(water, SkyRadiance(r), fres);
                    water += sun.color * lit * SpecularGgx(wn, v, l, lerp(0.10, 0.24, g.breeze)) * 0.025 * saturate(l.y * 8.0);
                    col = lerp(col, water, g.water);
                }
                return float4(ApplyAir(col, i.rel), 1.0);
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
            float4 Vert(Attributes i) : SV_POSITION
            {
                float2 en; float h;
                return mul(UNITY_MATRIX_VP, float4(Place(i.grid.xz, en, h), 1.0));
            }
            float Frag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }
    }
}
