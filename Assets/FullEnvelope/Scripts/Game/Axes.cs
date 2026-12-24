using FullEnvelope.Sim;
using UnityEngine;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Between the simulation's axes and Unity's. The simulation: x north (or forward), y east (or
    /// right), z down. Unity: x east, y up, z north. One is right-handed and the other left-handed,
    /// so turns change sign as well as axes.
    /// </summary>
    public static class Axes
    {
        public static Vector3 ToUnity(this Vec3 v) => new Vector3((float)v.y, (float)-v.z, (float)v.x);
        public static Quaternion ToUnity(this Quat q) => new Quaternion((float)-q.y, (float)q.z, (float)-q.x, (float)q.w);
        /// <summary>A turn of angle radians about an axis given in the simulation's axes.</summary>
        public static Quaternion Turn(double angle, Vector3 unityAxis) => Quaternion.AngleAxis((float)(angle * M.Deg(1.0)), -unityAxis);
        public static float F(this double d) => (float)d;
    }
}
