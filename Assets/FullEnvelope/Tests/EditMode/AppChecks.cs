using System;
using System.Linq;
using FullEnvelope.Game;
using FullEnvelope.Sim;
using NUnit.Framework;
using UnityEngine;

namespace FullEnvelope.Tests
{
    /// <summary>What needs Unity: reading GitHub's answer, the exported models and the weather map.</summary>
    public sealed class AppChecks
    {
        private static string Release(string tag, string file, string more = "") =>
            "{\"tag_name\":\"" + tag + "\",\"name\":\"Full Envelope " + tag + "\",\"draft\":false,\"prerelease\":false" + more + ",\"assets\":["
            + (file == null ? "" : "{\"name\":\"" + file + "\",\"browser_download_url\":\"https://example.com/" + tag + "/" + file + "\"}") + "]}";

        [Test]
        public void OffersTheHighestBuildAsANumber()
        {
            var u = UpdateCheck.Decide("[" + Release("build-9", "a.apk") + "," + Release("build-10", "a.apk") + "," + Release("build-2", "a.apk") + "]", 8, ".apk");
            Assert.AreEqual(UpdateState.Available, u.state);
            Assert.AreEqual("https://example.com/build-10/a.apk", u.url);
        }

        [Test]
        public void SkipsWhatCannotBeInstalled()
        {
            string drafts = Release("build-7", "a.apk").Replace("\"draft\":false", "\"draft\":true") + "," + Release("build-8", "a.apk").Replace("\"prerelease\":false", "\"prerelease\":true");
            var u = UpdateCheck.Decide("[" + drafts + "," + Release("build-9", null) + "," + Release("build-6", "a.zip") + "," + Release("v99", "a.apk") + "," + Release("build-5", "a.apk") + "]", 5, ".apk");
            Assert.AreEqual(UpdateState.UpToDate, u.state);
        }

        [TestCase("")]
        [TestCase("{\"message\":\"API rate limit exceeded\"}")]
        [TestCase("<html>")]
        public void NeverSaysUpToDateWhenItCouldNotRead(string body) => Assert.AreEqual(UpdateState.Unavailable, UpdateCheck.Decide(body, 1, ".apk").state);

        [Test]
        public void NoReleasesYetIsUpToDate() => Assert.AreEqual(UpdateState.UpToDate, UpdateCheck.Decide("[]", 1, ".apk").state);

        [Test]
        public void TheBuildIsTheVersionsLastFigure()
        {
            Assert.AreEqual(12, UpdateCheck.Installed("0.1.12"));
            Assert.AreEqual(UpdateCheck.Installed(Application.version), UnityEditor.PlayerSettings.Android.bundleVersionCode);
        }

        [Test]
        public void EveryAircraftHasAModel()
        {
            foreach (var a in Aircraft.All) 
            {
                Assert.IsNotNull(Resources.Load<TextAsset>("Models/" + a.id), a.id);
                ModelFile near = ModelFile.Load(a.id), far = ModelFile.Load(a.id + "-far");
                Assert.AreEqual(near.parts.Select(p => p.kind), far.parts.Select(p => p.kind), a.id + ": the far copy has the same parts, in the same order");
                Assert.Less(far.parts.Sum(p => (long)p.mesh.GetIndexCount(0)), near.parts.Sum(p => (long)p.mesh.GetIndexCount(0)) * 0.75, a.id + ": the far copy is lighter");
            }
        }
    }
}
