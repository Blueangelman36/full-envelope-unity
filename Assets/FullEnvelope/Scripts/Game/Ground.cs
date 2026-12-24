using System;
using FullEnvelope.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Draws the terrain: nested square grids round the camera, each twice as coarse as the one inside,
    /// out to the horizon. The heights are worked out in the shader; this only says where each grid lies.
    /// </summary>
    public sealed class Ground
    {
        private const double PatternPeriod = 48000.0;   // a multiple of every fine pattern on the ground
        private const double Reach = 500000.0;
        private const int MaxLevels = 15;

        private readonly Material from;
        private readonly Material[] levels = new Material[MaxLevels];
        private Mesh full, ring;
        private int n;
        private double finest;

        public Ground(RenderKit kit) { from = kit.terrain; }

        /// <summary>half: cells from the middle of a grid to its edge; spacing: metres between points of the finest.</summary>
        public void Detail(int half, double spacing)
        {
            if (half == n && spacing == finest) return;
            n = half; finest = spacing;
            if (full != null) { UnityEngine.Object.Destroy(full); UnityEngine.Object.Destroy(ring); }
            full = Grid(half, 0);
            ring = Grid(half, half / 2 - 2);
        }

        public double FinestSpacing => finest;

        private static Mesh Grid(int half, int hole)
        {
            int side = 2 * half + 1;
            var v = new Vector3[side * side];
            for (int j = -half; j <= half; j++) for (int i = -half; i <= half; i++) v[(j + half) * side + i + half] = new Vector3(i, 0, j);
            var t = new System.Collections.Generic.List<int>(half * half * 24);
            for (int j = -half; j < half; j++)
            for (int i = -half; i < half; i++)
            {
                if (hole > 0 && i >= -hole && i < hole && j >= -hole && j < hole) continue;
                int a = (j + half) * side + i + half, b = a + 1, d = a + side, c = d + 1;
                // The diagonals alternate, so slopes don't all crease the same way.
                if (((i + j) & 1) == 0) { t.Add(a); t.Add(d); t.Add(c); t.Add(a); t.Add(c); t.Add(b); }
                else { t.Add(a); t.Add(d); t.Add(b); t.Add(b); t.Add(d); t.Add(c); }
            }
            var m = new Mesh { name = hole > 0 ? "FE ring" : "FE grid", indexFormat = v.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.vertices = v;
            m.SetTriangles(t, 0, false);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 4e6f);
            m.UploadMeshData(true);
            return m;
        }

        public void Draw(Vec3 eye, double heightAboveGround, Camera camera)
        {
            double extent = n * finest;
            int first = heightAboveGround < extent ? 0 : Math.Max(0, Math.Min(MaxLevels - 1, (int)Math.Ceiling(Math.Log(heightAboveGround * 0.5 / extent, 2.0))));
            double reach = Math.Max(Reach, 1.15 * Math.Sqrt(12742000.0 * Math.Max(-eye.z, 0)));
            int last = first;
            while (last < MaxLevels - 1 && extent * (1 << last) < reach) last++;
            var bounds = new Bounds(Vector3.zero, Vector3.one * 4e6f);
            for (int k = first; k <= last; k++)
            {
                double s = finest * (1 << k);
                double ce = Math.Round(eye.y / (2 * s)) * 2 * s, cn = Math.Round(eye.x / (2 * s)) * 2 * s;
                var m = levels[k];
                if (m == null)
                {
                    // Finer grids draw first and with higher stencil values; a grid draws only where the value is not above its own.
                    m = levels[k] = new Material(from) { name = "FE ground " + k, renderQueue = 2000 + k };
                    m.SetFloat("_Ref", 40 - k);
                }
                m.SetVector("_Centre", new Vector4((float)(ce - eye.y), (float)(cn - eye.x), (float)ce, (float)cn));
                m.SetVector("_Wrap", new Vector4((float)M.FloorMod(ce, PatternPeriod), (float)M.FloorMod(-cn, PatternPeriod), (float)s, 0));
                var p = new RenderParams(m) { worldBounds = bounds, camera = camera, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off };
                Graphics.RenderMesh(p, k == first ? full : ring, 0, Matrix4x4.identity);
            }
        }
    }
}
