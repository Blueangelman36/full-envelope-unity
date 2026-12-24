using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace FullEnvelope.Tests
{
    /// <summary>Runs every check in Tests/Sim in Unity's Test Runner, one line each.</summary>
    public sealed class SimChecksInUnity
    {
        private static IEnumerable<TestCaseData> Cases()
        {
            foreach (var c in SimChecks.All()) yield return new TestCaseData(c).SetName(c.name.Replace('.', ','));
        }

        [OneTimeSetUp]
        public void Folder() => SimChecks.goldenFolder = Path.Combine(Application.dataPath, "FullEnvelope", "Tests", "Golden");

        [TestCaseSource(nameof(Cases))]
        public void Check(SimChecks.Case c) => TestContext.WriteLine(c.run());
    }
}
