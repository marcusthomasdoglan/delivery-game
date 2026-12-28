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
        [TestCase(1)]
        public void ClearingDoesNotChangeHash(int seed)
        {
            var go = new GameObject("RainforestTest"); var settings = ScriptableObject.CreateInstance<RainforestMapSettings>();
            try
            {
                var generator = go.AddComponent<RainforestMapGenerator>(); generator.Settings = settings; generator.GenerateOnPlay = false;
                int events = 0; generator.MapReady += _ => events++;
                generator.Generate(seed); string first = generator.LayoutHash; ulong dressing = generator.Dressing.Hash; generator.Clear(); generator.Generate(seed);
                Assert.AreEqual(dressing, generator.Dressing.Hash);
                Assert.AreEqual(first, generator.LayoutHash); Assert.AreEqual(2, events);
                Assert.AreEqual(seed, generator.CurrentLayout.Seed);
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(settings); }
        }
        [Test]
        public void SeedOneHasValidLayoutAndDressing()
        {
            var go = new GameObject("RainforestTest");
            var settings = ScriptableObject.CreateInstance<RainforestMapSettings>();
            try
            {
                var generator = go.AddComponent<RainforestMapGenerator>();
                generator.Settings = settings;
                generator.GenerateOnPlay = false;
                generator.Generate(1);
                var result = RainforestValidation.Check(generator);
                generator.Dressing.Validate(result);
                Assert.IsTrue(result.Passed, result.ToString());
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(settings); }
        }
    }
}
#endif
