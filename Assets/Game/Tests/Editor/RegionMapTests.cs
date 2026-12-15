using NUnit.Framework;
using UnityEngine;

namespace PotionGiant.Tests
{
    public class RegionMapTests
    {
        [SetUp]
        public void NoHeightData() { RegionMap.SetHeightData(null); }

        [Test]
        public void ClockTowerIsInTheVillage()
        {
            // Blender (0, 90) is on the village centre line; the imported FBX puts it at Unity (0, y, -90).
            Vector3 p = RegionMap.FromBlender(0f, 90f, 0f);
            Assert.AreEqual(0f, p.x, 1e-4f);
            Assert.AreEqual(-90f, p.z, 1e-4f);
            Assert.AreEqual(Region.Village, RegionMap.RegionAt(p));
            Assert.AreEqual(5f, RegionMap.AnalyticHeight(p.x, p.z), 0.3f);
        }

        [Test]
        public void RegionCentresMapToTheirRegion()
        {
            for (int i = 0; i < RegionMap.RegionCount; i++)
            {
                Region r = (Region)i;
                Assert.AreEqual(r, RegionMap.RegionAt(RegionMap.Point(r, 80f)), r.ToString());
                Assert.AreEqual(r, RegionMap.RegionAt(RegionMap.Point(r, 80f, 30f)), r + " +30");
                Assert.AreEqual(r, RegionMap.RegionAt(RegionMap.Point(r, 80f, -30f)), r + " -30");
            }
        }

        [Test]
        public void WeightsSumToOne()
        {
            var w = new float[5];
            for (int a = 0; a < 360; a += 7)
            {
                float x = 70f * Mathf.Cos(a * Mathf.Deg2Rad), z = 70f * Mathf.Sin(a * Mathf.Deg2Rad);
                RegionMap.Weights(x, z, w);
                Assert.AreEqual(1f, w[0] + w[1] + w[2] + w[3] + w[4], 1e-4f);
            }
        }

        [Test]
        public void RadialProfile()
        {
            Assert.Less(RegionMap.AnalyticHeight(0f, 5f), -9f, "pit floor");
            Assert.AreEqual(5f, RegionMap.AnalyticHeight(0f, -26f), 0.05f, "ring road");
            Vector3 plateau = RegionMap.Point(Region.Cliffs, 120f);
            Assert.AreEqual(20f, RegionMap.AnalyticHeight(plateau.x, plateau.z), 0.2f, "cliff plateau");
            Vector3 swamp = RegionMap.Point(Region.Swamp, 90f);
            Assert.Less(RegionMap.AnalyticHeight(swamp.x, swamp.z), 1f, "swamp is low");
            Vector3 sea = RegionMap.Point(Region.Forest, 165f);
            Assert.Less(RegionMap.AnalyticHeight(sea.x, sea.z), -3f, "sea floor");
            Assert.IsTrue(RegionMap.OnCliffPlateau(plateau));
            Assert.IsTrue(RegionMap.InPit(new Vector3(3f, 0f, 3f)));
            Assert.IsTrue(RegionMap.OnRingRoad(new Vector3(0f, 5f, -26f)));
        }

        [Test]
        public void GiantFacesPlusZ()
        {
            // The giant faces Blender -Y, which must be Unity +Z.
            Vector3 f = RegionMap.FromBlender(0f, -1f, 0f);
            Assert.AreEqual(1f, f.z, 1e-5f);
        }
    }
}
