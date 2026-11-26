using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UMA;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: ADR-0015, docs/design/npc-uma-looks.md#種族基底 — the built UMA races must carry every baked key and their DNA must
    // drive each key at weight (value − race mean) / per, the weight UmaRaceBaseTests.BakedKeysReachAndShowEveryResident
    // gates, so residents look on the race what the sampling drew.
    public sealed class UmaNpcRaceTests
    {
        private const string Root = "Assets/_Project/Art/Characters/_UMA/Npc";
        private const int Residents = 200;
        // Curves are evaluated in float; a weight off by 0.1 % of a key is far below one surface millimetre.
        private const float WeightTolerance = 1e-3f;

        private static JObject Table(string file) =>
            (JObject)JObject.Parse(File.ReadAllText(Path.Combine(Root, file)))["bases"];

        private static RaceData RaceOf(string id) => AssetDatabase.LoadAssetAtPath<RaceData>($"{Root}/Races/{id}/{id}.asset");

        private static IEnumerable<(NpcRace race, NpcSex sex)> Bases() =>
            UmaRaceBaseTests.Races().SelectMany(r => new[] { (r, NpcSex.Male), (r, NpcSex.Female) });

        [Test]
        public void EveryBaseHasARaceWithOneDnaPerChannel()
        {
            if (!Directory.Exists($"{Root}/Races"))
            {
                Assert.Ignore("NPC UMA races not built; run tools/build-npc-races");
            }
            var problems = new List<string>();
            foreach ((NpcRace race, NpcSex sex) in Bases())
            {
                string id = UmaRaceBaseTests.BaseId(race, sex);
                RaceData data = RaceOf(id);
                if (data == null)
                {
                    problems.Add(id + ": no race; run Cosmimera.EditorTools.NpcUmaRaces.Build");
                    continue;
                }

                data.DNACollection.LoadDictionary();
                foreach (NpcMeshes.UmaChannel c in NpcMeshes.UmaChannels)
                {
                    if (!data.DNACollection.HasDNA(c.Name))
                    {
                        problems.Add($"{id}: no DNA {c.Name}");
                    }
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        // REQ: npc-world-races.md#uma-承載 (Q-A23 A) — the automaton races wear the human base's skeleton, so they share its
        // animations and clothing, and carry every channel's DNA (bone channels move the rigid frame).
        [TestCase(NpcSex.Male)]
        [TestCase(NpcSex.Female)]
        public void AutomatonRaceStandsOnTheHumanSkeleton(NpcSex sex)
        {
            string id = UmaRaceBaseTests.BaseId(NpcRace.Automaton, sex);
            RaceData data = RaceOf(id);
            RaceData human = RaceOf(UmaRaceBaseTests.BaseId(NpcRace.Human, sex));
            if (data == null || human == null)
            {
                Assert.Ignore(id + ": no race; run tools/build-npc-races");
            }

            data.TPose.DeSerialize();
            human.TPose.DeSerialize();
            Assert.That(data.TPose.boneInfo.Select(b => b.name), Is.EquivalentTo(human.TPose.boneInfo.Select(b => b.name)));
            Assert.That(data.TPose.humanInfo.Select(h => h.boneName + "=" + h.humanName),
                Is.EquivalentTo(human.TPose.humanInfo.Select(h => h.boneName + "=" + h.humanName)));
            data.DNACollection.LoadDictionary();
            foreach (NpcMeshes.UmaChannel c in NpcMeshes.UmaChannels)
            {
                Assert.That(data.DNACollection.HasDNA(c.Name), $"{id}: no DNA {c.Name}");
            }
        }

        // The DNA default is the race mean, so a fresh avatar is the base body with every key at zero, and each resident's
        // DNA value lands each key at the weight the bake measured for it.
        [Test]
        public void DnaDrivesEveryKeyAtTheBakedWeight()
        {
            JObject bases = Table("race_bases.json");
            JObject keys = Table("race_keys.json");
            var problems = new List<string>();
            foreach ((NpcRace race, NpcSex sex) in Bases())
            {
                string id = UmaRaceBaseTests.BaseId(race, sex);
                RaceData data = RaceOf(id);
                if (data == null)
                {
                    Assert.Ignore(id + ": no race; see EveryBaseHasARaceWithOneDnaPerChannel");
                }
                data.DNACollection.LoadDictionary();
                var row = (JObject)bases[id];
                var baked = (JObject)keys[id];
                var rng = new Pcg32(0x554D41ul ^ ((ulong)race << 8) ^ (ulong)sex, 0x524143ul);
                var residents = Enumerable.Range(0, Residents)
                    .Select(_ => NpcMeshes.UmaRecipeOf(UmaRaceBaseTests.SpecOf(ref rng, race, sex, false))).ToArray();
                for (int i = 0; i < NpcMeshes.UmaChannels.Count; i++)
                {
                    NpcMeshes.UmaChannel c = NpcMeshes.UmaChannels[i];
                    float mean = (float)((JArray)row[c.Name])[0];
                    DNA dna = data.DNACollection.dnaDictionary[c.Name];
                    if (Mathf.Abs(dna.defaultValue - Mathf.Clamp01(c.Dna01(mean))) > WeightTolerance)
                    {
                        problems.Add($"{id} {c.Name}: default {dna.defaultValue} is not the race mean");
                    }

                    foreach (bool plus in new[] { true, false })
                    {
                        var per = baked[c.Name]?[plus ? "plus" : "minus"]?["per"];
                        string key = c.Name + (plus ? "+" : "-");
                        var effect = dna.effects.OfType<DNAEffect_BlendShape>().SingleOrDefault(e => e.BlendShapeName == key);
                        if (per == null || per.Type == JTokenType.Null)
                        {
                            if (effect != null)
                            {
                                problems.Add($"{id} {key}: drives a key the bake did not make");
                            }

                            continue;
                        }

                        foreach (NpcUmaRecipe r in residents)
                        {
                            float v = r.Dna(i);
                            float side = plus ? v - mean : mean - v;
                            float want = side > 0f ? side / (float)per : 0f;
                            float got = effect == null ? 0f : effect.GetMappedValue(Mathf.Clamp01(c.Dna01(v)));
                            if (Mathf.Abs(got - want) > WeightTolerance)
                            {
                                problems.Add($"{id} {key}: value {v} drives {got:0.0000}, wants {want:0.0000}");
                                break;
                            }
                        }
                    }
                }
            }

            Assert.That(problems.Take(40), Is.Empty, $"{problems.Count} problems:\n" + string.Join("\n", problems.Take(40)));
        }

        // REQ: npc-uma-looks.md#骨骼通道 — the height DNA scales the whole skeleton; the automaton frame, borrowed from
        // the human base, rides it the same way.
        [TestCase(NpcRace.Human)]
        [TestCase(NpcRace.Automaton)]
        public void HeightDnaScalesTheSkeleton(NpcRace race)
        {
            string id = UmaRaceBaseTests.BaseId(race, NpcSex.Male);
            RaceData data = RaceOf(id);
            if (data == null)
            {
                Assert.Ignore(id + ": no race; run tools/build-npc-races");
            }

            NpcMeshes.UmaChannel height = NpcMeshes.UmaChannels.First(c => c.Name == "body.height");
            float short_ = HeadHeight(data, Mathf.Clamp01(height.Dna01(1.5f)));
            float tall = HeadHeight(data, Mathf.Clamp01(height.Dna01(2.0f)));
            Assert.That(tall / short_, Is.EqualTo(2.0f / 1.5f).Within(0.03f), $"{id}: head at {short_:0.000} and {tall:0.000} m");
        }

        // Every channel of `resident` set as NpcUmaCapture sets it: the skeleton carries the head where the drawn rig
        // does. The head bone, not the top of the skin: the automaton's head is its helm, a per-resident part, so its
        // body slot ends at the neck.
        [TestCase(NpcRace.Human, 11ul)]
        [TestCase(NpcRace.Automaton, 11ul)]
        [TestCase(NpcRace.Automaton, 12ul)]
        public void GeneratedResidentCarriesItsHeadAtTheDrawnNeck(NpcRace race, ulong stream)
        {
            string id = UmaRaceBaseTests.BaseId(race, NpcSex.Male);
            RaceData data = RaceOf(id);
            if (data == null)
            {
                Assert.Ignore(id + ": no race; run tools/build-npc-races");
            }

            var rng = new Pcg32(0x48454947ul, stream);
            NpcSpec spec = UmaRaceBaseTests.SpecOf(ref rng, race, NpcSex.Male, true);
            NpcUmaRecipe resident = NpcMeshes.UmaRecipeOf(spec);
            Object.DestroyImmediate(NpcMeshes.BuildParts(spec, out NpcMeshes.Rig rig));
            float head = 0f;
            Generate(data, i => Mathf.Clamp01(NpcMeshes.UmaChannels[i].Dna01(resident.Dna(i))),
                go => head = go.GetComponentsInChildren<Transform>(true).First(t => t.name == "head").position.y);
            // 暫定: the humanoid bases' heads sit within a few per cent of the drawn rig (NpcUmaCapture before/after).
            Assert.That(head / rig.Neck.y, Is.EqualTo(1f).Within(0.08f), $"{id}: drawn neck {rig.Neck.y:0.00} m, head bone {head:0.00} m");
        }

        // World height of the head bone of an avatar generated on `data` with every DNA at its default but the height.
        private static float HeadHeight(RaceData data, float heightDna)
        {
            int heightIndex = NpcMeshes.UmaChannels.ToList().FindIndex(c => c.Name == "body.height");
            float y = 0f;
            Generate(data, i => i == heightIndex ? heightDna : (float?)null,
                go => y = go.GetComponentsInChildren<Transform>(true).First(t => t.name == "head").position.y);
            return y;
        }

        // Generates an avatar on `data` with each channel at dna(i) (null keeps the default), applies them as
        // NpcUmaCapture does, and hands it to `inspect` before destroying it.
        private static void Generate(RaceData data, System.Func<int, float?> dna, System.Action<GameObject> inspect)
        {
            var go = new GameObject("npc dna test");
            var gen = UMAAssetIndexer.Instance.Generator;
            var settings = ScriptableObject.CreateInstance<UMARendererAsset>();
            var textureMerge = ScriptableObject.CreateInstance<TextureMerge>();
            var oldCombiner = gen.meshCombiner;
            var oldRenderer = gen.defaultRendererAsset;
            var oldMerge = gen.textureMerge;
            var combiner = gen.gameObject.AddComponent<UMADefaultMeshCombiner>();
            gen.meshCombiner = combiner;
            gen.defaultRendererAsset = settings;
            gen.textureMerge = textureMerge;
            try
            {
                var uma = go.AddComponent<UMAData>();
                uma.defaultRendererAsset = settings;
                uma.umaRecipe = new UMAData.UMARecipe();
                uma.umaRecipe.SetRace(data);
                data.baseRaceRecipe.Load(uma.umaRecipe);
                uma.umaRecipe.dnaInstanceCollection = data.DNACollection.GetDefaultDNA(data);
                var values = uma.umaRecipe.dnaInstanceCollection.ToDictionary();
                for (int i = 0; i < NpcMeshes.UmaChannels.Count; i++)
                {
                    float? v = dna(i);
                    if (v.HasValue)
                    {
                        values[NpcMeshes.UmaChannels[i].Name].Value = v.Value;
                    }
                }

                uma.isMeshDirty = uma.isTextureDirty = uma.isShapeDirty = true;
                Assert.That(gen.GenerateSingleUMA(uma, false), data.name + " did not generate");
                data.DNACollection.LoadDictionary();
                for (int i = 0; i < NpcMeshes.UmaChannels.Count; i++)
                {
                    float? v = dna(i);
                    if (v.HasValue)
                    {
                        data.DNACollection.dnaDictionary[NpcMeshes.UmaChannels[i].Name].PostApply(uma, v.Value);
                    }
                }

                inspect(go);
            }
            finally
            {
                Object.DestroyImmediate(go);
                gen.meshCombiner = oldCombiner;
                gen.defaultRendererAsset = oldRenderer;
                gen.textureMerge = oldMerge;
                Object.DestroyImmediate(combiner);
                Object.DestroyImmediate(textureMerge);
                Object.DestroyImmediate(settings);
            }
        }

        // Generating through UMA proves the slots carry the keys onto the combined mesh and the DNA reaches them; one
        // humanoid-headed and one beast-headed base keep the run short (each body mesh holds about 70 keys).
        [TestCase(NpcRace.Human, NpcSex.Female)]
        [TestCase(NpcRace.Werewolf, NpcSex.Male)]
        public void GeneratedAvatarShowsTheResidentsKeys(NpcRace race, NpcSex sex)
        {
            string id = UmaRaceBaseTests.BaseId(race, sex);
            RaceData data = RaceOf(id);
            if (data == null)
            {
                Assert.Ignore(id + ": no race; see EveryBaseHasARaceWithOneDnaPerChannel");
            }
            var rng = new Pcg32(0x47454Eul, (ulong)race);
            NpcUmaRecipe resident = NpcMeshes.UmaRecipeOf(UmaRaceBaseTests.SpecOf(ref rng, race, sex, false));
            var go = new GameObject("npc race test");
            var gen = UMAAssetIndexer.Instance.Generator;
            var settings = ScriptableObject.CreateInstance<UMARendererAsset>();
            // Same harness as UMA's own ModelToRaceTests: the transient editor generator has no combiner or texture merge.
            var textureMerge = ScriptableObject.CreateInstance<TextureMerge>();
            var oldCombiner = gen.meshCombiner;
            var oldRenderer = gen.defaultRendererAsset;
            var oldMerge = gen.textureMerge;
            var combiner = gen.gameObject.AddComponent<UMADefaultMeshCombiner>();
            gen.meshCombiner = combiner;
            gen.defaultRendererAsset = settings;
            gen.textureMerge = textureMerge;
            try
            {
                var uma = go.AddComponent<UMAData>();
                uma.defaultRendererAsset = settings;
                uma.umaRecipe = new UMAData.UMARecipe();
                uma.umaRecipe.SetRace(data);
                data.baseRaceRecipe.Load(uma.umaRecipe);
                uma.umaRecipe.dnaInstanceCollection = data.DNACollection.GetDefaultDNA(data);
                uma.blendShapeSettings.ignoreBlendShapes = false;
                uma.blendShapeSettings.loadAllFrames = true;
                uma.isMeshDirty = uma.isTextureDirty = uma.isShapeDirty = true;
                Assert.That(gen.GenerateSingleUMA(uma, false), id + " did not generate");
                SkinnedMeshRenderer body = uma.GetRenderers().OrderByDescending(r => r.sharedMesh.vertexCount).First();
                data.DNACollection.LoadDictionary();
                int checkedKeys = 0;
                for (int i = 0; i < NpcMeshes.UmaChannels.Count; i++)
                {
                    NpcMeshes.UmaChannel c = NpcMeshes.UmaChannels[i];
                    DNA dna = data.DNACollection.dnaDictionary[c.Name];
                    foreach (DNAEffect_BlendShape e in dna.effects.OfType<DNAEffect_BlendShape>())
                    {
                        int index = body.sharedMesh.GetBlendShapeIndex(e.BlendShapeName);
                        if (index < 0)
                        {
                            continue;
                        }

                        float value = Mathf.Clamp01(c.Dna01(resident.Dna(i)));
                        dna.PostApply(uma, value);
                        Assert.That(body.GetBlendShapeWeight(index), Is.EqualTo(100f * e.GetMappedValue(value)).Within(0.01f),
                            $"{id} {e.BlendShapeName}");
                        checkedKeys++;
                    }
                }

                Assert.That(checkedKeys, Is.GreaterThan(40), id + ": too few keys reached the body mesh");
            }
            finally
            {
                Object.DestroyImmediate(go);
                gen.meshCombiner = oldCombiner;
                gen.defaultRendererAsset = oldRenderer;
                gen.textureMerge = oldMerge;
                Object.DestroyImmediate(combiner);
                Object.DestroyImmediate(textureMerge);
                Object.DestroyImmediate(settings);
            }
        }
    }
}
