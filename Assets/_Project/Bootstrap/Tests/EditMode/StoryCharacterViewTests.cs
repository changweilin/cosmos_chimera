using Cosmimera.Bootstrap.Demo;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class StoryCharacterViewTests
    {
        [Test]
        public void SeedFor_IsStableAndAliasAware()
        {
            Assert.AreEqual(StoryCharacterView.SeedFor("chr_roen"), StoryCharacterView.SeedFor("luo_en"));
            Assert.AreNotEqual(StoryCharacterView.SeedFor("chr_roen"), StoryCharacterView.SeedFor("chr_yeh_chengxi"));
        }

        [Test]
        public void SpecForStoryCharacter_IsHumanAndDeterministic()
        {
            ulong seed = StoryCharacterView.SeedFor("chr_amemori_sumiha");
            NpcSpec a = NpcMeshes.SpecForStoryCharacter(seed);
            NpcSpec b = NpcMeshes.SpecForStoryCharacter(seed);
            Assert.AreEqual(NpcRace.Human, a.Race);
            Assert.AreEqual(NpcMeshes.HeightM(a), NpcMeshes.HeightM(b));
        }

        [Test]
        public void CursorMesh_IsClosedPyramid()
        {
            Mesh m = StoryCharacterView.BuildCursorMesh();
            Assert.AreEqual(5, m.vertexCount);
            Assert.AreEqual(18, m.triangles.Length);
            Object.DestroyImmediate(m);
        }
    }
}
