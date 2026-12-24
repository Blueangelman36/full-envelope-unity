// Where there is cloud, and how thick. Used to draw the clouds, and to hide the aircraft in one.
#ifndef FE_CLOUD_SHAPE
#define FE_CLOUD_SHAPE
TEXTURE3D(_FE_CloudNoise); SAMPLER(sampler_FE_CloudNoise);

/// Metres above the sea of a place, p from the eye.
float Height(float3 p) { return _FE_Cam.z * 1000.0 + p.y + dot(p.xz, p.xz) / 12742000.0; }

float Density(float3 p, float height, bool fine)
{
    float base = _FE_CloudLayer.x, deep = _FE_CloudLayer.y;
    float2 en = (_FE_Cam.xy + p.xz - _FE_CloudLayer.zw) / 32000.0;
    float4 map = SAMPLE_TEXTURE2D_LOD(_FE_CloudMap, sampler_FE_CloudMap, en, 0);
    float3 q = float3(en.x * 32000.0, height, en.y * 32000.0);
    float tower = 0.0;
    float v = (height - base) / deep;
    if (v < 0.0 || v > 1.0) return 0.0;
    if (deep > 5000.0)
    {
        // A storm: a tower that bulges as it climbs, and spreads into an anvil where the air stops rising.
        float3 bulge = SAMPLE_TEXTURE3D_LOD(_FE_CloudNoise, sampler_FE_CloudNoise, q / 9000.0, 0).r - 0.5;
        float2 aside = float2(bulge.x, SAMPLE_TEXTURE3D_LOD(_FE_CloudNoise, sampler_FE_CloudNoise, q.zyx / 7000.0 + 0.5, 0).r - 0.5) * (0.4 + v) * 0.10;
        float storm = SAMPLE_TEXTURE2D_LOD(_FE_CloudMap, sampler_FE_CloudMap, en + aside, 0).b;
        float edge = lerp(0.40, 0.10, smoothstep(0.66, 0.86, v)) + 0.12 * smoothstep(0.0, 0.5, v) * (1.0 - smoothstep(0.5, 0.7, v));
        tower = saturate((storm - edge) * 3.2) * (1.0 - smoothstep(0.88 + 0.12 * storm, 1.0, v)) * smoothstep(0.0, 0.02, v);
    }
    float hh = (height - base) / max(deep * map.g, 60.0);
    // Flat underneath, heaped on top. It thins towards the top and the sides over a few hundred
    // metres, which gives the noise room to cut heaps out of it.
    float heap = hh < 1.0 ? saturate(map.r * 1.5) * smoothstep(0.0, 0.06, hh) * (1.0 - hh * hh) : 0.0;
    float shape = max(heap, tower);
    if (shape <= 0.003) return 0.0;
    float big = tower > heap ? 1.0 : 0.0;
    q.xz -= _FE_Cam.w * float2(1.5, 0.8);
    float n = SAMPLE_TEXTURE3D_LOD(_FE_CloudNoise, sampler_FE_CloudNoise, q / lerp(1600.0, 3600.0, big), 0).r;
    if (fine) n = n * 0.68 + 0.32 * SAMPLE_TEXTURE3D_LOD(_FE_CloudNoise, sampler_FE_CloudNoise, q / lerp(400.0, 900.0, big) + 0.37, 0).r;
    float d = shape - (1.0 - n) * lerp(1.05 * (0.65 + 0.35 * saturate(hh)), 0.90, big);
    return saturate(d * 4.5) * lerp(0.032, 0.045, big);
}

/// The light a piece of cloud sends to the eye. depth: how much cloud the sunlight came through to it, h its
/// height above the sea; forward: how much more of it goes this way than evenly; powder: 1, less at an edge.
float3 CloudLight(float depth, float h, float forward, float powder)
{
    // One scattering dies away fast; light that has bounced many times goes much further.
    float hh = saturate((h - _FE_CloudLayer.x) / _FE_CloudLayer.y);
    float beer = exp(-depth) * forward * 4.0 * PI * 0.55 + exp(-depth * 0.22) * 0.55 + exp(-depth * 0.05) * 0.16;
    float3 above = Ambient(float3(0, 1, 0)), below = Ambient(float3(0, -1, 0));
    float3 l = _MainLightColor.rgb * beer * powder * 0.80 + lerp(below * 0.75, above, 0.35 + 0.65 * hh) * 0.72;
    return l * (1.0 - 0.45 * _FE_CloudLook.y) + _FE_Flash.rgb;
}

/// The cloud between the eye and something near: rgb its light, a how much gets through it. For what is
/// drawn after the clouds. Costs nothing unless the eye is in the layer.
float4 Mist(float3 rel)
{
    float up = _FE_Cam.z * 1000.0 - _FE_CloudLayer.x;
    if (up < -200.0 || up > _FE_CloudLayer.y + 200.0) return float4(0.0, 0.0, 0.0, 1.0);
    float depth = 0.0;
    for (int k = 0; k < 3; k++) { float3 p = rel * ((k + 0.5) / 3.0); depth += Density(p, Height(p), true); }
    if (depth <= 0.0) return float4(0.0, 0.0, 0.0, 1.0);
    float a = exp(-depth * length(rel) / 3.0);
    // The same strides towards the sun as the clouds themselves take, from the eye: it is near enough.
    float over = 0.0, s = 45.0, at = 0.0;
    for (int j = 0; j < 6; j++) { float3 q = _FE_SunDir.xyz * (at + s * 0.5); over += Density(q, Height(q), false) * s; at += s; s *= 2.0; }
    float forward = lerp(PhaseM(dot(normalize(rel), _FE_SunDir.xyz)), 1.0 / (4.0 * PI), 0.55);
    return float4((1.0 - a) * CloudLight(over, _FE_Cam.z * 1000.0, forward, 1.0), a);
}
#endif
