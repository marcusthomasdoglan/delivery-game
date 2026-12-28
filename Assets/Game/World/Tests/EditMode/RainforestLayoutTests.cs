#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

namespace DeliveryGame.World.Tests
{
    // No asmdef is introduced into this assembly-free project. The identical checks
    // are always executable through RainforestSetup.Validate, even when Unity's
    // predefined assembly does not enable UNITY_INCLUDE_TESTS / NUnit references.
    public sealed class RainforestLayoutTests
    {
        [TestCase(1)] [TestCase(42)] [TestCase(12345)] [TestCase(-7)]
        public void ClearingDoesNotChangeHash(int seed)
        {
            var go = new GameObject("RainforestTest"); var settings = ScriptableObject.CreateInstance<RainforestMapSettings>();
            try
            {
                var generator = go.AddComponent<RainforestMapGenerator>(); generator.Settings = settings; generator.GenerateOnPlay = false;
                int events = 0; generator.MapReady += _ => events++;
                generator.Generate(seed); string first = generator.LayoutHash; generator.Clear(); generator.Generate(seed);
                Assert.AreEqual(first, generator.LayoutHash); Assert.AreEqual(2, events);
                Assert.AreEqual(seed, generator.CurrentLayout.Seed);
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(settings); }
        }
        [Test]
        public void AcceptanceSeedsHaveDistinctValidLayouts()
        {
            var hashes = new System.Collections.Generic.HashSet<string>();
            var go = new GameObject("RainforestTest"); var settings = ScriptableObject.CreateInstance<RainforestMapSettings>();
            try
            {
                var generator = go.AddComponent<RainforestMapGenerator>(); generator.Settings = settings; generator.GenerateOnPlay = false;
                for (int seed = 1; seed <= 20; seed++)
                {
                    generator.Generate(seed); Assert.IsTrue(hashes.Add(generator.LayoutHash), "Repeated seed layout hash");
                    var result = RainforestValidation.Check(generator); Assert.IsTrue(result.Passed, "Seed " + seed + "\n" + result);
                }
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(settings); }
        }
    }
}
#endif
