#ifndef FE_TERRAIN_HEIGHT
#define FE_TERRAIN_HEIGHT
#include "Noise.hlsl"

// The terrain height function: a copy of FullEnvelope.Sim.Terrain, which the wheels stand on.
// Change both together. p = (east, north), metres.

float DistanceToRunway(float2 p) { return length(float2(p.x, p.y - clamp(p.y, 0.0, 3000.0))); }

float MountainRegion(float2 p, float d)
{
    float anchor = 1.0 - smoothstep(15000.0, 45000.0, length(p - float2(25000.0, 55000.0)));
    float random = smoothstep(0.52, 0.78, ValueNoise(p / 38000.0 + float2(5.2, 1.3)));
    return max(random, anchor) * smoothstep(30000.0, 45000.0, d);
}

float LakeMask(float2 p) { return smoothstep(0.75, 0.79, ValueNoise(p / 4800.0 + float2(41.3, 17.9))); }

// s: the spacing of the grid that asks. Detail too fine for it fades to its average.
float TerrainHeight(float2 p, float s)
{
    float d = DistanceToRunway(p);
    float flatK = smoothstep(5000.0, 14000.0, d);
    if (flatK <= 0.0) return 0.0;
    float base = ValueNoise(p / 11000.0 + float2(3.7, 9.1));
    float hill = 0.0;
    float amp = 0.5;
    float wl = 2400.0;
    int i;
    for (i = 0; i < 4; i++)
    {
        float n = ValueNoise(p / wl + float2(i * 7.31, i * 3.17));
        hill += amp * (0.5 + (n - 0.5) * smoothstep(3.0 * s, 6.0 * s, wl));
        amp *= 0.5;
        wl *= 0.5;
    }
    hill /= 0.9375;
    float land = 25.0 + 420.0 * base * hill * hill;
    float mreg = MountainRegion(p, d);
    float mtn = 0.0;
    if (mreg > 0.0)
    {
        float ridge = 0.0;
        amp = 0.5;
        wl = 9000.0;
        for (i = 0; i < 5; i++)
        {
            float n = ValueNoise(p / wl + float2(i * 5.13 + 11.0, i * 9.71));
            float r = 1.0 - abs(2.0 * n - 1.0);
            ridge += amp * (0.33 + (r * r - 0.33) * smoothstep(3.0 * s, 6.0 * s, wl));
            amp *= 0.5;
            wl *= 0.5;
        }
        ridge /= 0.96875;
        mtn = mreg * mreg * (500.0 + 3000.0 * ridge * ridge);
    }
    float lake = LakeMask(p) * (1.0 - mreg);
    return flatK * (land + mtn) * (1.0 - lake);
}

#endif
