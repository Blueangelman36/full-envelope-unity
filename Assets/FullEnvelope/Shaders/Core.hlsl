#ifndef FE_CORE
#define FE_CORE
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Noise.hlsl"
#include "Scatter.hlsl"

// Shared by everything drawn. The camera stands at the origin and the world moves round it, so
// positions are small numbers near the eye whatever the distance flown. Axes: x east, y up,
// z north. Metres. Light is linear; colours ported from the original app were chosen on screen
// and go through Paint() first.

TEXTURE2D(_FE_SkyView);     SAMPLER(sampler_FE_SkyView);
TEXTURE2D(_FE_AmbientMap);  SAMPLER(sampler_FE_AmbientMap);
TEXTURE2D(_FE_Noise);       SAMPLER(sampler_FE_Noise);
TEXTURE2D(_FE_Trees);       SAMPLER(sampler_FE_Trees);
TEXTURE2D(_FE_CloudMap);    SAMPLER(sampler_FE_CloudMap);

float4 _FE_SunDir;        // towards the sun
float4 _FE_SunIlluminance;
float4 _FE_Cam;           // east and north (m), height (km), time (s)
float4 _FE_Overcast;      // rgb the light of a closed layer of cloud, a how much of the sky it shuts
float4 _FE_CloudLayer;    // base (m), depth (m), drift east, drift north
float4 _FE_CloudLook;     // cover, how heavy (0-1), how much sun they stop, cirrus
float4 _FE_Flash;         // lightning: rgb light, a unused

float3 Paint(float3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }

float CamRadiusKm() { return FE_GROUND_KM + clamp(_FE_Cam.z, 0.002, 99.0); }

float3 SkyLutRaw(float3 d)
{
    float2 h = d.xz, s = _FE_SunDir.xz;
    float az = dot(h, s) / max(length(h) * length(s), 1e-5);
    return SAMPLE_TEXTURE2D_LOD(_FE_SkyView, sampler_FE_SkyView, SkyViewUv(CamRadiusKm(), d.y, az), 0).rgb;
}

float3 OvercastLight(float up) { return _FE_Overcast.rgb * (0.78 + 0.3 * saturate(up)) + _FE_Flash.rgb; }

/// The clear sky, or the cloud that shuts it off, without the sun's disc or any cloud of its own.
float3 SkyRadiance(float3 d)
{
    return lerp(SkyLutRaw(d) + _FE_Flash.rgb * 0.3, OvercastLight(d.y), _FE_Overcast.a);
}

float HorizonDip() { float r = CamRadiusKm(); return -sqrt(saturate(1.0 - FE_GROUND_KM * FE_GROUND_KM / (r * r))); }

/// The colour distance fades to: the sky low down, in the same compass direction.
float3 HazeLight(float3 dir)
{
    float dip = HorizonDip();
    float2 h = dir.xz / max(length(dir.xz), 1e-4);
    float y = dip + 0.012;
    float s = sqrt(1.0 - y * y);
    return SkyRadiance(float3(h.x * s, y, h.y * s));
}

/// How much air there is between the eye and rel, in metres of sea-level air, for a scale height.
float AirBetween(float3 rel, float scaleM)
{
    float k = rel.y / scaleM;
    float f = abs(k) > 0.001 ? (1.0 - exp(-clamp(k, -40.0, 40.0))) / k : 1.0 - 0.5 * k;
    return exp(-_FE_Cam.z * 1000.0 / scaleM) * length(rel) * max(f, 0.0);
}

float3 Clearness(float3 rel)
{
    float3 depth = FE_RAYLEIGH * 1e-3 * AirBetween(rel, 8000.0)
        + (_FE_Haze.x * 1e-3 + _FE_Haze.z) * AirBetween(rel, _FE_Haze.y * 1000.0);
    return exp(-depth);
}

float3 ApplyAir(float3 col, float3 rel)
{
    float3 t = Clearness(rel);
    return col * t + HazeLight(rel) * (1.0 - t);
}

/// Light from the sky and the ground on a surface facing n, over pi.
float3 Ambient(float3 n)
{
    float3 c = SAMPLE_TEXTURE2D_LOD(_FE_AmbientMap, sampler_FE_AmbientMap, float2(n.y * 0.5 + 0.5, 0.5), 0).rgb;
    // The eye takes much of the blue out of shade, and so do cameras.
    c = lerp(dot(c, float3(0.2126, 0.7152, 0.0722)), c, 0.62);
    return c + _FE_Flash.rgb * (0.4 + 0.3 * n.y);
}

/// How much of the sun gets through the clouds to a place: rel from the eye, height above the sea.
float SunThroughClouds(float3 rel, float height)
{
    float mid = _FE_CloudLayer.x + 150.0;
    float up = max(mid - height, 0.0) / max(_FE_SunDir.y, 0.12);
    float2 en = _FE_Cam.xy + rel.xz - _FE_CloudLayer.zw + _FE_SunDir.xz * up;
    float shade = SAMPLE_TEXTURE2D_LOD(_FE_CloudMap, sampler_FE_CloudMap, en / 32000.0, 1.0).a;
    return 1.0 - _FE_CloudLook.z * shade * (1.0 - smoothstep(mid - 300.0, mid + 400.0, height));
}

// Four smooth noises at once, in patches one unit across, from a 240 x 240 table of random numbers.
float4 tnoise(float2 q)
{
    float2 i = floor(q);
    float2 f = q - i;
    f = f * f * (3.0 - 2.0 * f);
    return SAMPLE_TEXTURE2D_LOD(_FE_Noise, sampler_FE_Noise, (i + f + 0.5) / 240.0, 0);
}

/// The Earth curves away: how much lower a place is drawn.
float3 Curve(float3 rel) { rel.y -= dot(rel.xz, rel.xz) / 12742000.0; return rel; }

/// The sun's direct light on something at rel, with shadows from clouds and from everything solid near by.
Light SunAt(float3 rel, float height)
{
    #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
    Light l = GetMainLight(TransformWorldToShadowCoord(rel));
    float fade = GetMainLightShadowFade(rel);
    l.shadowAttenuation = lerp(l.shadowAttenuation, 1.0, fade);
    #else
    Light l = GetMainLight();
    l.shadowAttenuation = 1.0;
    #endif
    l.color *= SunThroughClouds(rel, height);
    return l;
}

// GGX, as the usual cheap product of distribution and visibility.
float SpecularGgx(float3 n, float3 v, float3 l, float rough)
{
    float3 h = normalize(l + v);
    float nh = saturate(dot(n, h)), lh = saturate(dot(l, h));
    float a = max(rough * rough, 0.002);
    float a2 = a * a;
    float d = nh * nh * (a2 - 1.0) + 1.0;
    return a2 / (d * d * max(0.1, lh * lh) * (a * 4.0 + 2.0));
}

/// What a surface mirrors: the sky, or the ground below the horizon; softer the rougher it is.
float3 Mirrored(float3 d, float rough)
{
    float soft = 0.02 + rough * 0.6;
    float k = smoothstep(-soft, soft, d.y);
    float3 sky = SkyRadiance(normalize(float3(d.x, max(d.y, 0.01 + rough * 0.25), d.z)));
    float3 ground = Ambient(float3(0, -1, 0));
    float3 far = HazeLight(d);
    ground = lerp(far, ground, smoothstep(0.0, 0.35, -d.y));
    return lerp(ground, sky, k);
}

float Dither(float2 px) { return (frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715)))) - 0.5) / 255.0; }

#endif
