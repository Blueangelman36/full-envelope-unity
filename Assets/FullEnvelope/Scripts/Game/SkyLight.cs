using System;
using FullEnvelope.Sim;
using UnityEngine;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Where the sun is and what its light does in the air: the tables the sky is drawn from (made
    /// on the graphics chip by AirTables.shader), the sun's colour, and how bright to take the picture.
    /// </summary>
    public sealed class SkyLight
    {
        /// <summary>The hours that can be flown: there are no lights for the night yet.</summary>
        public const double First = 6.5, Last = 20.0, Midday = 13.5;

        /// <summary>The sun's light before any air, as Unity counts it (a white wall facing it is this bright).</summary>
        private const float SunBright = 3.4f;

        /// <summary>Hour, way to the sun (east, up, south), haze per km at sea level. The original's five.</summary>
        private static readonly (double hour, Vec3 sun, double haze)[] Hours =
        {
            (6.5, new Vec3(0.92, 0.13, 0.30), 0.045), (9.0, new Vec3(0.78, 0.50, 0.38), 0.030),
            (13.5, new Vec3(-0.42, 0.72, 0.55), 0.022), (18.5, new Vec3(-0.88, 0.20, 0.40), 0.026), (20.0, new Vec3(-0.92, 0.045, 0.36), 0.028),
        };

        private readonly Material tables;
        private readonly Mesh quad;
        private readonly RenderTexture transmittance, multi, view, ambient;
        private double madeForHaze = -1;

        /// <summary>Towards the sun, Unity axes.</summary>
        public Vector3 Sun { get; private set; } = Vector3.up;
        /// <summary>The sun's light at the camera, clouds aside.</summary>
        public Color SunColour { get; private set; }
        /// <summary>What to multiply the picture's light by.</summary>
        public float Exposure { get; private set; } = 1f;

        public SkyLight(RenderKit kit)
        {
            tables = new Material(kit.airTables);
            transmittance = Table("FE transmittance", 256, 64);
            multi = Table("FE multi-scatter", 32, 32);
            view = Table("FE sky view", 192, 128);
            ambient = Table("FE ambient", 16, 1);
            quad = new Mesh { name = "FE quad" };
            quad.vertices = new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) };
            quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quad.UploadMeshData(false);
        }

        private static RenderTexture Table(string name, int w, int h)
        {
            var t = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, useMipMap = false };
            t.Create();
            return t;
        }

        public static Vec3 SunAt(double hour, out double haze)
        {
            int i = 0;
            while (i < Hours.Length - 2 && Hours[i + 1].hour < hour) i++;
            double k = M.Clamp01((hour - Hours[i].hour) / (Hours[i + 1].hour - Hours[i].hour));
            haze = M.Mix(Hours[i].haze, Hours[i + 1].haze, k);
            Vec3 a = Hours[i].sun.Normalized(), b = Hours[i + 1].sun.Normalized();
            return (a + (b - a) * k).Normalized();
        }

        /// <summary>How much of the sun's red, green and blue gets down to a height, from an angle above level. As SampleAir() in Scatter.hlsl.</summary>
        public static Vec3 Through(double heightKm, double sinUp, double haze, double hazeScaleKm)
        {
            const double ground = 6371.0, top = 6471.0;
            double r = ground + M.Clamp(heightKm, 0.002, 99.0);
            double b = r * sinUp;
            double far = -b + Math.Sqrt(Math.Max(0, b * b - (r * r - top * top)));
            double red = 0, green = 0, blue = 0;
            const int n = 48;
            double last = 0;
            for (int i = 1; i <= n; i++)
            {
                double x = (double)i / n, t1 = far * x * x, t = (last + t1) / 2, dt = t1 - last;
                last = t1;
                double h = Math.Sqrt(r * r + t * t + 2 * t * b) - ground;
                if (h < -5) return Vec3.Zero;
                double ray = Math.Exp(-h / 8.0), mie = haze * Math.Exp(-h / hazeScaleKm), o = Math.Max(0, 1 - Math.Abs(h - 25.0) / 15.0);
                red += (0.005802 * ray + mie + 0.000650 * o) * dt;
                green += (0.013558 * ray + mie + 0.001881 * o) * dt;
                blue += (0.033100 * ray + mie + 0.000085 * o) * dt;
            }
            return new Vec3(Math.Exp(-red), Math.Exp(-green), Math.Exp(-blue));
        }

        private void Fill(RenderTexture to, int pass)
        {
            var was = RenderTexture.active;
            Graphics.SetRenderTarget(to);
            tables.SetPass(pass);
            Graphics.DrawMeshNow(quad, Matrix4x4.identity);
            RenderTexture.active = was;
        }

        /// <summary>
        /// Works out the light for this frame. eye: the camera's place in the simulation's axes. shut: how
        /// much of the sky a layer of cloud overhead closes off; dark: how heavy the clouds are.
        /// </summary>
        public void Update(double hour, Vec3 eye, Weather weather, double shut, double dark, double rainHere, double flash)
        {
            var s = SunAt(hour, out double haze);
            Sun = new Vector3((float)s.x, (float)s.y, (float)-s.z);
            const double scale = 1.6;
            double km = Math.Max(-eye.z, 2.0) / 1000.0;
            Shader.SetGlobalVector("_FE_SunDir", Sun);
            Shader.SetGlobalVector("_FE_Haze", new Vector4((float)haze, (float)scale, (float)(6e-4 * rainHere + 5e-5 * shut), 0));
            Shader.SetGlobalVector("_FE_Cam", new Vector4((float)eye.y, (float)eye.x, (float)km, Shader.GetGlobalVector("_FE_Cam").w));
            float e = SunBright * Mathf.PI;
            double wet = M.Clamp01(weather.rain * 3.0);
            Shader.SetGlobalVector("_FE_SunIlluminance", new Vector4(e, e, e, (float)wet));

            var t = Through(km, s.y, haze, scale);
            var sun = new Vector3((float)t.x, (float)t.y, (float)t.z) * SunBright;
            SunColour = new Color(sun.x, sun.y, sun.z) * (float)(1 - 0.96 * shut);

            // Level ground's light in the open, for the light under cloud and for the exposure.
            double up = Math.Max(s.y, 0.0);
            double sunLum = 0.3 * sun.x + 0.6 * sun.y + 0.1 * sun.z;
            double skyLum = SunBright * (0.035 + 0.17 * Math.Sqrt(up)) * Math.Exp(-km / 14.0);
            double open = sunLum * up + skyLum;
            double grey = open * (0.46 - 0.26 * dark);
            var warm = new Vector3(sun.x, sun.y, sun.z) / (float)Math.Max(sunLum, 1e-3);
            var over = Vector3.Lerp(new Vector3(0.95f, 1.0f, 1.06f), warm, 0.18f) * (float)grey;
            Shader.SetGlobalVector("_FE_Overcast", new Vector4(over.x, over.y, over.z, (float)shut));
            float f = (float)(flash * 1.6 * SunBright);
            Shader.SetGlobalVector("_FE_Flash", new Vector4(0.80f * f, 0.86f * f, 1.05f * f, 0));

            double level = M.Mix(open, grey, shut);
            var bounce = Vector3.Lerp(new Vector3(sun.x, sun.y, sun.z) * (float)up + Vector3.one * (float)skyLum, over, (float)shut);
            // Fields give back about a tenth of it, more green than blue; from high up, the air in between adds its own.
            Shader.SetGlobalVector("_FE_GroundBounce", new Vector4(0.115f * bounce.x, 0.125f * bounce.y, 0.075f * bounce.z, 0) + (Vector4)(Vector3.one * (float)(skyLum * 0.25 * M.Clamp01(km / 6.0))));

            // The eye, like a camera, opens up in poor light, but not all the way, so that dusk still looks like dusk.
            double key = 0.115 * level + 0.02;
            Exposure = (float)(0.215 / (Math.Pow(key, 0.80) * Math.Pow(0.33, 0.20)));

            Shader.SetGlobalTexture("_FE_Transmittance", transmittance);
            Shader.SetGlobalTexture("_FE_MultiScatter", multi);
            Shader.SetGlobalTexture("_FE_SkyView", view);
            Shader.SetGlobalTexture("_FE_AmbientMap", ambient);
            if (Math.Abs(haze - madeForHaze) > 1e-4 || !transmittance.IsCreated())
            {
                Fill(transmittance, 0);
                Fill(multi, 1);
                madeForHaze = haze;
            }
            Fill(view, 2);
            Fill(ambient, 3);
        }
    }
}
