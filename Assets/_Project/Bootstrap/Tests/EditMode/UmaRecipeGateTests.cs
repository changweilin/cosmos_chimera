using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: docs/design/npc-uma-looks.md#替換門檻 gates 1 and 2 (ADR-0015 decision 5): moving residents onto the UMA race
    // must not lose any variety the procedural figure draws.
    public sealed class UmaRecipeGateTests
    {
        private const int PerPlanet = 1000;
        private const int Planets = 6;
        private const int TownSize = 60;
        // 暫定 (npc-uma-looks.md 替換門檻 2): share of residents of one town allowed to repeat another's recipe.
        private const float MaxTownRepeatShare = 0.01f;

        // Fields a single edit of which is not expected to change the recipe, each with the reason.
        private static readonly Dictionary<string, string> Folded = new Dictionary<string, string>
        {
            ["Look.Child"] = "a child is carried by Look.Grown and the face fields it shapes",
            ["Look.Skirt"] = "derived from Look.Cut; the lower slot reads it together with the cut",
            ["Face.Shape"] = "the face shape is already folded into the face field means",
            // Not folded, but out of this edit's reach: Rig.Pose reads height through HeightM(spec), which re-derives the
            // traits from the spec. body.height carries it; ChannelsStayInsideTheirRangesAndVary sees it vary.
            ["Traits.HeightM"] = "re-derived from the spec by HeightM",
        };

        private static NpcSpec RandomSpec(ref Pcg32 rng, ulong planet, int town)
        {
            var race = (NpcRace)rng.NextUInt((uint)Enum.GetValues(typeof(NpcRace)).Length);
            var role = (NpcRole)rng.NextUInt((uint)Enum.GetValues(typeof(NpcRole)).Length);
            var sex = (NpcSex)rng.NextUInt(2);
            var region = (ArchRegion)((planet + (ulong)town) % 6);
            var era = (ArchEra)rng.NextUInt((uint)Enum.GetValues(typeof(ArchEra)).Length);
            var borrowRegion = (ArchRegion)rng.NextUInt(6);
            var borrowEra = (ArchEra)rng.NextUInt((uint)Enum.GetValues(typeof(ArchEra)).Length);
            float age = rng.NextFloat();
            float health = rng.NextFloat();
            float stature = 6.9f * rng.NextFloat() - 3.45f;
            float bulk = 6.9f * rng.NextFloat() - 3.45f;
            ulong seed = ((ulong)rng.NextUInt() << 32) | rng.NextUInt();
            ulong culture = (planet << 20) ^ (ulong)(town + 1);
            return new NpcSpec(race, role, sex, age, health, stature, bulk, region, era, borrowRegion, borrowEra,
                rng.NextFloat(), seed, rng.NextFloat(), culture, NpcMeshes.HeritageFor(race, region, era, seed));
        }

        private static IEnumerable<NpcSpec> Residents(ulong planet, int count)
        {
            var rng = new Pcg32(0xC0FFEEul ^ planet, 0x554D41ul);
            for (int i = 0; i < count; i++)
            {
                yield return RandomSpec(ref rng, planet, i / TownSize);
            }
        }

        // REQ: npc-uma-looks.md 第 18 項 — the hem braid's colour follows Textile01 as the procedural Dress draws it.
        [Test]
        public void HemBraidColourMatchesTheProceduralBandAndFollowsTheTextile()
        {
            int braid = Array.IndexOf(NpcUmaRecipe.ColourNames, "braid");
            Assert.That(braid, Is.GreaterThanOrEqualTo(0));
            foreach (NpcSpec spec in Residents(2, 40))
            {
                NpcMeshes.UmaSample s = NpcMeshes.UmaSampleOf(spec);
                Assert.That(NpcMeshes.UmaRecipeOf(s).Colour(braid), Is.EqualTo(NpcMeshes.HemBraidOf(spec, s.Look)));
            }

            NpcSpec any = Residents(3, 1).First();
            NpcMeshes.Look look = NpcMeshes.UmaSampleOf(any).Look;
            NpcSpec plain = WithTextile(any, 0f), rich = WithTextile(any, 1f);
            Color accent = look.Accent;
            float Distance(Color c) => Mathf.Abs(c.r - accent.r) + Mathf.Abs(c.g - accent.g) + Mathf.Abs(c.b - accent.b);
            Assert.That(Distance(NpcMeshes.HemBraidOf(rich, look)), Is.LessThanOrEqualTo(Distance(NpcMeshes.HemBraidOf(plain, look))));
        }

        private static NpcSpec WithTextile(NpcSpec s, float textile01) =>
            new NpcSpec(s.Race, s.Role, s.Sex, s.Age01, s.Health01, s.StatureZ, s.BulkZ, s.Region, s.Era, s.BorrowRegion,
                s.BorrowEra, s.BorrowShare, s.Seed, textile01, s.CultureSeed, s.Heritage);

        [Test]
        public void SameSpecGivesSameRecipe()
        {
            foreach (NpcSpec spec in Residents(1, 50))
            {
                Assert.That(NpcMeshes.UmaRecipeOf(spec).Key(), Is.EqualTo(NpcMeshes.UmaRecipeOf(spec).Key()));
            }
        }

        [Test]
        public void ChannelNamesAreUnique()
        {
            var names = NpcMeshes.UmaChannels.Select(c => c.Name).ToList();
            Assert.That(names.Distinct().Count(), Is.EqualTo(names.Count));
        }

        // REQ: ADR-0014 / ADR-0015 — the Blender race baker (_UMA/Npc/race_channels.json) and the mapper must
        // agree on every channel, or a DNA value would have nothing to drive.
        [Test]
        public void RaceChannelTableMatchesTheMapper()
        {
            string path = System.IO.Path.Combine(Application.dataPath, "_Project", "Art", "Characters", "_UMA", "Npc", "race_channels.json");
            var table = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(path));
            var inTable = new HashSet<string>(((Newtonsoft.Json.Linq.JObject)table["channels"]).Properties().Select(p => p.Name));
            var inMapper = new HashSet<string>(NpcMeshes.UmaChannels.Select(c => c.Name));
            Assert.That(inMapper.Except(inTable), Is.Empty, "mapper channels missing from race_channels.json");
            Assert.That(inTable.Except(inMapper), Is.Empty, "race_channels.json channels the mapper never sets");
        }

        // Gate 1, completeness: every field Build draws is named by a channel or by the recipe's slots and colours.
        [Test]
        public void EverySampledFieldIsCarried()
        {
            var sources = new HashSet<string>(NpcMeshes.UmaChannels.SelectMany(c => c.Source.Split(',')));
            var missing = new List<string>();
            foreach ((string prefix, Type type) in SampledTypes())
            {
                foreach (FieldInfo f in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    string name = prefix + "." + f.Name;
                    bool viaSlotOrColour = f.FieldType == typeof(Color) || f.FieldType == typeof(bool) || f.FieldType.IsEnum ||
                                           f.FieldType == typeof(int);
                    bool rigPose = type == typeof(NpcMeshes.Rig) && (f.FieldType == typeof(Unity.Mathematics.float3) ||
                                                                      f.FieldType == typeof(NpcMeshes.ArmPose));
                    if (!sources.Contains(name) && !viaSlotOrColour && !rigPose && !Folded.ContainsKey(name))
                    {
                        missing.Add(name);
                    }
                }
            }

            Assert.That(missing, Is.Empty, "fields with no UMA channel: " + string.Join(", ", missing));
        }

        // Gate 1, sensitivity: an edit of one look, face or trait field alone changes the recipe.
        [Test]
        public void EditingOneFieldChangesTheRecipe()
        {
            NpcSpec spec = FindSpec(s => s.Look.Beard && s.Look.Hat && s.Look.Piece && !s.Traits.Furred && s.Look.HairStyle != 4);
            NpcMeshes.UmaSample baseSample = NpcMeshes.UmaSampleOf(spec);
            string baseKey = NpcMeshes.UmaRecipeOf(baseSample).Key();
            var unchanged = new List<string>();

            foreach (FieldInfo f in typeof(NpcMeshes.Look).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object boxed = baseSample.Look;
                f.SetValue(boxed, Nudge(f, f.GetValue(boxed)));
                NpcMeshes.UmaSample s = NpcMeshes.UmaSampleOf(spec, baseSample.Traits, (NpcMeshes.Look)boxed);
                Check("Look." + f.Name, s);
            }

            foreach (FieldInfo f in typeof(NpcMeshes.Face).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                NpcMeshes.UmaSample s = baseSample;
                object boxed = s.Face;
                f.SetValue(boxed, Nudge(f, f.GetValue(boxed)));
                s.Face = (NpcMeshes.Face)boxed;
                Check("Face." + f.Name, s);
            }

            foreach (FieldInfo f in typeof(NpcMeshes.Traits).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object boxed = baseSample.Traits;
                f.SetValue(boxed, Nudge(f, f.GetValue(boxed)));
                // Furred alone hides the hair slot; Fat is a mean the look already drew from, so re-pose with the drawn look.
                NpcMeshes.UmaSample s = NpcMeshes.UmaSampleOf(spec, (NpcMeshes.Traits)boxed, baseSample.Look);
                Check("Traits." + f.Name, s);
            }

            Assert.That(unchanged, Is.Empty, "edits that leave the recipe unchanged: " + string.Join(", ", unchanged));

            void Check(string name, in NpcMeshes.UmaSample s)
            {
                if (Folded.ContainsKey(name))
                {
                    return;
                }

                if (NpcMeshes.UmaRecipeOf(s).Key() == baseKey)
                {
                    unchanged.Add(name);
                }
            }
        }

        // Gate 2, no clamping: on fresh seeds every channel stays inside the range its DNA converter must cover, and
        // every channel actually varies.
        [Test]
        public void ChannelsStayInsideTheirRangesAndVary()
        {
            int n = NpcMeshes.UmaChannels.Count;
            var lo = Enumerable.Repeat(float.MaxValue, n).ToArray();
            var hi = Enumerable.Repeat(float.MinValue, n).ToArray();
            var outside = new List<string>();
            for (ulong planet = 100; planet < 100 + Planets; planet++)
            {
                foreach (NpcSpec spec in Residents(planet, PerPlanet))
                {
                    NpcUmaRecipe r = NpcMeshes.UmaRecipeOf(spec);
                    for (int i = 0; i < n; i++)
                    {
                        float v = r.Dna(i);
                        lo[i] = Math.Min(lo[i], v);
                        hi[i] = Math.Max(hi[i], v);
                        NpcMeshes.UmaChannel c = NpcMeshes.UmaChannels[i];
                        // Values on a clamp bound come out a float ulp past it (0.6 × 1.08); far below save precision.
                        float eps = 1e-4f * (c.Max - c.Min);
                        if (float.IsNaN(v) || v < c.Min - eps || v > c.Max + eps)
                        {
                            outside.Add($"{c.Name}={v:0.####} ({spec.Race})");
                        }
                    }
                }
            }

            var flat = Enumerable.Range(0, n).Where(i => hi[i] - lo[i] <= 1e-6f).Select(i => NpcMeshes.UmaChannels[i].Name).ToList();
            Assert.That(outside.Distinct().Take(20), Is.Empty, "values outside the declared range");
            Assert.That(flat, Is.Empty, "channels that never vary");
        }

        // REQ: characters.md#路人-npc (眉毛粗細、唇厚 σ 20 %) — a negative thickness turns the brow or lip inside out on the
        // procedural head and is meaningless as a blendshape weight.
        [Test]
        public void BrowAndLipThicknessStayPositive()
        {
            for (ulong planet = 300; planet < 300 + Planets; planet++)
            {
                foreach (NpcSpec spec in Residents(planet, PerPlanet))
                {
                    NpcMeshes.Face f = NpcMeshes.UmaSampleOf(spec).Face;
                    Assert.That(f.BrowThick, Is.GreaterThan(0f), spec.Race + " brow");
                    Assert.That(f.LipUp, Is.GreaterThan(0f), spec.Race + " upper lip");
                    Assert.That(f.LipLow, Is.GreaterThan(0f), spec.Race + " lower lip");
                }
            }
        }

        // Gate 2, repeats: residents of one town are told apart at save precision.
        [Test]
        public void TownsRarelyRepeatARecipe()
        {
            for (ulong planet = 200; planet < 200 + Planets; planet++)
            {
                foreach (IGrouping<int, NpcSpec> town in Residents(planet, PerPlanet).Select((s, i) => (s, i))
                             .GroupBy(x => x.i / TownSize, x => x.s))
                {
                    var keys = town.Select(s => NpcMeshes.UmaRecipeOf(s).Key()).ToList();
                    int repeats = keys.Count - keys.Distinct().Count();
                    Assert.That(repeats, Is.LessThanOrEqualTo((int)(MaxTownRepeatShare * keys.Count)),
                        $"planet {planet} town {town.Key}");
                }
            }
        }

        // REQ: npc-uma-looks.md#髮型 — the hair slot's hat key presses the hair only under headwear that covers the scalp
        // (a role's hat, or an era hat other than a band, a visor or bare goggles); horned and crested races wear none.
        [Test]
        public void HairIsPressedOnlyUnderHeadwearThatCoversTheScalp()
        {
            int hatted = 0, bareHeadwear = 0;
            for (ulong planet = 400; planet < 400 + Planets; planet++)
            {
                foreach (NpcSpec spec in Residents(planet, PerPlanet))
                {
                    var look = NpcMeshes.UmaSampleOf(spec).Look;
                    NpcUmaRecipe recipe = NpcMeshes.UmaRecipeOf(spec);
                    bool roleHat = spec.Role == NpcRole.Farmer || spec.Role == NpcRole.Miner || spec.Role == NpcRole.Guard ||
                                   spec.Role == NpcRole.Performer || spec.Role == NpcRole.Leader || spec.Role == NpcRole.Healer;
                    bool crowned = spec.Race == NpcRace.Demon || spec.Race == NpcRace.Dragonkin || spec.Race == NpcRace.Avian ||
                                   spec.Race == NpcRace.Werewolf || spec.Race == NpcRace.Merfolk || spec.Race == NpcRace.Angel ||
                                   spec.Race == NpcRace.Lizardfolk;
                    if (!look.Hat && !roleHat)
                        Assert.That(recipe.Hatted, Is.False, "bareheaded");
                    if (look.Hat && !roleHat && (crowned || look.HeadEra == ArchEra.Primal || look.HeadEra == ArchEra.Future))
                    {
                        Assert.That(recipe.Hatted, Is.False, $"{spec.Race} {look.HeadEra} headwear leaves the scalp bare");
                        bareHeadwear++;
                    }
                    if (roleHat)
                        Assert.That(recipe.Hatted, Is.True, "a role's hat covers the scalp");
                    hatted += recipe.Hatted ? 1 : 0;
                }
            }

            Assert.That(hatted, Is.GreaterThan(0));
            Assert.That(bareHeadwear, Is.GreaterThan(0));
        }

        // REQ: npc-uma-looks.md#髮型 — half the zombies have lost their hair, and the recipe wears no hair slot for them.
        [Test]
        public void AboutHalfTheZombiesAreBald()
        {
            int zombies = 0, bald = 0;
            for (ulong planet = 500; planet < 500 + Planets; planet++)
            {
                foreach (NpcSpec spec in Residents(planet, PerPlanet))
                {
                    if (spec.Race != NpcRace.Zombie || NpcMeshes.UmaSampleOf(spec).Look.HairStyle == 4)
                        continue;
                    zombies++;
                    bald += NpcMeshes.UmaRecipeOf(spec).Hair == null ? 1 : 0;
                }
            }

            Assume.That(zombies, Is.GreaterThan(40), "enough zombies drawn");
            Assert.That(bald / (float)zombies, Is.InRange(0.35f, 0.65f));
        }

        // REQ: npc-uma-looks.md#獸頭 — the snout and ruff keys carry the procedural head's continuous draws: every weight
        // lies in [0, 1] and spans most of it; races without the key leave it at 0, and humanoids carry no beast head.
        // REQ: npc-uma-looks.md#服裝 (Q-A26 = A) — every cut slot a resident draws is one the forge builds, every built one
        // is drawn, and the hem, ease, skirt length and flare weights stay on their keys and reach both ends; the braid band
        // width follows the textile on every outfit that has a band.
        [Test]
        public void CutSlotsAreBuiltAndTheirKeysSpan()
        {
            var built = new HashSet<string>(NpcMeshes.CutSlotNames);
            Assert.That(built.Count, Is.EqualTo(NpcMeshes.CutSlotNames.Count), "names unique");
            var drawn = new HashSet<string>();
            var unknown = new SortedSet<string>();
            float hemLo = 1f, hemHi = 0f, easeLo = 1f, easeHi = 0f, fallLo = 1f, fallHi = 0f, flareLo = 1f, flareHi = 0f;
            for (ulong planet = 900; planet < 900 + Planets; planet++)
            {
                foreach (NpcSpec spec in Residents(planet, PerPlanet))
                {
                    NpcUmaRecipe r = NpcMeshes.UmaRecipeOf(spec);
                    NpcMeshes.Look l = NpcMeshes.UmaSampleOf(spec).Look;
                    // Wings, tails and capes ride along in Extras; AppendageSlotsMatchTheRace covers them.
                    foreach (string slot in new[] { r.Upper, r.Lower }.Concat(r.Extras.Except(NpcMeshes.AppendageSlotsOf(spec.Race))))
                    {
                        if (slot == null)
                        {
                            continue;
                        }

                        drawn.Add(slot);
                        if (!built.Contains(slot))
                        {
                            unknown.Add(slot);
                        }
                    }

                    Assert.That(r.Upper, Is.Not.Null);
                    Assert.That(r.Lower == null, Is.EqualTo(!l.Skirt && l.LowerEra == ArchEra.Primal), "bare legs only for primal trousers");
                    Assert.That(r.Extras.Distinct().Count(), Is.EqualTo(r.Extras.Count));
                    NpcGarmentFit f = r.Fit;
                    foreach (float w in new[] { f.Hem, f.Ease, f.Fall, f.Flare, f.Border })
                    {
                        Assert.That(w, Is.InRange(0f, 1f));
                    }

                    if (!l.Skirt)
                    {
                        Assert.That(f.Fall + f.Flare, Is.EqualTo(0f));
                    }

                    if (l.Cut != NpcMeshes.Cut.Robe || l.Skirt)
                    {
                        Assert.That(f.Border, Is.EqualTo(spec.Textile01).Within(1e-6f), "the braid band follows the textile");
                    }

                    if (l.Cut == NpcMeshes.Cut.Tunic)
                    {
                        hemLo = Math.Min(hemLo, f.Hem);
                        hemHi = Math.Max(hemHi, f.Hem);
                        easeLo = Math.Min(easeLo, f.Ease);
                        easeHi = Math.Max(easeHi, f.Ease);
                    }

                    if (l.Cut == NpcMeshes.Cut.Dress)
                    {
                        fallLo = Math.Min(fallLo, f.Fall);
                        fallHi = Math.Max(fallHi, f.Fall);
                        flareLo = Math.Min(flareLo, f.Flare);
                        flareHi = Math.Max(flareHi, f.Flare);
                    }
                }
            }

            Assert.That(unknown, Is.Empty, "slots the forge does not build: " + string.Join(", ", unknown));
            Assert.That(built.Except(drawn), Is.Empty, "built slots nobody draws");
            Assert.That(hemLo, Is.LessThan(0.1f));
            Assert.That(hemHi, Is.GreaterThan(0.75f));
            Assert.That(easeLo, Is.LessThan(0.1f));
            Assert.That(easeHi, Is.GreaterThan(0.9f));
            Assert.That(fallLo, Is.LessThan(0.1f));
            Assert.That(fallHi, Is.GreaterThan(0.9f));
            Assert.That(flareLo, Is.LessThan(0.1f));
            Assert.That(flareHi, Is.GreaterThan(0.9f));
        }

        // REQ: npc-uma-looks.md#翼尾披風 (row 15) — every resident of a winged, tailed or caped race wears that race's slots
        // after its cut extras, and no other race wears any; the procedural parts BuildParts overlays leave them out.
        [Test]
        public void AppendageSlotsMatchTheRace()
        {
            foreach (NpcRace race in System.Enum.GetValues(typeof(NpcRace)))
            {
                string[] own = NpcMeshes.AppendageSlotsOf(race);
                Assert.That(own.Any(s => s.StartsWith("wings_")), Is.EqualTo(NpcMeshes.WingedRaces.Contains(race)), race + " wings");
                Assert.That(own.Any(s => s.StartsWith("tail_")), Is.EqualTo(NpcMeshes.TailedRaces.Contains(race)), race + " tail");
                Assert.That(own.Contains("cape_Vampire"), Is.EqualTo(race == NpcRace.Vampire), race + " cape");
            }

            foreach (NpcSpec spec in Residents(900, PerPlanet))
            {
                NpcUmaRecipe r = NpcMeshes.UmaRecipeOf(spec);
                string[] own = NpcMeshes.AppendageSlotsOf(spec.Race);
                Assert.That(r.Extras.Skip(r.Extras.Count - own.Length), Is.EqualTo(own), spec.Race.ToString());
                Assert.That(r.Extras.Take(r.Extras.Count - own.Length).Any(s => s.StartsWith("wings_") || s.StartsWith("tail_") || s.StartsWith("cape_")),
                    Is.False);
            }
        }

        [Test]
        public void BeastHeadWeightsSpanTheirKeys()
        {
            float snoutLo = 1f, snoutHi = 0f, ruffLo = 1f, ruffHi = 0f;
            int muzzles = 0, darker = 0;
            for (ulong planet = 700; planet < 700 + Planets; planet++)
            {
                foreach (NpcSpec spec in Residents(planet, PerPlanet))
                {
                    NpcUmaRecipe r = NpcMeshes.UmaRecipeOf(spec);
                    NpcBeastHead b = r.Beast;
                    Assert.That(b.Snout, Is.InRange(0f, 1f));
                    Assert.That(b.Ruff, Is.InRange(0f, 1f));
                    if (r.HeadSlot == null)
                    {
                        Assert.That(b.Snout + b.Ruff, Is.EqualTo(0f), spec.Race.ToString());
                        continue;
                    }
                    bool snouted = spec.Race == NpcRace.Werewolf || spec.Race == NpcRace.Lizardfolk || spec.Race == NpcRace.Dragonkin ||
                                   spec.Race == NpcRace.Simian || spec.Race == NpcRace.Oxhead || spec.Race == NpcRace.Horseface;
                    if (!snouted)
                        Assert.That(b.Snout, Is.EqualTo(0f), spec.Race.ToString());
                    else
                    {
                        snoutLo = Math.Min(snoutLo, b.Snout);
                        snoutHi = Math.Max(snoutHi, b.Snout);
                    }
                    if (spec.Race != NpcRace.Werewolf)
                    {
                        Assert.That(b.Ruff, Is.EqualTo(0f), spec.Race.ToString());
                        continue;
                    }
                    ruffLo = Math.Min(ruffLo, b.Ruff);
                    ruffHi = Math.Max(ruffHi, b.Ruff);
                    Color skin = NpcMeshes.UmaSampleOf(spec).Look.Skin;
                    muzzles++;
                    darker += b.Muzzle.r < skin.r ? 1 : 0;
                }
            }

            Assume.That(muzzles, Is.GreaterThan(30), "enough werewolves drawn");
            Assert.That(snoutLo, Is.LessThan(0.1f));
            Assert.That(snoutHi, Is.GreaterThan(0.9f));
            Assert.That(ruffLo, Is.LessThan(0.1f));
            Assert.That(ruffHi, Is.GreaterThan(0.9f));
            Assert.That(darker / (float)muzzles, Is.InRange(0.3f, 0.7f), "muzzles lighter or darker about evenly");
        }

        // REQ: npc-uma-looks.md#臉部痕跡 — fur, feathers and scales take none of the human kinds: about half the beast faces
        // carry one or two of spots or stripes, eye patches and a single old scar.
        [Test]
        public void BeastMarksShowOnAboutHalfTheBeasts()
        {
            int beasts = 0, marked = 0;
            var seen = new int[4];
            for (ulong planet = 900; planet < 900 + Planets; planet++)
            {
                foreach (NpcSpec spec in Residents(planet, PerPlanet))
                {
                    NpcUmaRecipe r = NpcMeshes.UmaRecipeOf(spec);
                    if (r.HeadSlot == null)
                        continue;
                    NpcFaceMarks m = r.Marks;
                    beasts++;
                    Assert.That(m.Blush, Is.Zero);
                    Assert.That(m.Moles | m.Acne, Is.Zero);
                    Assert.That(m.Bags > 0f && m.Crows > 0f, Is.False, "one scar at most");
                    float[] kinds = { m.Freckles, m.Circles, m.Crows, m.Bags };
                    Assert.That(kinds, Has.All.InRange(0f, 1f));
                    int n = kinds.Count(x => x > 0f);
                    Assert.That(n, Is.InRange(0, 2));
                    marked += n > 0 ? 1 : 0;
                    for (int k = 0; k < 4; k++)
                        seen[k] += kinds[k] > 0f ? 1 : 0;
                }
            }

            Assume.That(beasts, Is.GreaterThan(100), "enough beasts drawn");
            Assert.That(marked / (float)beasts, Is.InRange(0.4f, 0.6f), "about half the beast faces are marked");
            Assert.That(seen, Has.All.GreaterThan(0), "every beast kind shows");
        }

        // REQ: npc-uma-looks.md#臉部痕跡 — about half the faces carry one to three skin marks; a skeleton carries none, a
        // beast head only its own kinds (BeastMarksShowOnAboutHalfTheBeasts); marks lean with age.
        [Test]
        public void FaceMarksShowOnAboutHalfTheFacesAndLeanWithAge()
        {
            int faces = 0, marked = 0, youngAcne = 0, young = 0, oldCrows = 0, old = 0;
            for (ulong planet = 1; planet <= Planets; planet++)
            {
                foreach (NpcSpec spec in Residents(planet, PerPlanet))
                {
                    NpcFaceMarks m = NpcMeshes.UmaRecipeOf(spec).Marks;
                    if (spec.Race == NpcRace.Skeleton)
                    {
                        Assert.That(m.Any, Is.False, "a skull carries no skin marks");
                        continue;
                    }
                    if (spec.Race == NpcRace.Android || spec.Race == NpcRace.Automaton)
                    {
                        Assert.That(m.Any, Is.False, "a machine's skin carries no organic marks");
                        continue;
                    }
                    if (NpcMeshes.UmaRecipeOf(spec).HeadSlot != null)
                        continue;

                    faces++;
                    float[] soft = { m.Blush, m.Freckles, m.Bags, m.Circles, m.Crows };
                    Assert.That(soft, Has.All.InRange(0f, 1f));
                    int kinds = soft.Count(x => x > 0f) + (m.Moles != 0u ? 1 : 0) + (m.Acne != 0u ? 1 : 0);
                    Assert.That(kinds, Is.InRange(0, 3));
                    Assert.That(m.Moles >> NpcFaceMarks.MoleSites, Is.Zero, "mole bits stay inside the painted sites");
                    Assert.That(m.Acne >> NpcFaceMarks.AcneSites, Is.Zero, "acne bits stay inside the painted sites");
                    if (m.Moles != 0u)
                        Assert.That(Bits(m.Moles), Is.InRange(1, 3));
                    if (m.Acne != 0u)
                        Assert.That(Bits(m.Acne), Is.InRange(3, 8));
                    if (kinds > 0)
                        marked++;
                    if (spec.Age01 < 0.2f)
                    {
                        young++;
                        youngAcne += m.Acne != 0u ? 1 : 0;
                    }
                    else if (spec.Age01 > 0.8f)
                    {
                        old++;
                        oldCrows += m.Crows > 0f ? 1 : 0;
                    }
                }
            }

            Assert.That(marked / (float)faces, Is.InRange(0.45f, 0.55f), "about half the faces are marked");
            Assert.That(youngAcne / (float)young, Is.GreaterThan(0.05f), "acne shows in youth");
            Assert.That(oldCrows / (float)old, Is.GreaterThan(0.1f), "crow's feet show in old age");
            var spec0 = Residents(1, 1).First();
            Assert.That(NpcMeshes.UmaRecipeOf(spec0).Key(), Is.EqualTo(NpcMeshes.UmaRecipeOf(spec0).Key()), "same spec, same marks");
        }

        private static int Bits(uint x)
        {
            int n = 0;
            for (; x != 0u; x &= x - 1u)
                n++;
            return n;
        }

        // REQ: npc-uma-looks.md#眼睛 — eye type, size and colour differ between races and between residents of one race.
        [Test]
        public void EyesVaryWithinAndAcrossRaces()
        {
            var byRace = new Dictionary<NpcRace, List<NpcEyes>>();
            int oddPure = 0, oddMixed = 0;
            for (ulong planet = 1; planet <= Planets; planet++)
            {
                foreach (NpcSpec spec in Residents(planet, PerPlanet))
                {
                    NpcEyes e = NpcMeshes.UmaRecipeOf(spec).Eyes;
                    Assert.That(e.IrisScale, Is.InRange(0.6f, 1f));
                    Assert.That(e.PupilScale, Is.InRange(0.7f, 1.3f));
                    Assert.That(e.Glow, Is.InRange(0f, 1f));
                    bool odd = (Color32)e.Left is var l && (Color32)e.Right is var r && (l.r != r.r || l.g != r.g || l.b != r.b);
                    if (odd)
                    {
                        if (spec.Heritage.BloodLines == 0) oddPure++;
                        else oddMixed++;
                    }

                    if (!byRace.TryGetValue(spec.Race, out var list))
                    {
                        byRace[spec.Race] = list = new List<NpcEyes>();
                    }

                    list.Add(e);
                }
            }

            Assert.That(oddPure, Is.Zero, "odd eyes come only from a blood line");
            Assert.That(oddMixed, Is.Positive, "some mixed residents have odd eyes");
            var commonest = new HashSet<NpcEyeType>();
            var meanIris = new List<float>();
            foreach (var (race, eyes) in byRace.Select(kv => (kv.Key, kv.Value)))
            {
                int colours = eyes.Select(e => ((Color32)e.Left).GetHashCode()).Distinct().Count();
                Assert.That(colours, Is.GreaterThanOrEqualTo(10), $"{race}: iris colours");
                float mean = eyes.Average(e => e.IrisScale);
                float sd = Mathf.Sqrt(eyes.Average(e => (e.IrisScale - mean) * (e.IrisScale - mean)));
                Assert.That(sd, Is.GreaterThan(0.02f), $"{race}: iris size varies");
                meanIris.Add(mean);
                var types = eyes.GroupBy(e => e.Type).OrderByDescending(g => g.Count()).ToList();
                commonest.Add(types[0].Key);
                if (race != NpcRace.Human && race != NpcRace.Dwarf && race != NpcRace.Skeleton && race != NpcRace.Automaton)
                {
                    Assert.That(types.Count, Is.GreaterThanOrEqualTo(2), $"{race}: eye types");
                }
            }

            Assert.That(commonest.Count, Is.GreaterThanOrEqualTo(4), "races lean to different eye types");
            Assert.That(meanIris.Max() - meanIris.Min(), Is.GreaterThan(0.15f), "races differ in iris size");
        }

        // Diagnostic for re-deriving the declared ranges after the sampling changes: prints the observed span per channel.
        [Test, Explicit("diagnostic")]
        public void ProbeChannelSpans()
        {
            int n = NpcMeshes.UmaChannels.Count;
            var lo = Enumerable.Repeat(float.MaxValue, n).ToArray();
            var hi = Enumerable.Repeat(float.MinValue, n).ToArray();
            for (ulong planet = 0; planet < 20; planet++)
            {
                foreach (NpcSpec spec in Residents(planet, PerPlanet))
                {
                    NpcUmaRecipe r = NpcMeshes.UmaRecipeOf(spec);
                    for (int i = 0; i < n; i++)
                    {
                        lo[i] = Math.Min(lo[i], r.Dna(i));
                        hi[i] = Math.Max(hi[i], r.Dna(i));
                    }
                }
            }

            var sb = new StringBuilder();
            for (int i = 0; i < n; i++)
            {
                sb.AppendLine($"UMAPROBE {NpcMeshes.UmaChannels[i].Name} {lo[i]:0.#####} {hi[i]:0.#####}");
            }

            Debug.Log(sb.ToString());
        }

        private static IEnumerable<(string, Type)> SampledTypes()
        {
            yield return ("Traits", typeof(NpcMeshes.Traits));
            yield return ("Look", typeof(NpcMeshes.Look));
            yield return ("Rig", typeof(NpcMeshes.Rig));
            yield return ("Face", typeof(NpcMeshes.Face));
        }

        private static NpcSpec FindSpec(Func<NpcMeshes.UmaSample, bool> want)
        {
            foreach (NpcSpec spec in Residents(7, 20000))
            {
                if (want(NpcMeshes.UmaSampleOf(spec)))
                {
                    return spec;
                }
            }

            Assert.Fail("no resident matches");
            return default;
        }

        private static object Nudge(FieldInfo f, object v)
        {
            Type t = f.FieldType;
            if (t == typeof(float))
            {
                return (float)v + 0.05f;
            }

            if (t == typeof(bool))
            {
                return !(bool)v;
            }

            if (t == typeof(int))
            {
                // Hair and beard styles index slot tables; step within them, skipping the bald hair style.
                int i = (int)v + 1;
                return f.Name == "HairStyle" ? (i == 4 ? 5 : i % 9) : f.Name == "BeardStyle" ? i % 6 : i;
            }

            if (t == typeof(Color))
            {
                Color c = (Color)v;
                return new Color(1f - c.r, 1f - c.g, 1f - c.b, c.a);
            }

            if (t.IsEnum)
            {
                Array values = Enum.GetValues(t);
                int at = Array.IndexOf(values, v);
                return values.GetValue((at + 1) % values.Length);
            }

            throw new NotSupportedException(f.Name + " of " + t);
        }
    }
}
