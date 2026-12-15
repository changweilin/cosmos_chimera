using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Everything that decides one resident's mesh.</summary>
    /// <remarks>Pre: built by the constructor or <see cref="NpcMeshes.SpecFor"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct NpcSpec
    {
        /// <summary>Describes one resident.</summary>
        /// <remarks>
        /// Pre: defined enums; textile01, age01 and health01 in [0, 1]; statureZ and bulkZ in [−3.5, 3.5]; borrowShare in [0, 1];
        ///      no blood line of heritage is race.
        /// Post: properties return the arguments. Side effects: none.
        /// </remarks>
        public NpcSpec(NpcRace race, NpcRole role, NpcSex sex, float age01, float health01, float statureZ, float bulkZ,
            ArchRegion region, ArchEra era, ArchRegion borrowRegion, ArchEra borrowEra, float borrowShare, ulong seed, float textile01 = 0.5f,
            ulong cultureSeed = 0ul, NpcHeritage heritage = default, NpcArchetype archetype = default)
        {
            for (int i = 0; i < heritage.BloodLines; i++)
            {
                Contract.Requires(heritage.BloodRace(i) != race, "a blood line differs from the resident's own race");
            }

            Heritage = heritage;
            Contract.Requires(Enum.IsDefined(typeof(NpcRace), race) && Enum.IsDefined(typeof(NpcRole), role) &&
                              Enum.IsDefined(typeof(NpcSex), sex), "race, role and sex must be defined");
            Contract.Requires(Enum.IsDefined(typeof(ArchRegion), region) && Enum.IsDefined(typeof(ArchEra), era) &&
                              Enum.IsDefined(typeof(ArchRegion), borrowRegion) && Enum.IsDefined(typeof(ArchEra), borrowEra),
                "regions and eras must be defined");
            Contract.Requires(age01 >= 0f && age01 <= 1f && health01 >= 0f && health01 <= 1f && borrowShare >= 0f &&
                              borrowShare <= 1f, "age01, health01 and borrowShare in [0, 1]");
            Contract.Requires(math.abs(statureZ) <= 3.5f && math.abs(bulkZ) <= 3.5f, "statureZ and bulkZ in [-3.5, 3.5]");
            Contract.Requires(textile01 >= 0f && textile01 <= 1f, "textile01 in [0, 1]");
            Textile01 = textile01;
            CultureSeed = cultureSeed;
            Race = race;
            Role = role;
            Sex = sex;
            Age01 = age01;
            Health01 = health01;
            StatureZ = statureZ;
            BulkZ = bulkZ;
            Region = region;
            Era = era;
            BorrowRegion = borrowRegion;
            BorrowEra = borrowEra;
            BorrowShare = borrowShare;
            Seed = seed;
            Archetype = archetype;
        }

        /// <summary>Race.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcRace Race { get; }

        /// <summary>Width and dye contrast of the local woven border.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Textile01 { get; }

        /// <summary>Trade.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcRole Role { get; }

        /// <summary>Body frame.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcSex Sex { get; }

        /// <summary>Age as a share of lifespan.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Age01 { get; }

        /// <summary>Health; low values stoop, bandage and pale the figure.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Health01 { get; }

        /// <summary>Height relative to the race's usual, in standard deviations.</summary>
        /// <remarks>Pre: none. Post: in [−3.5, 3.5]. Side effects: none.</remarks>
        public float StatureZ { get; }

        /// <summary>Girth relative to the race's usual, in standard deviations.</summary>
        /// <remarks>Pre: none. Post: in [−3.5, 3.5]. Side effects: none.</remarks>
        public float BulkZ { get; }

        /// <summary>Tradition the outfit is cut in.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public ArchRegion Region { get; }

        /// <summary>Era the outfit is cut in (Ancient dresses as Primal).</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public ArchEra Era { get; }

        /// <summary>Tradition borrowed garments come from.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public ArchRegion BorrowRegion { get; }

        /// <summary>Era borrowed garments come from.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public ArchEra BorrowEra { get; }

        /// <summary>Odds that each garment is taken from the borrowed style instead of the settlement's own.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float BorrowShare { get; }

        /// <summary>Variation seed (hair, colours, pose, which garments are borrowed).</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public ulong Seed { get; }

        /// <summary>Seed shared by everyone of one settlement: its dye shift, favoured cut, hairstyle and hat habit.</summary>
        /// <remarks>Pre: none. Post: as constructed (0 = a neutral culture). Side effects: none.</remarks>
        public ulong CultureSeed { get; }

        /// <summary>Mixed ancestry and the family cultures the resident carries besides the settlement's.</summary>
        /// <remarks>Pre: none. Post: as constructed (default = pure blood, no family culture); no blood line repeats Race. Side effects: none.</remarks>
        public NpcHeritage Heritage { get; }

        /// <summary>Optional PA-25 procedural archetype (AmateurBattler / VillainGrunt); default == Civilian.</summary>
        public NpcArchetype Archetype { get; }
    }

    /// <summary>
    /// A resident's other blood lines (混血) and family cultures (跨文化), up to <see cref="MaxLines"/> of each.
    /// REQ: characters.md#路人-npc (混血與跨文化).
    /// </summary>
    /// <remarks>
    /// Blood lines are races besides NpcSpec.Race, which keeps the remaining (dominant) share. Culture lines are a
    /// region × era the family came from; each line's share is the odds that one garment is cut in it.
    /// Pre: built from <see cref="Pure"/> and the With* methods. Post: immutable. Side effects: none.
    /// </remarks>
    public readonly struct NpcHeritage
    {
        /// <summary>Most extra lines of each kind.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxLines = 3;

        /// <summary>Most share all blood lines together may take: the resident's own race always keeps half or more.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float MaxBloodShare = 0.5f;

        /// <summary>Most share all culture lines together may take: the settlement's styles always keep the rest.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float MaxCultureShare = 0.6f;

        private readonly NpcRace _r0, _r1, _r2;
        private readonly float _b0, _b1, _b2;
        private readonly ArchRegion _g0, _g1, _g2;
        private readonly ArchEra _e0, _e1, _e2;
        private readonly float _c0, _c1, _c2;

        private NpcHeritage(int blood, NpcRace r0, NpcRace r1, NpcRace r2, float b0, float b1, float b2, int culture,
            ArchRegion g0, ArchRegion g1, ArchRegion g2, ArchEra e0, ArchEra e1, ArchEra e2, float c0, float c1, float c2)
        {
            BloodLines = blood;
            _r0 = r0;
            _r1 = r1;
            _r2 = r2;
            _b0 = b0;
            _b1 = b1;
            _b2 = b2;
            CultureLines = culture;
            _g0 = g0;
            _g1 = g1;
            _g2 = g2;
            _e0 = e0;
            _e1 = e1;
            _e2 = e2;
            _c0 = c0;
            _c1 = c1;
            _c2 = c2;
        }

        /// <summary>No other blood, no family culture.</summary>
        /// <remarks>Pre: none. Post: BloodLines == CultureLines == 0. Side effects: none.</remarks>
        public static NpcHeritage Pure => default;

        /// <summary>Extra blood lines.</summary>
        /// <remarks>Pre: none. Post: in [0, MaxLines]. Side effects: none.</remarks>
        public int BloodLines { get; }

        /// <summary>Extra culture lines.</summary>
        /// <remarks>Pre: none. Post: in [0, MaxLines]. Side effects: none.</remarks>
        public int CultureLines { get; }

        /// <summary>Sum of the blood shares.</summary>
        /// <remarks>Pre: none. Post: in [0, MaxBloodShare]. Side effects: none.</remarks>
        public float BloodShareTotal => _b0 + _b1 + _b2;

        /// <summary>Sum of the culture shares.</summary>
        /// <remarks>Pre: none. Post: in [0, MaxCultureShare]. Side effects: none.</remarks>
        public float CultureShareTotal => _c0 + _c1 + _c2;

        /// <summary>Race of blood line <paramref name="i"/>.</summary>
        /// <remarks>Pre: 0 ≤ i &lt; BloodLines. Post: defined; differs from every other line. Side effects: none.</remarks>
        public NpcRace BloodRace(int i)
        {
            Contract.Requires(i >= 0 && i < BloodLines, "i in [0, BloodLines)");
            return i == 0 ? _r0 : i == 1 ? _r1 : _r2;
        }

        /// <summary>Share of blood line <paramref name="i"/>.</summary>
        /// <remarks>Pre: 0 ≤ i &lt; BloodLines. Post: in (0, MaxBloodShare]. Side effects: none.</remarks>
        public float BloodShare(int i)
        {
            Contract.Requires(i >= 0 && i < BloodLines, "i in [0, BloodLines)");
            return i == 0 ? _b0 : i == 1 ? _b1 : _b2;
        }

        /// <summary>Region of culture line <paramref name="i"/>.</summary>
        /// <remarks>Pre: 0 ≤ i &lt; CultureLines. Post: defined. Side effects: none.</remarks>
        public ArchRegion CultureRegion(int i)
        {
            Contract.Requires(i >= 0 && i < CultureLines, "i in [0, CultureLines)");
            return i == 0 ? _g0 : i == 1 ? _g1 : _g2;
        }

        /// <summary>Era of culture line <paramref name="i"/>.</summary>
        /// <remarks>Pre: 0 ≤ i &lt; CultureLines. Post: defined. Side effects: none.</remarks>
        public ArchEra CultureEra(int i)
        {
            Contract.Requires(i >= 0 && i < CultureLines, "i in [0, CultureLines)");
            return i == 0 ? _e0 : i == 1 ? _e1 : _e2;
        }

        /// <summary>Share of culture line <paramref name="i"/>.</summary>
        /// <remarks>Pre: 0 ≤ i &lt; CultureLines. Post: in (0, MaxCultureShare]. Side effects: none.</remarks>
        public float CultureShare(int i)
        {
            Contract.Requires(i >= 0 && i < CultureLines, "i in [0, CultureLines)");
            return i == 0 ? _c0 : i == 1 ? _c1 : _c2;
        }

        /// <summary>This heritage plus one blood line.</summary>
        /// <remarks>
        /// Pre: BloodLines &lt; MaxLines; defined race not yet among the lines; share &gt; 0 and BloodShareTotal + share ≤ MaxBloodShare.
        /// Post: a copy with the line appended. Side effects: none.
        /// </remarks>
        public NpcHeritage WithBlood(NpcRace race, float share)
        {
            Contract.Requires(BloodLines < MaxLines, "at most MaxLines blood lines");
            Contract.Requires(Enum.IsDefined(typeof(NpcRace), race), "race must be defined");
            Contract.Requires(share > 0f && BloodShareTotal + share <= MaxBloodShare + 1e-5f, "blood shares in (0, MaxBloodShare] together");
            for (int i = 0; i < BloodLines; i++)
            {
                Contract.Requires(BloodRace(i) != race, "a blood line appears once");
            }

            return BloodLines switch
            {
                0 => new NpcHeritage(1, race, _r1, _r2, share, 0f, 0f, CultureLines, _g0, _g1, _g2, _e0, _e1, _e2, _c0, _c1, _c2),
                1 => new NpcHeritage(2, _r0, race, _r2, _b0, share, 0f, CultureLines, _g0, _g1, _g2, _e0, _e1, _e2, _c0, _c1, _c2),
                _ => new NpcHeritage(3, _r0, _r1, race, _b0, _b1, share, CultureLines, _g0, _g1, _g2, _e0, _e1, _e2, _c0, _c1, _c2),
            };
        }

        /// <summary>This heritage plus one family culture.</summary>
        /// <remarks>
        /// Pre: CultureLines &lt; MaxLines; defined region and era; share &gt; 0 and CultureShareTotal + share ≤ MaxCultureShare.
        /// Post: a copy with the line appended. Side effects: none.
        /// </remarks>
        public NpcHeritage WithCulture(ArchRegion region, ArchEra era, float share)
        {
            Contract.Requires(CultureLines < MaxLines, "at most MaxLines culture lines");
            Contract.Requires(Enum.IsDefined(typeof(ArchRegion), region) && Enum.IsDefined(typeof(ArchEra), era), "region and era must be defined");
            Contract.Requires(share > 0f && CultureShareTotal + share <= MaxCultureShare + 1e-5f, "culture shares in (0, MaxCultureShare] together");
            return CultureLines switch
            {
                0 => new NpcHeritage(BloodLines, _r0, _r1, _r2, _b0, _b1, _b2, 1, region, _g1, _g2, era, _e1, _e2, share, 0f, 0f),
                1 => new NpcHeritage(BloodLines, _r0, _r1, _r2, _b0, _b1, _b2, 2, _g0, region, _g2, _e0, era, _e2, _c0, share, 0f),
                _ => new NpcHeritage(BloodLines, _r0, _r1, _r2, _b0, _b1, _b2, 3, _g0, _g1, region, _e0, _e1, era, _c0, _c1, share),
            };
        }

        /// <summary>Share of <paramref name="race"/> in a resident whose own race is <paramref name="own"/>.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]; own plus every blood line sums to 1. Side effects: none.</remarks>
        public float ShareOf(NpcRace race, NpcRace own)
        {
            float share = race == own ? 1f - BloodShareTotal : 0f;
            for (int i = 0; i < BloodLines; i++)
            {
                share += BloodRace(i) == race ? BloodShare(i) : 0f;
            }

            return share;
        }
    }

    /// <summary>
    /// Asset-free resident figures (P3-18 presentation): one standing figure per RunResident, its silhouette decided by
    /// race, its clothes by the settlement's region × era style mix and the resident's trade, its bearing by age and health.
    /// REQ: characters.md#路人-npc; vision.md#畫風與沉浸感 (chunky silhouettes, flat tones).
    /// </summary>
    /// <remarks>
    /// Stand-in until the art base models arrive (P1-16): the rule layer and this spec stay, the mesh source changes.
    /// Meshes are in metres: +Z = the way the figure faces, +Y = up, origin between the feet. Colours are baked into the
    /// vertices, so every resident shares one white Cosmimera/ToonScenery material (and one glowing one).
    /// Pre: main thread (creates Unity objects). Post: results depend only on the spec. Side effects: allocates.
    /// </remarks>
    public static partial class NpcMeshes
    {
        /// <summary>Sub-mesh of everything that is not self-lit.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int BodySubMesh = 0;

        /// <summary>Sub-mesh of self-lit parts (eyes, halos, lamps, light bands).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int GlowSubMesh = 1;

        /// <summary>Sub-meshes of every resident mesh.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int SubMeshCount = 2;

        /// <summary>Sub-mesh <see cref="AddOutlineHull"/> appends: the body's triangles again, for the outline hull.</summary>
        /// <remarks>Pre: none. Post: constant (== <see cref="SubMeshCount"/>). Side effects: none.</remarks>
        public const int OutlineSubMesh = SubMeshCount;

        /// <summary>Widest the outline hull gets, metres (reached at OutlineWidthM / OutlinePerMetre from the camera).</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        // PA-16-05: Refined from 0.006f -> 0.0045f so ClashSculpt lighting stays clean without noisy inner black lines.
        public const float OutlineWidthM = 0.0045f;

        /// <summary>Outline width per metre of camera distance, below the OutlineWidthM cap.</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        // 0.00045 m/m: ~0.7 mm at 1.5 m close-up, ~2.7 mm at 6 m gameplay, reaching the 4.5 mm cap around 10 m; past
        // 12 m ToonOutlined's distance fade thins it further with base-tinted ink so figures never crawl on 800p Deck.
        public const float OutlinePerMetre = 0.00045f;

        /// <summary>How far the hull is pushed away from the camera, metres.</summary>
        /// <remarks>Pre: none. Post: constant ≥ 0. Side effects: none.</remarks>
        // Garments are thin shells over the body (sleeves, skirts, sashes): unpushed, an inner hull pokes through as
        // dark streaks. Pushed back (~2.5× max hull width), inner hulls fall behind the cloth while the silhouette still draws.
        public const float OutlineDepthBiasM = 0.011f;

        /// <summary>Outline colour: warm deep plum-indigo ink blended with vertex base colour for ClashSculpt softness.</summary>
        /// <remarks>Pre: none. Post: same value every read. Side effects: none.</remarks>
        public static readonly Color OutlineColor = new Color(0.11f, 0.08f, 0.14f, 1f);

        /// <summary>Gives a resident mesh a third sub-mesh that repeats the body for an inverted-hull outline.</summary>
        /// <remarks>
        /// Pre: main thread; mesh came from <see cref="Build(in NpcSpec)"/> and has exactly <see cref="SubMeshCount"/>
        ///      sub-meshes.
        /// Post: mesh.subMeshCount == OutlineSubMesh + 1; sub-mesh OutlineSubMesh holds the same triangles as
        ///       BodySubMesh; vertices and the first two sub-meshes are unchanged.
        /// Side effects: grows the mesh's index buffer (vertices stay shared).
        /// </remarks>
        public static void AddOutlineHull(Mesh mesh)
        {
            Contract.Requires(mesh != null && mesh.subMeshCount == SubMeshCount, "a resident mesh straight from Build");
            // REQ: docs/design/vision.md#畫風與沉浸感 — 描邊用於角色與宙獸. Residents keep the scenery shader for their
            // vertex colours and glow, so the hull rides on an index-only sub-mesh drawn by the outline-only material
            // (PlanetLook.OutlineHullMaterial): the scenery shader itself gains no pass, and trees and rocks pay nothing.
            // Glow parts (eyes, halos, lamps) get no hull: a dark ring would eat the light they are there to give.
            int[] body = mesh.GetTriangles(BodySubMesh);
            mesh.subMeshCount = OutlineSubMesh + 1;
            mesh.SetTriangles(body, OutlineSubMesh, false);
        }

        /// <summary>Farthest any wing, tail or carried pole reaches from the figure's axis, metres.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float MaxReachM = 2.6f;

        /// <summary>Vertices a resident mesh stays under by dropping carried objects (a crowd must stay cheap).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int VertexBudget = 30000;

        private const ulong Salt = 0x4E50C3A11ul;
        // Rounded limbs shade smooth across their 6–8 sides (≥ 0.62 between neighbours); box edges stay hard.
        private const float FacetCos = 0.5f;

        /// <summary>How an era shifts the age and health its settlements average.</summary>
        /// <remarks>
        /// REQ: characters.md#路人-npc (年齡、健康依時代).
        /// Pre: defined era. Post: a valid temper; Ancient reads as neutral; tech tier 1 for Industrial and Steampunk, 2 for
        /// Future and Wasteland (a wasteland is what spacefarers left behind), 0 otherwise. Side effects: none.
        /// </remarks>
        public static PopulaceTemper TemperFor(ArchEra era) => era switch
        {
            ArchEra.Primal => new PopulaceTemper(-40, -40),
            ArchEra.Mercantile => new PopulaceTemper(10, 20),
            ArchEra.Industrial => new PopulaceTemper(0, -30, 1),
            ArchEra.Steampunk => new PopulaceTemper(0, 0, 1),
            ArchEra.Future => new PopulaceTemper(40, 80, 2),
            ArchEra.Wasteland => new PopulaceTemper(-60, -150, 2),
            _ => new PopulaceTemper(0, 0),
        };

        /// <summary>How a planet's era shifts age and health (as its borrowed look) and which peoples it favours.</summary>
        /// <remarks>
        /// REQ: characters.md#路人-npc (覆蓋規則：星球類型 × 時代組).
        /// Pre: era defined. Post: Era == era; shifts and tech tier equal TemperFor(ArchitectureMeshes.EraLook(era)).
        /// Side effects: none.
        /// </remarks>
        public static PopulaceTemper TemperFor(WorldEra era)
        {
            PopulaceTemper look = TemperFor(ArchitectureMeshes.EraLook(era));
            return new PopulaceTemper(look.AgeShiftPermille, look.HealthShiftPermille, era);
        }

        /// <summary>The mesh spec of <paramref name="resident"/> living in a settlement of the given style.</summary>
        /// <remarks>
        /// Pre: defined region and era; mix built by ArchitectureMeshes.MixFor or the ArchMix constructor.
        /// Post: BorrowShare is the settlement's Weight moved by the resident's StyleZMilli (σ 0.18, clamped to [0, 1]);
        ///       about mix.TertiaryShare of a settlement borrows from the tertiary style, the rest from the secondary;
        ///       CultureSeed is equal for residents of one settlement and mix. Same arguments, same spec. Side effects: none.
        /// </remarks>
        public static NpcSpec SpecFor(in RunResident resident, ArchRegion region, ArchEra era, in ArchMix mix)
        {
            var coin = new Pcg32(Salt ^ resident.Seed, 0x544552ul);
            bool third = coin.NextFloat() < mix.TertiaryShare;
            float share = mix.Weight > 0f ? math.saturate(mix.Weight + 0.18f * resident.StyleZMilli / 1000f) : 0f;
            // The mix is drawn from the planet seed per settlement, so hashing it with the index separates two towns of
            // one planet as well as the same index on two planets.
            ulong key = ((ulong)(uint)resident.Settlement << 32) ^ math.asuint(mix.Weight) ^ ((ulong)math.asuint(mix.AgeMean) << 7) ^
                        ((ulong)region << 40) ^ ((ulong)era << 44) ^ ((ulong)mix.SecondaryRegion << 48) ^ ((ulong)mix.SecondaryEra << 52);
            var mixer = new Pcg32(Salt ^ key, 0x43554Cul);
            ulong culture = ((ulong)mixer.NextUInt() << 32) | mixer.NextUInt();
            return new NpcSpec(resident.Race, resident.Role, resident.Sex, resident.AgePermille / 1000f,
                resident.HealthPermille / 1000f, math.clamp(resident.StatureZMilli / 1000f, -3.5f, 3.5f),
                math.clamp(resident.BulkZMilli / 1000f, -3.5f, 3.5f), region, era,
                third ? mix.TertiaryRegion : mix.SecondaryRegion, third ? mix.TertiaryEra : mix.SecondaryEra, share, resident.Seed, resident.TextilePermille / 1000f, culture,
                HeritageFor(resident.Race, region, era, resident.Seed));
        }

        /// <summary>
        /// Deterministically builds an <see cref="NpcSpec"/> for wandering battle trainer <paramref name="trainer"/>
        /// using the planet's architecture region/era and borrowing the profession's prop <see cref="RunTrainer.PropRole"/>.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/trainer-battles.md#外觀佔位.
        /// Pre: trainer non-null; region and era defined.
        /// Post: valid NpcSpec with Role == trainer.PropRole and deterministic per trainer.Seed and planetSeed.
        /// Side effects: none.
        /// </remarks>
        public static NpcSpec SpecForTrainer(RunTrainer trainer, ArchRegion region, ArchEra era, ulong planetSeed)
        {
            Contract.Requires(trainer != null, "trainer must not be null");
            Contract.Requires(Enum.IsDefined(typeof(ArchRegion), region) && Enum.IsDefined(typeof(ArchEra), era),
                "region and era must be defined");
            var rng = new Pcg32(trainer.Seed ^ planetSeed, 'T');
            var race = (NpcRace)rng.NextUInt((uint)RaceCount);
            var drawnSex = (NpcSex)rng.NextUInt(2);
            TrainerProfessionSpec prof = TrainerPlanner.ProfessionSpecFor(trainer.ProfessionId);
            NpcSex sex = prof.FixedSex ?? drawnSex;
            float age01 = 0.22f + rng.NextFloat() * 0.50f;
            float health01 = 0.75f + rng.NextFloat() * 0.25f;
            float statureZ = (rng.NextFloat() * 2f - 1f) * 1.5f;
            float bulkZ = (rng.NextFloat() * 2f - 1f) * 1.5f;
            var borrowRegion = (ArchRegion)rng.NextUInt(RegionCount);
            ArchEra borrowEra = WornEras[rng.NextUInt((uint)WornEras.Length)];
            float borrowShare = 0.1f + rng.NextFloat() * 0.2f;
            float textile01 = rng.NextFloat();
            ulong culture = ((ulong)rng.NextUInt() << 32) | rng.NextUInt();
            NpcArchetype archetype = default;
            if (prof.Origin == TrainerOriginKind.AmateurBattler || prof.Origin == TrainerOriginKind.VillainGrunt)
            {
                int primary = prof.ElementBias.Count > 0 ? (int)prof.ElementBias[0] : -1;
                int secondary = prof.ElementBias.Count > 1 ? (int)prof.ElementBias[1] : -1;
                NpcArchetypeKind kind = prof.Origin == TrainerOriginKind.AmateurBattler
                    ? NpcArchetypeKind.AmateurBattler
                    : NpcArchetypeKind.VillainGrunt;
                BlackHoleDept dept = BlackHoleDept.None;
                if (kind == NpcArchetypeKind.VillainGrunt)
                {
                    string pid = trainer.ProfessionId ?? string.Empty;
                    dept = pid.IndexOf("scout", StringComparison.OrdinalIgnoreCase) >= 0 ? BlackHoleDept.Scout
                        : pid.IndexOf("tech", StringComparison.OrdinalIgnoreCase) >= 0 ? BlackHoleDept.Tech
                        : pid.IndexOf("enforcer", StringComparison.OrdinalIgnoreCase) >= 0 ? BlackHoleDept.Enforcer
                        : BlackHoleDept.Vanguard;
                }
                archetype = new NpcArchetype(kind, trainer.ProfessionId, primary, secondary, dept, sex);
            }
            return new NpcSpec(race, trainer.PropRole, sex, age01, health01, statureZ, bulkZ,
                region, era, borrowRegion, borrowEra, borrowShare, trainer.Seed, textile01, culture,
                HeritageFor(race, region, era, trainer.Seed), archetype);
        }

        /// <summary>Placeholder figure of a terrain trial master: the same on every planet.</summary>
        /// <remarks>
        /// REQ: docs/design/trainer-battles.md#外觀佔位 — seeded by the character id hash, so region and era come from the
        /// look seed rather than the planet.
        /// Pre: none. Post: valid NpcSpec, an adult Guard in good health; depends on lookSeed only. Side effects: none.
        /// </remarks>
        public static NpcSpec SpecForTrialMaster(ulong lookSeed)
        {
            var rng = new Pcg32(lookSeed, 0x54524Dul);
            var race = (NpcRace)rng.NextUInt((uint)RaceCount);
            var sex = (NpcSex)rng.NextUInt(2);
            var region = (ArchRegion)rng.NextUInt(RegionCount);
            ArchEra era = WornEras[rng.NextUInt((uint)WornEras.Length)];
            float age01 = 0.35f + rng.NextFloat() * 0.35f;
            float statureZ = 0.5f + rng.NextFloat();
            float bulkZ = (rng.NextFloat() * 2f - 1f) * 1.2f;
            var borrowRegion = (ArchRegion)rng.NextUInt(RegionCount);
            ArchEra borrowEra = WornEras[rng.NextUInt((uint)WornEras.Length)];
            float textile01 = rng.NextFloat();
            ulong culture = ((ulong)rng.NextUInt() << 32) | rng.NextUInt();
            return new NpcSpec(race, NpcRole.Guard, sex, age01, 1f, statureZ, bulkZ, region, era, borrowRegion, borrowEra,
                0.2f, lookSeed, textile01, culture, HeritageFor(race, region, era, lookSeed));
        }

        /// <summary>Placeholder look of a main-story character with no model yet: a human, fixed by the id seed.</summary>
        /// <remarks>
        /// REQ: characters.md — main-story characters keep one look across planets. Pre: none.
        /// Post: Race == Human, adult Leader, depends on lookSeed only. Side effects: none.
        /// </remarks>
        public static NpcSpec SpecForStoryCharacter(ulong lookSeed)
        {
            var rng = new Pcg32(lookSeed, 0x535459ul);
            var sex = (NpcSex)rng.NextUInt(2);
            var region = (ArchRegion)rng.NextUInt(RegionCount);
            ArchEra era = WornEras[rng.NextUInt((uint)WornEras.Length)];
            float age01 = 0.25f + rng.NextFloat() * 0.25f;
            float statureZ = (rng.NextFloat() * 2f - 1f) * 0.8f;
            float bulkZ = (rng.NextFloat() * 2f - 1f) * 0.8f;
            var borrowRegion = (ArchRegion)rng.NextUInt(RegionCount);
            ArchEra borrowEra = WornEras[rng.NextUInt((uint)WornEras.Length)];
            float textile01 = rng.NextFloat();
            ulong culture = ((ulong)rng.NextUInt() << 32) | rng.NextUInt();
            return new NpcSpec(NpcRace.Human, NpcRole.Leader, sex, age01, 1f, statureZ, bulkZ, region, era, borrowRegion,
                borrowEra, 0.2f, lookSeed, textile01, culture, NpcHeritage.Pure);
        }

        /// <summary>
        /// Deterministic procedural placeholder look for one of the 5 Black Hole Party leaders/chairman (P5-12)
        /// using their department regalia and primary element accent until dedicated character models land.
        /// </summary>
        /// <remarks>
        /// Pre: characterId non-empty.
        /// Post: Race == Human, Role == Leader, Archetype.Kind == VillainGrunt, deterministic per canonical id.
        /// Side effects: none.
        /// </remarks>
        public static NpcSpec SpecForBlackHoleLeader(string characterId)
        {
            Contract.Requires(!string.IsNullOrEmpty(characterId), "characterId must be non-empty");
            string canonical = CharacterModelTable.CanonicalAssetId(characterId);
            ulong lookSeed = StoryCharacterView.SeedFor(canonical);
            var rng = new Pcg32(lookSeed, 0x42484Cul);

            BlackHoleDept dept;
            int primaryElement;
            NpcSex sex;
            float age01;
            switch (canonical)
            {
                case "chr_blackhole_leader_scout":
                    dept = BlackHoleDept.Scout;
                    primaryElement = 6; // Wind
                    sex = NpcSex.Male;
                    age01 = 0.34f;
                    break;
                case "chr_blackhole_leader_vanguard":
                    dept = BlackHoleDept.Vanguard;
                    primaryElement = 3; // Fire
                    sex = NpcSex.Female;
                    age01 = 0.38f;
                    break;
                case "chr_blackhole_leader_enforcer":
                    dept = BlackHoleDept.Enforcer;
                    primaryElement = 4; // Earth
                    sex = NpcSex.Male;
                    age01 = 0.48f;
                    break;
                case "chr_blackhole_leader_tech":
                    dept = BlackHoleDept.Tech;
                    primaryElement = 2; // Water
                    sex = NpcSex.Female;
                    age01 = 0.36f;
                    break;
                default:
                    // Chairman Helios Nox: Enforcer-tier high collar & full cape with Shadow element accent.
                    dept = BlackHoleDept.Enforcer;
                    primaryElement = 9; // Shadow
                    sex = NpcSex.Male;
                    age01 = 0.56f;
                    break;
            }

            float statureZ = 0.55f + (rng.NextFloat() - 0.5f) * 0.4f;
            float bulkZ = dept == BlackHoleDept.Enforcer ? 0.6f : 0.1f;
            ulong culture = ((ulong)rng.NextUInt() << 32) | rng.NextUInt();
            var archetype = new NpcArchetype(
                NpcArchetypeKind.VillainGrunt, canonical, primaryElement, -1, dept, sex);
            return new NpcSpec(
                NpcRace.Human, NpcRole.Leader, sex, age01, 1f, statureZ, bulkZ,
                ArchRegion.Twilight, ArchEra.Industrial, ArchRegion.Twilight, ArchEra.Steampunk,
                0.2f, lookSeed, 0.5f, culture, NpcHeritage.Pure, archetype);
        }

        /// <summary>Odds a resident carries one or more other blood lines (混血).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float MixedBloodOdds = 0.15f;

        /// <summary>Odds a resident's family carries one or more cultures from elsewhere (跨文化).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float FamilyCultureOdds = 0.25f;

        /// <summary>Odds of each further line once one is drawn: every added element is rarer than the last.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float FurtherLineOdds = 0.3f;

        /// <summary>The blood lines and family cultures of the resident with <paramref name="seed"/>.</summary>
        /// <remarks>
        /// REQ: characters.md#路人-npc (混血與跨文化).
        /// Pre: defined race, region and era.
        /// Post: P(k blood lines) = MixedBloodOdds × FurtherLineOdds^(k−1) × (1 − FurtherLineOdds) for k &lt; MaxLines (likewise
        ///       culture lines with FamilyCultureOdds); undead (Zombie, Skeleton) neither carry nor give blood; blood races
        ///       are distinct, differ from <paramref name="race"/> and come with shares largest first, each ≥ 1/16; no
        ///       culture line equals (region, Worn(era)) and none is Ancient. Same arguments, same heritage.
        /// Side effects: none.
        /// </remarks>
        public static NpcHeritage HeritageFor(NpcRace race, ArchRegion region, ArchEra era, ulong seed)
        {
            Contract.Requires(Enum.IsDefined(typeof(NpcRace), race) && Enum.IsDefined(typeof(ArchRegion), region) &&
                              Enum.IsDefined(typeof(ArchEra), era), "race, region and era must be defined");
            // Own stream: adding heritage did not reshuffle any other draw of the resident.
            var rng = new Pcg32(Salt ^ seed, 0x484552ul);
            NpcHeritage h = NpcHeritage.Pure;
            int blood = Lines(MixedBloodOdds, ref rng);
            if (Bloodless(race))
            {
                blood = 0;
            }

            float[] bloodShares = Shares(blood, NpcHeritage.MaxBloodShare, ref rng);
            var taken = new bool[RaceCount];
            taken[(int)race] = true;
            for (int i = 0; i < blood; i++)
            {
                NpcRace pick = PickLiving(taken, ref rng);
                taken[(int)pick] = true;
                h = h.WithBlood(pick, bloodShares[i]);
            }

            int cultures = Lines(FamilyCultureOdds, ref rng);
            float[] cultureShares = Shares(cultures, NpcHeritage.MaxCultureShare, ref rng);
            for (int i = 0; i < cultures; i++)
            {
                ArchRegion g;
                ArchEra e;
                do
                {
                    g = (ArchRegion)rng.NextUInt(RegionCount);
                    e = WornEras[rng.NextUInt((uint)WornEras.Length)];
                }
                while (g == region && e == Worn(era));

                h = h.WithCulture(g, e, cultureShares[i]);
            }

            return h;
        }

        private static readonly int RaceCount = Enum.GetValues(typeof(NpcRace)).Length;
        private const uint RegionCount = ArchitectureMeshes.LookRegionCount;

        private static readonly ArchEra[] WornEras =
        {
            ArchEra.Primal, ArchEra.Agrarian, ArchEra.Mercantile, ArchEra.Industrial, ArchEra.Steampunk, ArchEra.Future, ArchEra.Wasteland,
        };

        private static bool Undead(NpcRace race) => race == NpcRace.Zombie || race == NpcRace.Skeleton;

        private static int Lines(float first, ref Pcg32 rng)
        {
            if (rng.NextFloat() >= first)
            {
                return 0;
            }

            int lines = 1;
            while (lines < NpcHeritage.MaxLines && rng.NextFloat() < FurtherLineOdds)
            {
                lines++;
            }

            return lines;
        }

        // Each line keeps at least 1/16 (a great-great-grandparent) so a third line is never invisible noise; the rest is
        // split by uniform weights and sorted so line 0 is always the strongest.
        private static float[] Shares(int lines, float cap, ref Pcg32 rng)
        {
            var shares = new float[lines];
            if (lines == 0)
            {
                return shares;
            }

            const float Floor = 1f / 16f;
            float total = math.lerp(Floor * (lines + 1), cap, rng.NextFloat());
            float sum = 0f;
            for (int i = 0; i < lines; i++)
            {
                shares[i] = 0.5f + rng.NextFloat();
                sum += shares[i];
            }

            for (int i = 0; i < lines; i++)
            {
                shares[i] = Floor + (total - Floor * lines) * shares[i] / sum;
            }

            Array.Sort(shares);
            Array.Reverse(shares);
            return shares;
        }

        private static NpcRace PickLiving(bool[] taken, ref Pcg32 rng)
        {
            uint open = 0;
            for (int r = 0; r < RaceCount; r++)
            {
                open += taken[r] || Bloodless((NpcRace)r) ? 0u : 1u;
            }

            uint pick = rng.NextUInt(open);
            for (int r = 0; r < RaceCount; r++)
            {
                if (taken[r] || Bloodless((NpcRace)r))
                {
                    continue;
                }

                if (pick-- == 0)
                {
                    return (NpcRace)r;
                }
            }

            return NpcRace.Human;
        }

        /// <summary>Standing height of <paramref name="spec"/> to the top of the skull, metres.</summary>
        /// <remarks>Pre: none. Post: in [0.5, 2.7]; children are shorter, the old and the ill a little. Side effects: none.</remarks>
        public static float HeightM(in NpcSpec spec)
        {
            Traits t = TraitsOf(spec);
            float grown = math.lerp(0.52f, 1f, math.smoothstep(0.03f, 0.25f, spec.Age01));
            float sex = spec.Sex == NpcSex.Female ? (NpcHumanoidRetargeting.FemaleReferenceHeightM / NpcHumanoidRetargeting.MaleReferenceHeightM) : 1f;
            float old = 1f - 0.04f * math.smoothstep(0.6f, 0.9f, spec.Age01);
            return math.clamp(t.HeightM * grown * sex * old * (1f + 0.05f * spec.StatureZ), 0.5f, 2.7f);
        }

        /// <summary>Builds the mesh of <paramref name="spec"/>.</summary>
        /// <remarks>
        /// Pre: main thread.
        /// Post: a new mesh with normals and colours and exactly <see cref="SubMeshCount"/> sub-meshes; the same spec
        ///       always gives the same vertices; nothing reaches below the origin, above HeightM + 1.4 m (hats, horns,
        ///       halos, carried poles) or farther than <see cref="MaxReachM"/> from the vertical axis; carried objects
        ///       are dropped, last first, while the figures would emit <see cref="VertexBudget"/> vertices (counted before
        ///       identical vertices are merged, so the mesh itself may have fewer).
        /// Side effects: allocates a Mesh the caller owns (and must destroy).
        /// </remarks>
        public static Mesh Build(in NpcSpec spec) => Build(spec, null, out _);

        internal static Mesh Build(in NpcSpec spec, Transform root, out ResidentStride stride, bool outline = false)
        {
            // REQ: Q-A24 A (everyday-objects.md#範圍) — over budget, carried objects go (last first), not the budget.
            // Rebuilding is exact (facet splitting decides the count) and rare; the stride is made only for the kept mesh.
            int carried = CarriedObjects(spec, ObjectKitTable.Shared).Count;
            // The budget counts emitted vertices, as before ToMesh began merging identical ones; counting the merged mesh
            // would let some figures keep objects they used to drop.
            Mesh mesh = BuildFigures(spec, carried, out Rig posed, out bool hasCane, out int emitted);
            while (emitted >= VertexBudget && carried > 0)
            {
                carried--;
                CreatureGearAttachments.DestroyObject(mesh);
                mesh = BuildFigures(spec, carried, out posed, out hasCane, out emitted);
            }

            stride = root == null ? null : new ResidentStride(root, mesh, in posed, spec, hasCane);
            // UV1 carries construction tags through facet splitting. It belongs to wind in the scenery shader.
            mesh.SetUVs(1, Array.Empty<Vector2>());
            if (outline) AddOutlineHull(mesh);

            // Skinning, tag removal and the optional hull all require CPU access.
            // Static previews can still append their own hull after Build.
            if (root != null && Application.isPlaying) mesh.UploadMeshData(true);

            return mesh;
        }

        private static Mesh BuildFigures(in NpcSpec spec, int maxCarried, out Rig posed, out bool hasCane, out int emitted)
        {
            var body = new Fig();
            var glow = new Fig();
            Traits traits = TraitsOf(spec);
            Look look = LookOf(spec, out Pcg32 rng);
            hasCane = look.Cane;
            Rig rig = Rig.Pose(spec, traits, look, ref rng);
            LimitTaper(ref rig);
            posed = rig;
            Flesh(body, glow, spec, traits, rig, look);
            body.Zone = ZoneHead;
            glow.Zone = ZoneHead;
            Head(body, glow, spec, traits, rig, look, ref rng);
            body.Zone = ZoneDefault;
            glow.Zone = ZoneDefault;
            if (Clothed(spec.Race) || spec.Archetype.IsCustom)
            {
                Dress(body, glow, spec, rig, look, ref rng);
            }

            // PA-25 rev 10: Unified Clash Royale focal silhouette sculpture pass across ALL 25 NpcRace values
            // (runs for both clothed and bare/armored races such as Skeleton, Automaton, Crabfolk, Mantid).
            ApplyClashRoyaleRaceSculpt(body, glow, spec, rig, look);

            Trade(body, glow, spec, rig, look, maxCarried);
            Ailments(body, spec, rig, look, ref rng);

            float standH = HeightM(spec);
            float top = standH + 1.4f;
            Confine(body, top);
            Confine(glow, top);
            GroundCrownShade(body, standH);

            var data = new SceneryMeshes.MeshData(SubMeshCount);
            data.Reserve(body.Part.T.Count + glow.Part.T.Count);
            data.EmitFaceted(body.Part, BodySubMesh, FacetCos, null);
            data.EmitFaceted(glow.Part, GlowSubMesh, FacetCos, null);
            emitted = data.EmittedVertexCount;
            string meshName = spec.Archetype.IsCustom ? "Npc_" + spec.Archetype.ArchetypeId + "_" + spec.Race : "Npc_" + spec.Race + "_" + spec.Role;
            return data.ToMesh(meshName, makeNoLongerReadable: false);
        }

        // REQ: docs/design/npc-world-races.md#機械人 (Q-A23 B) — a machine and bare bones wear nothing, hats included; an
        // android passes for a person and dresses like one.
        private static bool Clothed(NpcRace race) => race != NpcRace.Skeleton && race != NpcRace.Automaton;

        // The contract's envelope, enforced rather than hoped for: every pose and prop is authored inside it, and a
        // stray combination (tall race × long pole × lean) is pulled back instead of poking through a collider budget.
        private static void Confine(Fig fig, float top)
        {
            for (int i = 0; i < fig.Part.P.Count; i++)
            {
                float3 p = fig.Part.P[i];
                p.y = math.clamp(p.y, 0f, top);
                float reach = math.length(p.xz);
                if (reach > MaxReachM)
                {
                    p.xz *= MaxReachM / reach;
                }

                fig.Part.P[i] = p;
            }
        }

        private static void LimitTaper(ref Rig rig)
        {
            rig.WaistX = math.min(rig.WaistX, rig.ChestX * 0.94f);
            rig.AnkleRad = math.min(rig.AnkleRad, rig.CalfR * 0.82f);
            rig.WristR = math.min(rig.WristR, rig.ForeR * 0.84f);
        }

        // PA-25 rev 10: Unified Clash Royale satin-cel warm-top / cool-shadow tonal bounce on the non-glow figure.
        // Grounds boots/hems into crisp cool indigo shadow while lifting heads, crests, and pauldrons with warm golden bounce.
        private static void GroundCrownShade(Fig fig, float standH)
        {
            float invH = 1f / math.max(0.5f, standH);
            const float coolR = 0.14f, coolG = 0.17f, coolB = 0.28f;
            const float warmR = 1.00f, warmG = 0.96f, warmB = 0.86f;
            for (int i = 0; i < fig.Part.P.Count; i++)
            {
                float t = math.saturate(fig.Part.P[i].y * invH);
                float val = math.lerp(0.90f, 1.06f, t);
                float coolMix = (1f - t) * (1f - t) * 0.13f;
                float warmMix = t * t * 0.09f;
                Color c = fig.Part.C[i];
                float r = math.lerp(math.lerp(c.r * val, coolR, coolMix), warmR, warmMix);
                float g = math.lerp(math.lerp(c.g * val, coolG, coolMix), warmG, warmMix);
                float b = math.lerp(math.lerp(c.b * val, coolB, coolMix), warmB, warmMix);
                fig.Part.C[i] = new Color(math.saturate(r), math.saturate(g), math.saturate(b), c.a);
            }
        }
    }
}
