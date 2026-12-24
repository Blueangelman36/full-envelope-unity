using System;
using System.Collections.Generic;

namespace FullEnvelope.Tests
{
    /// <summary>
    /// Every check of the simulation, as plain C# with no test framework, because they run in two
    /// places: in Unity's Test Runner (Tests/EditMode/SimChecksInUnity.cs) and, in seconds and
    /// without Unity or its licence, as a console program (tools/simtests), which is what GitHub runs.
    /// </summary>
    public static class SimChecks
    {
        public sealed class Failed : Exception { public Failed(string m) : base(m) { } }

        public readonly struct Case
        {
            public readonly string name;
            /// <summary>Returns what it measured, for the log.</summary>
            public readonly Func<string> run;
            public Case(string name, Func<string> run) { this.name = name; this.run = run; }
            public override string ToString() => name;
        }

        /// <summary>The folder with flights.txt and world.txt: set before running anything.</summary>
        public static string goldenFolder;

        public static List<Case> All()
        {
            var l = new List<Case>();
            Parity.Add(l);
            Handling.Add(l);
            return l;
        }

        public static void That(bool ok, string otherwise) { if (!ok) throw new Failed(otherwise); }
        public static void Near(double got, double want, double by, string what)
        {
            if (!(Math.Abs(got - want) <= by)) throw new Failed($"{what}: got {got:R}, expected {want:R} within {by:R}");
        }
        public static void Within(double got, double from, double to, string what)
        {
            if (!(got >= from && got <= to)) throw new Failed($"{what}: got {got:0.###}, expected {from} to {to}");
        }
    }
}
