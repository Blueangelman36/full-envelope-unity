#ifndef FE_NOISE
#define FE_NOISE

// Noise. ValueNoise() is the integer-hashed noise the terrain is made of; it must match
// FullEnvelope.Sim.Terrain.Noise() exactly. fnoise() is a cheaper float hash for surface
// patterns, where agreement with the CPU doesn't matter.

uint HashI(int2 c)
{
    uint h = (uint)(c.x + 65536) * 0x8da6b343u ^ (uint)(c.y + 65536) * 0xd8163841u;
    h = (h ^ (h >> 13)) * 0x85ebca6bu;
    h ^= h >> 16;
    return h;
}

float Lattice(int2 c) { return (float)(HashI(c) & 0xffffffu) / 16777215.0; }

float ValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    float2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    int2 c = int2(i);
    float a = Lattice(c);
    float b = Lattice(c + int2(1, 0));
    float cc = Lattice(c + int2(0, 1));
    float d = Lattice(c + int2(1, 1));
    float ab = a + (b - a) * u.x;
    float cd = cc + (d - cc) * u.x;
    return ab + (cd - ab) * u.y;
}

float fhash(float2 p)
{
    float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float fnoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = fhash(i);
    float b = fhash(i + float2(1.0, 0.0));
    float c = fhash(i + float2(0.0, 1.0));
    float d = fhash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// GLSL's mod: the result has the sign of b.
float2 fmod2(float2 a, float b) { return a - b * floor(a / b); }
float fmod1(float a, float b) { return a - b * floor(a / b); }

#endif
