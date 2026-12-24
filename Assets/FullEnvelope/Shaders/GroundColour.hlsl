#ifndef FE_GROUND_COLOUR
#define FE_GROUND_COLOUR

// What the ground is made of at a place: fields, hedges, roads, villages, woods, rock, snow, water.
// Colours here are as chosen on screen; GroundAt() turns them into light at the end.
//
// p is metres east and SOUTH, wrapped at 48 km to keep it exact, for patterns too fine for the
// world position (whose steps reach 6 cm at 1,000 km). What is drawn from it must look the same
// 48 km on: fields 400 m and roads 2,400 m (field numbers taken mod 120), crop rows 5 m, noise in
// patches of 25, 20, 12.5 and 5 m, and the 240 m square of treetops. Everything broader uses the
// world position. The wood noise is copied in Woods.cs, which plants the trees: change both.

struct Ground
{
    float3 albedo, normal, waterNormal, waterBody;
    float trees, snow, water, breeze;
};

float3 FieldColour(float k)
{
    if (k < 0.24) return float3(0.330, 0.400, 0.225); // pasture
    if (k < 0.42) return float3(0.300, 0.370, 0.205); // roots and maize
    if (k < 0.57) return float3(0.375, 0.425, 0.255); // hay meadow
    if (k < 0.70) return float3(0.500, 0.475, 0.340); // ripe wheat
    if (k < 0.81) return float3(0.455, 0.435, 0.325); // stubble
    if (k < 0.88) return float3(0.395, 0.350, 0.285); // ploughed
    if (k < 0.96) return float3(0.415, 0.425, 0.290); // set aside
    return float3(0.530, 0.510, 0.320);
}

// Noise laid on a steep slope: along it one way and up it the other.
float4 OnFace(float2 h, float up, float across, float2 size)
{
    return lerp(tnoise(float2(h.x, up) / size), tnoise(float2(h.y, up) / size), across);
}

Ground GroundAt(float2 p, float2 world, float3 normal, float height, float mreg, float2 bend)
{
    // The normal is worked with in the pattern's axes: x east, y up, z south.
    float3 vn = float3(normal.x, normal.y, -normal.z);
    float3 n = vn;
    float3 sun = float3(_FE_SunDir.x, _FE_SunDir.y, -_FE_SunDir.z);
    float px = max(length(ddx(p)), length(ddy(p)));
    float slope = 1.0 - n.y;
    float dRun = DistanceToRunway(world);
    float2 land = world;
    float lake = LakeMask(world) * (1.0 - mreg) * smoothstep(5000.0, 6500.0, dRun);

    // Fields. Where a pixel covers a good part of one, only their average colour.
    float3 col = float3(0.398, 0.430, 0.260);
    float4 trees = SAMPLE_TEXTURE2D(_FE_Trees, sampler_FE_Trees, p / 240.0);
    float treeK = 0.0;
    float fieldWood = 0.0;
    float road = 0.0;
    float relief = 0.0;
    float fieldVis = 1.0 - smoothstep(70.0, 320.0, px);
    if (fieldVis > 0.0)
    {
        float2 w = p + bend;
        float strip = fmod1(floor(w.y / 400.0), 120.0);
        float2 cellF = float2(w.x / 400.0 + fhash(float2(strip, 3.0)), w.y / 400.0);
        float2 f = frac(cellF);
        float2 cell = fmod2(floor(cellF), 120.0);
        bool alongX = fhash(cell + 17.0) > 0.5;
        float split = 0.3 + 0.4 * fhash(cell + 31.0);
        float a = alongX ? f.x : f.y;
        float b = alongX ? f.y : f.x;
        // Boundaries run askew: the first across the cell, the second across what that left.
        float cut = split + (fhash(cell + 23.0) - 0.5) * 0.36 * (b - 0.5);
        float side = step(cut, a);
        float h = fhash(cell + 43.0 + side * 7.0);
        float split2 = 0.32 + 0.5 * h;
        bool again = h < 0.72;
        split2 += (fhash(cell + 57.0 + side * 3.0) - 0.5) * 0.36 * (a - 0.5);
        float side2 = again ? step(split2, b) : 0.0;
        float kind = fhash(cell * 1.37 + side * 13.1 + side2 * 5.7 + 5.0);
        float3 field = FieldColour(kind) * (0.90 + 0.20 * tnoise(land / 120.0 + floor(kind * 40.0)).x);
        // No two fields of a crop are the same green, and wetter and drier ground shows inside each.
        field *= 1.0 + float3(0.16, 0.10, 0.14) * (frac(kind * float3(53.0, 89.0, 37.0)) - 0.5);
        float damp = tnoise(land / 47.0).y - 0.5 + 0.7 * (tnoise(land / 150.0).z - 0.5);
        field *= 1.0 + float3(0.26, 0.20, 0.24) * damp * (1.0 - smoothstep(15.0, 60.0, px));
        bool level = frac(kind * 17.0) > 0.5;
        if (px < 10.0)
        {
            // Drawn out the way the field is worked, and the wheel tracks every sprayer leaves.
            float2 way = float2(land.x, -land.y) + bend;
            if (level) way = way.yx;
            field *= 1.0 + 0.20 * (tnoise(way / float2(7.0, 190.0)).w - 0.5) * (1.0 - smoothstep(3.0, 10.0, px));
            if (px < 2.5 && kind > 0.24 && kind < 0.81)
            {
                float t = abs(frac((level ? w.y : w.x) / 24.0) * 24.0 - 12.0);
                float tracks = 1.0 - smoothstep(0.22, 0.22 + px, abs(t - 1.0));
                field *= 1.0 - 0.30 * tracks * min(1.0, 0.45 / px) * (1.0 - smoothstep(1.2, 2.5, px));
            }
        }

        if (px < 1.5 && kind > 0.42 && kind < 0.88)
        {
            float across = level ? w.y : w.x;
            float rows = sin(across * 1.2566371);
            float k = 1.0 - smoothstep(0.5, 1.5, px);
            field *= 1.0 + rows * 0.09 * k;
            relief = cos(across * 1.2566371) * 0.10 * k;
        }

        float e = min(min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y)), abs(a - cut)) * 400.0;
        if (again) e = min(e, abs(b - split2) * 400.0);
        // A rough margin nobody mows, then the hedge.
        float margin = (1.0 - smoothstep(4.5 - px, 4.5 + px, e)) * (1.0 - smoothstep(3.0, 12.0, px));
        field = lerp(field, float3(0.40, 0.41, 0.26), margin * 0.6);
        float hedge = (1.0 - smoothstep(2.0 - px, 2.0 + px, e)) * (1.0 - smoothstep(12.0, 50.0, px));
        field = lerp(field, float3(0.15, 0.21, 0.11), hedge * 0.75);
        if (px < 9.0 && e < 13.0)
        {
            float crown = tnoise(p / 20.0).x + 0.5 * tnoise(land / 60.0).y;
            crown = smoothstep(0.82, 0.90, crown - 0.03 * max(e - 3.0, 0.0)) * (1.0 - smoothstep(4.0, 9.0, px));
            field = lerp(field, float3(0.13, 0.20, 0.10) * lerp(0.35, 1.65, trees.b), crown);
            treeK = crown;
        }
        field *= 1.0 - 0.05 * smoothstep(12.0, 50.0, px);
        col = lerp(col, field, fieldVis);
        fieldWood = step(0.965, fhash(cell + 7.7)) * fieldVis;

        float2 rr = abs(frac((w + 1200.0) / 2400.0) - 0.5) * 2400.0;
        road = (1.0 - smoothstep(3.0, 3.0 + max(px * 1.5, 0.5), min(rr.x, rr.y))) * (1.0 - smoothstep(25.0, 80.0, px));
    }

    // Woods: ragged patches, more of them on slopes, and the odd whole field.
    float wn = 0.5 * tnoise(land / 1600.0).x + 0.25 * tnoise(land / 800.0).y + 0.125 * tnoise(land / 400.0).z;
    float near = 1.0 - smoothstep(2.0, 8.0, px);
    wn += slope * 0.8 + 0.022 * (trees.b - 0.5) * near;
    float woodK = smoothstep(lerp(0.55, 0.563, near), lerp(0.59, 0.577, near), wn);
    woodK = max(woodK, fieldWood);
    float3 wood = float3(0.13, 0.21, 0.10) * lerp(0.25, 1.75, trees.b);
    wood *= lerp(float3(0.86, 0.92, 0.98), float3(1.14, 1.08, 1.02), trees.a);
    col = lerp(col, wood, woodK);
    treeK = max(treeK, woodK);

    // The airfield itself is mown grass.
    if (dRun < 1000.0)
    {
        float3 grass = float3(0.335, 0.392, 0.225) * (0.86 + 0.28 * tnoise(land / 60.0).x);
        float strip = smoothstep(-0.25, 0.25, sin(world.x * 0.2243995));
        grass *= 1.0 + 0.075 * (strip - 0.5) * (1.0 - smoothstep(4.0, 12.0, px));
        float dry = smoothstep(0.55, 0.85, 0.6 * tnoise(land / 140.0).y + 0.4 * tnoise(land / 33.0).z);
        grass = lerp(grass, float3(0.45, 0.44, 0.27), 0.45 * dry);
        // Tufts, close to.
        if (px < 0.4) grass *= 1.0 + 0.30 * (tnoise(p / 1.25).x + 0.5 * tnoise(p / 0.5).y - 0.75) * (1.0 - smoothstep(0.08, 0.4, px));
        float away = smoothstep(550.0, 1000.0, dRun);
        col = lerp(grass, col, away);
        treeK *= away;
        relief *= away;
    }

    // No road crosses the airfield (which repeats with the pattern).
    float2 q = fmod2(p + 24000.0, 48000.0) - 24000.0;
    bool airfield = abs(q.x) < 900.0 && q.y > -3400.0 && q.y < 400.0;
    if (!airfield)
    {
        road *= (1.0 - mreg) * (1.0 - smoothstep(0.3, 0.5, lake));
        col = lerp(col, float3(0.40, 0.39, 0.36), road);
        treeK *= 1.0 - road;

        // Villages round four in ten of the places where two roads cross. The exported villages
        // stand houses on the ones near the airfield.
        float2 w = p + bend;
        float2 cross2 = floor(w / 2400.0 + 0.5);
        float2 out2 = w - cross2 * 2400.0;
        float pick = fhash(fmod2(cross2, 20.0) + 61.0);
        if (pick < 0.4 && mreg < 0.15 && lake < 0.1 && dRun > 1500.0 && px < 160.0 && dot(out2, out2) < 193600.0)
        {
            float size = 150.0 + 170.0 * frac(pick * 25.0);
            float town = 1.0 - smoothstep(size - 6.0 - px, size + px, length(out2) + 200.0 * (tnoise(land / 150.0).x - 0.5));
            float2 plot = frac(w / 32.0) * 32.0 - 16.0;
            float2 id = fmod2(floor(w / 32.0), 1500.0);
            float h1 = fhash(id + 5.0);
            float h2 = fhash(id + 91.0);
            float2 lane = abs(frac(w / 96.0 + 0.5) - 0.5) * 96.0;
            float3 ground = lerp(float3(0.33, 0.38, 0.23), float3(0.40, 0.40, 0.30), tnoise(p / 12.5).y);
            ground = lerp(ground, float3(0.41, 0.40, 0.375), 1.0 - smoothstep(2.2, 2.2 + max(px, 0.4), min(lane.x, lane.y)));
            bool wide = h2 < 0.5;
            float2 halfSize = (wide ? float2(7.0, 4.4) : float2(4.4, 7.0)) * (0.8 + 0.45 * frac(h1 * 7.0));
            float2 at = plot - (float2(frac(h1 * 13.0), frac(h2 * 13.0)) - 0.5) * 9.0;
            float house = step(h1, 0.74);
            float2 cast2 = sun.xz * min(6.0 / max(sun.y, 0.1), 16.0);
            float2 s2 = abs(at + cast2 * 0.5) - halfSize - abs(cast2) * 0.35;
            float shade = house * (1.0 - smoothstep(-0.5 * px, 0.5 * px + 0.3, max(s2.x, s2.y)));
            ground *= 1.0 - 0.45 * shade;
            float2 d2 = abs(at) - halfSize;
            float roof = house * (1.0 - smoothstep(-0.5 * px, 0.5 * px + 0.1, max(d2.x, d2.y)));
            float kind = frac(h2 * 31.0);
            float3 tiles = kind < 0.5 ? float3(0.47, 0.30, 0.23) : kind < 0.8 ? float3(0.34, 0.345, 0.36) : float3(0.55, 0.52, 0.47);
            ground = lerp(ground, tiles, roof);
            float3 pitch = wide ? float3(0.0, 1.0, 0.65 * sign(at.y)) : float3(0.65 * sign(at.x), 1.0, 0.0);
            float seen = 1.0 - smoothstep(5.0, 14.0, px);
            ground = lerp(float3(0.385, 0.365, 0.295), ground, seen);
            col = lerp(col, ground, town);
            n = normalize(lerp(n, normalize(pitch), roof * seen * town));
            treeK = lerp(treeK, (1.0 - house) * smoothstep(0.35, 0.55, trees.b) * seen, town);
            col = lerp(col, float3(0.13, 0.20, 0.10) * lerp(0.35, 1.65, trees.b), town * treeK);
        }
    }

    // Mountain country: forest low down, alpine meadow higher, rock on steep slopes, snow on top.
    if (mreg > 0.15)
    {
        float m6 = tnoise(land / 600.0).w;
        float3 meadow = float3(0.42, 0.44, 0.28) * (0.9 + 0.2 * m6);
        float treeline = smoothstep(1400.0, 1900.0, height + 250.0 * m6);
        float3 wild = lerp(wood, meadow, treeline);
        float high = smoothstep(0.15, 0.45, mreg);
        col = lerp(col, wild, high);
        treeK = lerp(treeK, 1.0 - treeline, high);
        float2 g = (tnoise(land / 330.0).xy - 0.5) * 0.9 * (1.0 - smoothstep(60.0, 160.0, px));
        g += (tnoise(land / 110.0).yz - 0.5) * 0.8 * (1.0 - smoothstep(20.0, 55.0, px));
        if (px < 18.0) g += (tnoise(land / 37.0).zw - 0.5) * 0.6 * (1.0 - smoothstep(7.0, 18.0, px));
        if (px < 5.0) g += (tnoise(p / 12.5).xw - 0.5) * 0.45 * (1.0 - smoothstep(2.0, 5.0, px));
        n = normalize(n + float3(g.x, 0.0, g.y) * high * (0.35 + 1.5 * smoothstep(0.05, 0.35, slope)));
        slope = lerp(slope, 1.0 - n.y, 0.6);
    }
    if (slope > 0.2)
    {
        float r2 = tnoise(land / 200.0).x;
        float across = smoothstep(0.40, 0.60, abs(vn.x) / max(abs(vn.x) + abs(vn.z), 0.001));
        float strata = OnFace(land, height * 2.2, across, float2(160.0, 60.0)).y * 0.6 + OnFace(land, height * 2.2, across, float2(40.0, 24.0)).z * 0.4;
        float3 rock = lerp(float3(0.50, 0.46, 0.40), float3(0.42, 0.42, 0.43), smoothstep(0.35, 0.65, tnoise(land / 900.0).z));
        rock *= 0.74 + 0.42 * strata + 0.1 * r2;
        if (px < 14.0)
        {
            float k = 1.0 - smoothstep(5.0, 14.0, px);
            float a = OnFace(p, height * 1.5, across, float2(25.0, 15.0)).x - 0.5;
            float b = OnFace(p, height * 1.5, across, float2(12.5, 6.0)).y - 0.5;
            rock *= 1.0 + k * (0.60 * a + 0.60 * b);
            if (px < 5.0)
            {
                float k2 = 1.0 - smoothstep(1.5, 5.0, px);
                float c = OnFace(p, height * 1.5, across, float2(5.0, 2.6)).z - 0.5;
                float grit = tnoise(p / 2.5).y - 0.5;
                rock *= 1.0 + k2 * (0.55 * c + 0.30 * grit);
                n = normalize(n + float3(c + grit, 0.0, b - c) * 0.5 * k2);
            }
        }
        float bare = smoothstep(0.27, 0.37, slope + 0.12 * (r2 - 0.5) + 0.16 * (strata - 0.5));
        col = lerp(col, rock, bare);
        treeK *= 1.0 - bare;
    }
    float snow = 0.0;
    if (height > 1900.0)
    {
        float snowLine = 2250.0 + 300.0 * tnoise(land / 1200.0).y;
        snow = smoothstep(snowLine, snowLine + 260.0, height + 260.0 * (tnoise(land / 90.0).x - 0.5)) * (1.0 - smoothstep(0.34, 0.50, slope));
        col = lerp(col, float3(0.93, 0.95, 0.98), snow);
        treeK *= 1.0 - snow;
    }

    // Broad variation in light and colour, then fine grain up close.
    col *= 0.88 + 0.22 * tnoise(land / 6000.0).x + 0.10 * (tnoise(land / 960.0).y - 0.5);
    if (px < 3.0) col *= 1.0 + (tnoise(p / 25.0).z - 0.5) * 0.16 * (1.0 - smoothstep(0.5, 3.0, px));
    if (px < 0.8 && treeK < 0.5) col *= 1.0 + (tnoise(p / 2.5).x + tnoise(p / 0.625).y - 1.0) * 0.18 * (1.0 - smoothstep(0.15, 0.8, px)) * (1.0 - snow);

    // From the air, crops and grass are duller and browner than they are underfoot.
    col = lerp(dot(col, float3(0.30, 0.59, 0.11)).xxx, col, 0.88) * float3(1.03, 1.0, 0.98);

    n = normalize(n + float3(trees.r - 0.5, 0.0, trees.g - 0.5) * 1.9 * treeK + float3(relief, 0, relief) * (1.0 - treeK));

    Ground o = (Ground)0;
    if (lake > 0.12)
    {
        float3 sand = float3(0.56, 0.51, 0.39) * (0.92 + 0.16 * tnoise(land / 45.0).x) * lerp(1.0, 0.72, smoothstep(0.36, 0.46, lake));
        float shore = lake + 0.10 * (tnoise(land / 160.0).y - 0.5);
        float k = smoothstep(0.27, 0.33, shore);
        col = lerp(col, sand, k);
        treeK *= 1.0 - k;
        n = normalize(lerp(n, float3(0, 1, 0), k));
    }
    if (lake > 0.42)
    {
        // Where a breeze ruffles the water it shows more of the sky overhead.
        float wind = smoothstep(0.30, 0.70, 0.6 * tnoise(land / float2(1100.0, 420.0)).x + 0.4 * tnoise(land / float2(310.0, 150.0)).y);
        float t = _FE_Cam.w;
        float2 r = 0.0;
        if (px < 5.0) r += (tnoise(p / 5.0 + float2(t * 0.22, t * 0.13)).xy + tnoise(p / 5.0 - float2(t * 0.17, -t * 0.19)).zw - 1.0) * (1.0 - smoothstep(1.0, 5.0, px));
        if (px < 1.0) r += (tnoise(p / 1.25 + float2(-t * 0.6, t * 0.5)).zw - 0.5) * (1.0 - smoothstep(0.2, 1.0, px));
        r += (tnoise(p / 20.0 + float2(t * 0.04, 0)).zw - 0.5) * 0.7 * (1.0 - smoothstep(4.0, 20.0, px));
        r *= 0.05 + 0.13 * wind;
        float3 wn = normalize(float3(r.x, 1.0, r.y));
        o.waterNormal = float3(wn.x, wn.y, -wn.z);
        o.waterBody = Paint(lerp(float3(0.17, 0.27, 0.24), float3(0.035, 0.095, 0.125), smoothstep(0.45, 0.95, lake)));
        o.breeze = wind;
        o.water = smoothstep(0.42, 0.50, lake);
    }

    o.albedo = Paint(saturate(col));
    o.normal = float3(n.x, n.y, -n.z);
    o.trees = treeK;
    o.snow = snow;
    return o;
}

#endif
