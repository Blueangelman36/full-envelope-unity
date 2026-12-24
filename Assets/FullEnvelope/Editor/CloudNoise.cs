using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace FullEnvelope.EditorTools
{
    /// <summary>A block of noise that repeats every way, billowing like cauliflower: what the clouds' edges are cut with.</summary>
    public static class CloudNoise
    {
        private const int N = 64;

        private static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)z * 0xcb1ab31fu ^ (uint)seed * 0x165667b1u;
                h = (h ^ (h >> 13)) * 0x85ebca6bu;
                h = (h ^ (h >> 15)) * 0xc2b2ae35u;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777215f;
            }
        }

        private static int Wrap(int a, int n) { a %= n; return a < 0 ? a + n : a; }

        /// <summary>1 at a cell's point, falling to 0 a cell away.</summary>
        private static float Worley(Vector3 p, int cells, int seed)
        {
            p *= cells;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float best = 9f;
            for (int c = -1; c <= 1; c++) for (int b = -1; b <= 1; b++) for (int a = -1; a <= 1; a++)
            {
                int i = Wrap(x + a, cells), j = Wrap(y + b, cells), k = Wrap(z + c, cells);
                var q = new Vector3(x + a + Hash(i, j, k, seed), y + b + Hash(i, j, k, seed + 1), z + c + Hash(i, j, k, seed + 2));
                best = Mathf.Min(best, (q - p).sqrMagnitude);
            }
            return Mathf.Clamp01(1f - Mathf.Sqrt(best));
        }

        private static float Value(Vector3 p, int cells, int seed)
        {
            p *= cells;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float u = p.x - x, v = p.y - y, w = p.z - z;
            u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); w = w * w * (3 - 2 * w);
            float H(int a, int b, int c) => Hash(Wrap(x + a, cells), Wrap(y + b, cells), Wrap(z + c, cells), seed);
            float L(float a, float b, float t) => a + (b - a) * t;
            return L(L(L(H(0, 0, 0), H(1, 0, 0), u), L(H(0, 1, 0), H(1, 1, 0), u), v), L(L(H(0, 0, 1), H(1, 0, 1), u), L(H(0, 1, 1), H(1, 1, 1), u), v), w);
        }

        public static Texture3D Asset(string path)
        {
            var v = new float[N * N * N];
            Parallel.For(0, N, k =>
            {
                for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
                {
                    var p = new Vector3(i + 0.5f, j + 0.5f, k + 0.5f) / N;
                    float billow = Worley(p, 4, 10) * 0.55f + Worley(p, 8, 20) * 0.29f + Worley(p, 16, 30) * 0.16f;
                    float soft = Value(p, 4, 40) * 0.5f + Value(p, 8, 50) * 0.3f + Value(p, 16, 60) * 0.2f;
                    v[(k * N + j) * N + i] = billow * 0.72f + soft * 0.28f;
                }
            });
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (float f in v) { lo = Mathf.Min(lo, f); hi = Mathf.Max(hi, f); }
            var b = new byte[v.Length];
            for (int i = 0; i < b.Length; i++) b[i] = (byte)Mathf.RoundToInt(Mathf.InverseLerp(lo, hi, v[i]) * 255f);
            var t = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
            bool fresh = t == null;
            if (fresh) t = new Texture3D(N, N, N, TextureFormat.R8, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            t.SetPixelData(b, 0);
            t.Apply(false);
            if (fresh) AssetDatabase.CreateAsset(t, path); else EditorUtility.SetDirty(t);
            return t;
        }
    }
}
