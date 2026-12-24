using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace FullEnvelope.Game
{
    public enum Align { Left, Centre, Right }

    /// <summary>Lines, shapes and words on the screen, in pixels from the top left. Words stand on their y, as in print.</summary>
    public sealed class Brush
    {
        private const string Letters = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~°·α…–";
        private readonly FontAsset font;
        private readonly Dictionary<char, float> widths = new Dictionary<char, float>();
        private readonly float ascent;
        private MeshGenerationContext context;
        private Painter2D p;

        /// <summary>Colour and thickness of lines from now on.</summary>
        public Color32 ink = new Color32(255, 255, 255, 255);
        public float width = 1f;
        /// <summary>When set, only what is inside this convex shape is drawn (lines, and words that begin in it).</summary>
        public Vector2[] clip;

        public Brush(Font face)
        {
            font = FontAsset.CreateFontAsset(face);
            font.TryAddCharacters(Letters);
            float size = font.faceInfo.pointSize;
            foreach (char c in Letters)
                if (font.characterLookupTable.TryGetValue(c, out var ch)) widths[c] = ch.glyph.metrics.horizontalAdvance / size;
            ascent = font.faceInfo.ascentLine / size;
        }

        public void Begin(MeshGenerationContext c) { context = c; p = c.painter2D; clip = null; }

        public float Measure(string s, float size)
        {
            float w = 0;
            foreach (char c in s) w += widths.TryGetValue(c, out float v) ? v : 0.6f;
            return w * size;
        }

        public void Text(string s, float x, float y, float size, Color32 colour, Align align = Align.Centre)
        {
            if (size < 3f || s.Length == 0) return;
            float w = Measure(s, size);
            float left = align == Align.Left ? x : align == Align.Right ? x - w : x - w / 2;
            if (clip != null && !Inside(new Vector2(left + w / 2, y - size * 0.35f))) return;
#if !UNITY_6000_7_OR_NEWER
            // Unity 6000.0 darkens text's colour once too often (172 came out as 106); 6000.7 doesn't. This undoes it.
            // If captions look pale after moving to another version, that one doesn't need it either.
            colour = ((Color)colour).gamma;
#endif
            context.DrawText(s, new Vector2(left, y - ascent * size), size, colour, font);
        }

        public void Line(float x0, float y0, float x1, float y1) => Line(new Vector2(x0, y0), new Vector2(x1, y1));

        public void Line(Vector2 a, Vector2 b)
        {
            if (clip != null && !Cut(ref a, ref b)) return;
            Pen();
            p.BeginPath(); p.MoveTo(a); p.LineTo(b); p.Stroke();
        }

        public void Dashed(Vector2 a, Vector2 b, float on, float off)
        {
            float length = (b - a).magnitude;
            var way = (b - a) / Mathf.Max(length, 1e-4f);
            for (float t = 0; t < length; t += on + off) Line(a + way * t, a + way * Mathf.Min(length, t + on));
        }

        private void Pen() { p.strokeColor = ink; p.lineWidth = width; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round; }

        public void Path(params Vector2[] at)
        {
            if (clip != null) { for (int i = 1; i < at.Length; i++) Line(at[i - 1], at[i]); return; }
            Trace(at, false); Pen(); p.Stroke();
        }

        public void Outline(params Vector2[] at) { Trace(at, true); Pen(); p.Stroke(); }
        public void Fill(Color32 c, params Vector2[] at) { Trace(at, true); p.fillColor = c; p.Fill(); }

        private void Trace(Vector2[] at, bool close)
        {
            p.BeginPath();
            p.MoveTo(at[0]);
            for (int i = 1; i < at.Length; i++) p.LineTo(at[i]);
            if (close) p.ClosePath();
        }

        public void Circle(float x, float y, float r)
        {
            var c = new Vector2(x, y);
            if (clip != null)
            {
                for (int i = 0; i < 20; i++) Line(c + Round(i / 20f, r), c + Round((i + 1) / 20f, r));
                return;
            }
            p.BeginPath(); p.Arc(c, r, 0f, 360f); p.ClosePath(); Pen(); p.Stroke();
        }

        private static Vector2 Round(float share, float r) => new Vector2(Mathf.Cos(share * 2 * Mathf.PI), Mathf.Sin(share * 2 * Mathf.PI)) * r;

        public void Disc(float x, float y, float r, Color32 c) { p.BeginPath(); p.Arc(new Vector2(x, y), r, 0f, 360f); p.ClosePath(); p.fillColor = c; p.Fill(); }

        public void Box(Rect r, Color32 c) => Fill(c, new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax));

        public void Frame(Rect r)
        {
            Line(r.xMin, r.yMin, r.xMax, r.yMin); Line(r.xMax, r.yMin, r.xMax, r.yMax);
            Line(r.xMax, r.yMax, r.xMin, r.yMax); Line(r.xMin, r.yMax, r.xMin, r.yMin);
        }

        private void Rounded(Rect r, float k)
        {
            k = Mathf.Min(k, Mathf.Min(r.width, r.height) / 2);
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin + k, r.yMin));
            p.ArcTo(new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), k);
            p.ArcTo(new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax), k);
            p.ArcTo(new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMin), k);
            p.ArcTo(new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), k);
            p.ClosePath();
        }

        public void Plate(Rect r, float corner, Color32 c) { if (r.width < 1 || r.height < 1) return; Rounded(r, corner); p.fillColor = c; p.Fill(); }
        public void PlateEdge(Rect r, float corner) { Rounded(r, corner); Pen(); p.Stroke(); }

        // ---- Clipping to a convex shape ----------------------------------------------------

        private static float Side(Vector2 a, Vector2 b, Vector2 q) => (b.x - a.x) * (q.y - a.y) - (b.y - a.y) * (q.x - a.x);

        private float Winding() { float s = 0; for (int i = 0; i < clip.Length; i++) { var a = clip[i]; var b = clip[(i + 1) % clip.Length]; s += a.x * b.y - b.x * a.y; } return Mathf.Sign(s); }

        private bool Inside(Vector2 q)
        {
            float w = Winding();
            for (int i = 0; i < clip.Length; i++) if (Side(clip[i], clip[(i + 1) % clip.Length], q) * w < 0) return false;
            return true;
        }

        private bool Cut(ref Vector2 a, ref Vector2 b)
        {
            float w = Winding(), t0 = 0, t1 = 1;
            for (int i = 0; i < clip.Length; i++)
            {
                float da = Side(clip[i], clip[(i + 1) % clip.Length], a) * w, db = Side(clip[i], clip[(i + 1) % clip.Length], b) * w;
                if (da < 0 && db < 0) return false;
                if (da < 0) t0 = Mathf.Max(t0, da / (da - db));
                else if (db < 0) t1 = Mathf.Min(t1, da / (da - db));
            }
            if (t0 >= t1) return false;
            var d = b - a;
            b = a + d * t1;
            a += d * t0;
            return true;
        }
    }
}
