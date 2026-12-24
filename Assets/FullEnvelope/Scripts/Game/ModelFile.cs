using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using FullEnvelope.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FullEnvelope.Game
{
    /// <summary>What a part of an aircraft is, which says how it moves and when it is drawn. The names are the exporter's.</summary>
    public enum PartKind
    {
        BODY, CANOPY, PILOT, COCKPIT, NOSE, PROW, STAB, FLAPERON, AILERON, LEADING_EDGE_FLAP, RUDDER, SPEED_BRAKE, FLAP, ELEVON, ELEVATOR,
        WINGTIP, SPOILER, DRAG_RUDDER_UPPER, DRAG_RUDDER_LOWER, NOSE_GEAR, MAIN_GEAR, NOSE_DOOR, MAIN_DOOR, STROBES, NOZZLE_GLOW, PYLON, FLAP_PLUG,
    }

    public sealed class ModelPart
    {
        public PartKind kind;
        /// <summary>The hinge, Unity axes.</summary>
        public Vector3 pivot, axis;
        /// <summary>-1 left, 1 right.</summary>
        public double side;
        /// <summary>Which leg of the landing gear it rides on; -1 for none.</summary>
        public int leg;
        public double travel;
        /// <summary>Where a swing wing turns, for the parts on it.</summary>
        public Vector3? swing;
        public Mesh mesh;
    }

    /// <summary>A model written by tools/models: see Export.kt for the layout. Everything little-endian.</summary>
    public sealed class ModelFile
    {
        private const int Magic = 0x31414546; // "FEA1"

        public Vector4 skin;
        public bool twoGreys;
        public float flameWidth, flameLength, radius;
        /// <summary>How high it stands on its wheels, and how far its nose points up there, radians.</summary>
        public float stanceHeight, stancePitch;
        public ModelPart[] parts;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Vertex { public Vector3 position; public short nx, ny, nz, nw; public Color32 colour; }

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
        };

        public static ModelFile Load(string name)
        {
            var asset = Resources.Load<TextAsset>("Models/" + name);
            if (asset == null) throw new FileNotFoundException("No model called " + name);
            var file = Read(asset.bytes, name);
            Resources.UnloadAsset(asset);
            return file;
        }

        public static ModelFile Read(byte[] bytes, string name)
        {
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                if (r.ReadInt32() != Magic) throw new InvalidDataException(name + " is not a model");
                var f = new ModelFile { skin = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), twoGreys = r.ReadInt32() != 0 };
                f.flameWidth = r.ReadSingle(); f.flameLength = r.ReadSingle(); f.radius = r.ReadSingle();
                f.stanceHeight = r.ReadSingle(); f.stancePitch = r.ReadSingle();
                f.parts = new ModelPart[r.ReadInt32()];
                for (int i = 0; i < f.parts.Length; i++) f.parts[i] = ReadPart(r, name);
                if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException(name + " has more in it than it says");
                return f;
            }
        }

        private static Vector3 Vec(BinaryReader r) { float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle(); return new Vector3(y, -z, x); }

        private static ModelPart ReadPart(BinaryReader r, string name)
        {
            var p = new ModelPart { kind = (PartKind)Enum.Parse(typeof(PartKind), Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()))) };
            p.pivot = Vec(r);
            p.axis = Vec(r);
            p.side = r.ReadSingle();
            p.leg = r.ReadInt32();
            p.travel = r.ReadSingle();
            bool swings = r.ReadInt32() != 0;
            var at = Vec(r);
            if (swings) p.swing = at;
            int vertices = r.ReadInt32(), indices = r.ReadInt32();
            var v = new Vertex[vertices];
            Vector3 lo = Vector3.one * 1e9f, hi = -lo;
            for (int i = 0; i < vertices; i++)
            {
                var q = Vec(r);
                short nx = r.ReadInt16(), ny = r.ReadInt16(), nz = r.ReadInt16();
                v[i].position = q;
                v[i].nx = ny; v[i].ny = (short)-nz; v[i].nz = nx;
                v[i].colour = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q);
            }
            var t = new int[indices];
            for (int i = 0; i < indices; i++) t[i] = r.ReadInt32();
            var m = new Mesh { name = name + " " + p.kind, indexFormat = vertices > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertexBufferParams(vertices, Layout);
            m.SetVertexBufferData(v, 0, 0, vertices);
            m.SetTriangles(t, 0, false);
            m.bounds = new Bounds((lo + hi) / 2, hi - lo);
            p.mesh = m;
            return p;
        }
    }
}
