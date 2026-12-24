#ifndef FE_SCATTER
#define FE_SCATTER

// The air itself: sunlight scattered by molecules (Rayleigh), haze (Mie) and absorbed by ozone,
// after Hillaire, "A Scalable and Production Ready Sky and Atmosphere Rendering Technique" (2020).
// Kilometres here, not metres. FullEnvelope.Game.SkyLight has the same figures for the sun's colour.

#define FE_GROUND_KM 6371.0
#define FE_TOP_KM 6471.0

float4 _FE_Haze; // how much light haze stops per km at sea level, its scale height (km), extra rain haze per metre, unused

static const float3 FE_RAYLEIGH = float3(5.802, 13.558, 33.1) * 1e-3; // per km
static const float3 FE_OZONE = float3(0.650, 1.881, 0.085) * 1e-3;

struct AirAt { float3 scatterR; float scatterM; float3 extinction; };

AirAt SampleAir(float heightKm)
{
    AirAt a;
    float r = exp(-heightKm / 8.0);
    float m = exp(-heightKm / _FE_Haze.y);
    float o = max(0.0, 1.0 - abs(heightKm - 25.0) / 15.0);
    a.scatterR = FE_RAYLEIGH * r;
    a.scatterM = 0.9 * _FE_Haze.x * m;
    a.extinction = a.scatterR + _FE_Haze.x * m + FE_OZONE * o;
    return a;
}

float RaySphere(float3 o, float3 d, float radius)
{
    float b = dot(o, d);
    float c = dot(o, o) - radius * radius;
    float disc = b * b - c;
    if (disc < 0.0) return -1.0;
    float s = sqrt(disc);
    float t0 = -b - s, t1 = -b + s;
    return t0 >= 0.0 ? t0 : t1;
}

// The transmittance table: v is the height, u the cosine of the angle from straight up.
float2 TransmittanceUv(float radius, float mu)
{
    float H = sqrt(FE_TOP_KM * FE_TOP_KM - FE_GROUND_KM * FE_GROUND_KM);
    float rho = sqrt(max(0.0, radius * radius - FE_GROUND_KM * FE_GROUND_KM));
    float disc = radius * radius * (mu * mu - 1.0) + FE_TOP_KM * FE_TOP_KM;
    float d = max(0.0, -radius * mu + sqrt(max(disc, 0.0)));
    float dMin = FE_TOP_KM - radius;
    float dMax = rho + H;
    return float2((d - dMin) / (dMax - dMin), rho / H);
}

void UvToTransmittance(float2 uv, out float radius, out float mu)
{
    float H = sqrt(FE_TOP_KM * FE_TOP_KM - FE_GROUND_KM * FE_GROUND_KM);
    float rho = H * uv.y;
    radius = sqrt(rho * rho + FE_GROUND_KM * FE_GROUND_KM);
    float dMin = FE_TOP_KM - radius;
    float dMax = rho + H;
    float d = dMin + uv.x * (dMax - dMin);
    mu = d == 0.0 ? 1.0 : (H * H - rho * rho - d * d) / (2.0 * radius * d);
    mu = clamp(mu, -1.0, 1.0);
}

// The sky table: most of its rows lie near the horizon, where the colour changes fastest.
float2 SkyViewUv(float radius, float upCos, float azimuthCos)
{
    float vh = sqrt(max(0.0, radius * radius - FE_GROUND_KM * FE_GROUND_KM));
    float beta = acos(clamp(vh / radius, -1.0, 1.0));
    float zh = PI - beta;
    float a = acos(clamp(upCos, -1.0, 1.0));
    float v;
    if (a < zh)
    {
        float c = 1.0 - sqrt(max(0.0, 1.0 - a / zh));
        v = c * 0.5;
    }
    else
    {
        float c = sqrt(max(0.0, (a - zh) / max(beta, 1e-4)));
        v = c * 0.5 + 0.5;
    }
    return float2(sqrt(saturate(-azimuthCos * 0.5 + 0.5)), v);
}

void UvToSkyView(float2 uv, float radius, out float upCos, out float azimuthCos)
{
    float vh = sqrt(max(0.0, radius * radius - FE_GROUND_KM * FE_GROUND_KM));
    float beta = acos(clamp(vh / radius, -1.0, 1.0));
    float zh = PI - beta;
    if (uv.y < 0.5)
    {
        float c = 1.0 - 2.0 * uv.y;
        upCos = cos(zh * (1.0 - c * c));
    }
    else
    {
        float c = uv.y * 2.0 - 1.0;
        upCos = cos(zh + beta * c * c);
    }
    azimuthCos = -(uv.x * uv.x * 2.0 - 1.0);
}

float PhaseR(float c) { return 3.0 / (16.0 * PI) * (1.0 + c * c); }
float PhaseM(float c)
{
    const float g = 0.78;
    float k = 3.0 / (8.0 * PI) * (1.0 - g * g) / (2.0 + g * g);
    return k * (1.0 + c * c) / pow(max(1.0 + g * g - 2.0 * g * c, 1e-4), 1.5);
}

#endif
