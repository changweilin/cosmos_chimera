using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Ordered stages inside the independent Singularity Dome finale scene (Ch.07).</summary>
    /// <remarks>
    /// REQ: docs/story/world_maps/regions/region_04_south_polar_and_dome.md, docs/decisions/ADR-0011-interior-dungeon-sphere.md.
    /// Pre: none. Post: stable values matching the 3-phase 2vs2 finale sequence. Side effects: none.
    /// </remarks>
    public enum SingularityDomeStage
    {
        /// <summary>Phase 1: Outer Curtain Defense ([X-1] 外環：暗幕防線).</summary>
        OuterCurtain = 0,

        /// <summary>Phase 2: Inner Counterbalance Vault ([X-2] 內環：重衡星庫).</summary>
        InnerVault = 1,

        /// <summary>Phase 3: Top-Floor Singularity Chessboard ([X-3] 頂層：奇點棋座).</summary>
        ChessboardFinale = 2,
    }

    /// <summary>Deterministic 4-room linear layout descriptor for the Singularity Dome ADR-0011 interior sphere.</summary>
    /// <remarks>
    /// Pre: produced by <see cref="SingularityDomePlanner.BuildLayout"/>.
    /// Post: immutable; Layout holds 4 connected rooms (entry + 3 finale stages).
    /// Side effects: none.
    /// </remarks>
    public sealed class SingularityDomeSpec
    {
        internal SingularityDomeSpec(RoomDungeon layout)
        {
            Layout = layout;
        }

        /// <summary>Underlying 1x4 room grid compatible with <see cref="RoomDungeonGeometry.Build"/>.</summary>
        /// <remarks>Pre: none. Post: non-null; 4 rooms, terrainId == "space". Side effects: none.</remarks>
        public RoomDungeon Layout { get; }

        /// <summary>Room index of the shadow-passage arrival/exit room.</summary>
        /// <remarks>Pre: none. Post: == 0. Side effects: none.</remarks>
        public int EntryRoomIndex => 0;

        /// <summary>Room index of Phase 1 (Outer Curtain).</summary>
        /// <remarks>Pre: none. Post: == 1. Side effects: none.</remarks>
        public int Phase1RoomIndex => 1;

        /// <summary>Room index of Phase 2 (Inner Vault).</summary>
        /// <remarks>Pre: none. Post: == 2. Side effects: none.</remarks>
        public int Phase2RoomIndex => 2;

        /// <summary>Room index of Phase 3 (Chessboard Finale).</summary>
        /// <remarks>Pre: none. Post: == 3. Side effects: none.</remarks>
        public int Phase3RoomIndex => 3;

        /// <summary>Maps a <see cref="SingularityDomeStage"/> to its room index in <see cref="Layout"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="stage"/> is a defined <see cref="SingularityDomeStage"/>.
        /// Post: returns 1, 2, or 3.
        /// Side effects: none.
        /// </remarks>
        public int RoomIndexForStage(SingularityDomeStage stage)
        {
            Contract.Requires(Enum.IsDefined(typeof(SingularityDomeStage), stage), "stage must be defined");
            return stage switch
            {
                SingularityDomeStage.OuterCurtain => Phase1RoomIndex,
                SingularityDomeStage.InnerVault => Phase2RoomIndex,
                SingularityDomeStage.ChessboardFinale => Phase3RoomIndex,
                _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "unsupported dome stage"),
            };
        }
    }

    /// <summary>
    /// Pure C# planner for the #9 South Pole Singularity Dome silhouette (~1.25 R), shadow-passage surface portal,
    /// unlock rules, and ADR-0011 3-stage interior layout (P3-41).
    /// </summary>
    /// <remarks>
    /// REQ: docs/story/world_maps/regions/region_04_south_polar_and_dome.md, docs/decisions/ADR-0011-interior-dungeon-sphere.md.
    /// Pre: per method. Post: deterministic, zero UnityEngine dependency. Side effects: none.
    /// </remarks>
    public static class SingularityDomePlanner
    {
        /// <summary>Altitude fraction above surface radius placing the suspended silhouette at R + 0.25 R = 1.25 R.</summary>
        /// <remarks>Pre: none. Post: constant 0.25f. Side effects: none.</remarks>
        public const float SilhouetteAltitudeRatio = 0.25f;

        /// <summary>Initial tangent arc distance (m) from #9 settlement center to the shadow-passage portal.</summary>
        /// <remarks>Pre: none. Post: constant 28f. Side effects: none.</remarks>
        public const float PortalOffsetFromSettlementM = 28f;

        /// <summary>Surface exit clearance (m) outside the portal mouth along its facing tangent.</summary>
        /// <remarks>Pre: none. Post: constant 5f. Side effects: none.</remarks>
        public const float SurfaceExitOffsetM = 5f;

        /// <summary>Number of completed terrain trials required before Nadia opens the shadow passage in Loop 1.</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int RequiredTrialsToUnlock = 10;

        private const int RingAngleSamples = 16;
        private static readonly float[] PortalSearchRadiiM = { PortalOffsetFromSettlementM, 36f, 44f };

        /// <summary>Builds the deterministic 1x4 room layout for the Singularity Dome interior scene.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: non-null spec with 4 connected rooms (Entrance -> OuterCurtain -> InnerVault -> ChessboardFinale).
        /// Side effects: allocates <see cref="SingularityDomeSpec"/> and <see cref="RoomDungeon"/>.
        /// </remarks>
        public static SingularityDomeSpec BuildLayout()
        {
            const int width = 1;
            const int height = 4;

            var rooms = new[]
            {
                new DungeonRoom(0, 0, DungeonRoomRole.Entrance, RoomDungeon.North,
                    RoomShape.DeadEnd, 0, "space_dome_entry", Array.Empty<string>()),
                new DungeonRoom(0, 1, DungeonRoomRole.Normal, RoomDungeon.South | RoomDungeon.North,
                    RoomShape.Straight, 0, "space_dome_outer_curtain", Array.Empty<string>()),
                new DungeonRoom(0, 2, DungeonRoomRole.Guard, RoomDungeon.South | RoomDungeon.North,
                    RoomShape.Straight, 0, "space_dome_inner_vault", Array.Empty<string>()),
                new DungeonRoom(0, 3, DungeonRoomRole.Boss, RoomDungeon.South,
                    RoomShape.DeadEnd, 2, "space_dome_chessboard", Array.Empty<string>()),
            };

            var cellToRoom = new[] { 0, 1, 2, 3 };
            RoomGridStyle style = AdvancedTerrains.IndoorGridStyle;
            var dungeon = new RoomDungeon("space", width, height, rooms, cellToRoom,
                entrance: 0, guard: 2, boss: 3, style: style);
            return new SingularityDomeSpec(dungeon);
        }

        /// <summary>Computes the unit sphere direction directly above #9 where the suspended silhouette hangs.</summary>
        /// <remarks>
        /// Pre: <paramref name="southSettlementCenter"/> is finite and non-zero.
        /// Post: unit vector equal to normalized <paramref name="southSettlementCenter"/>.
        /// Side effects: none.
        /// </remarks>
        public static float3 ComputeSilhouetteDirection(float3 southSettlementCenter)
        {
            Contract.Requires(math.all(math.isfinite(southSettlementCenter)) && math.lengthsq(southSettlementCenter) > 0f,
                "southSettlementCenter must be finite and non-zero");
            return math.normalize(southSettlementCenter);
        }

        /// <summary>Computes the silhouette altitude (m) above sea level so radial distance equals ~1.25 R.</summary>
        /// <remarks>
        /// Pre: <paramref name="planetRadius"/> is finite and &gt; 0.
        /// Post: returns <paramref name="planetRadius"/> * <see cref="SilhouetteAltitudeRatio"/>.
        /// Side effects: none.
        /// </remarks>
        public static float ComputeSilhouetteAltitudeM(float planetRadius)
        {
            Contract.Requires(math.isfinite(planetRadius) && planetRadius > 0f, "planetRadius must be finite and > 0");
            return planetRadius * SilhouetteAltitudeRatio;
        }

        /// <summary>Computes a clear unit direction for the #9 shadow-passage portal entrance.</summary>
        /// <remarks>
        /// Pre: <paramref name="southSettlementCenter"/> is finite and non-zero; <paramref name="planetRadius"/> is finite and &gt; 0.
        /// Post: unit vector displaced from <paramref name="southSettlementCenter"/> along concentric rings (28/36/44 m),
        ///       returning the first candidate accepted by <paramref name="isClear"/>, or the initial east candidate if null or none match.
        /// Side effects: invokes <paramref name="isClear"/> if provided.
        /// </remarks>
        public static float3 ComputeShadowPassagePortalDirection(
            float3 southSettlementCenter,
            float planetRadius,
            Func<float3, bool> isClear = null)
        {
            Contract.Requires(math.all(math.isfinite(southSettlementCenter)) && math.lengthsq(southSettlementCenter) > 0f,
                "southSettlementCenter must be finite and non-zero");
            Contract.Requires(math.isfinite(planetRadius) && planetRadius > 0f, "planetRadius must be finite and > 0");

            float3 up = math.normalize(southSettlementCenter);
            PlanetFrame frame = PlanetFrame.FromUp(up);
            float3 fallback = StepTangent(up, frame.East, PortalOffsetFromSettlementM, planetRadius);
            if (isClear == null)
            {
                return fallback;
            }

            for (int r = 0; r < PortalSearchRadiiM.Length; r++)
            {
                float distM = PortalSearchRadiiM[r];
                for (int i = 0; i < RingAngleSamples; i++)
                {
                    float angle = i * (2f * math.PI / RingAngleSamples);
                    float3 tangent = frame.East * math.cos(angle) + frame.North * math.sin(angle);
                    float3 candidate = StepTangent(up, tangent, distM, planetRadius);
                    if (isClear(candidate))
                    {
                        return candidate;
                    }
                }
            }

            return fallback;
        }

        /// <summary>Computes the unit surface exit direction stepped outward from the shadow-passage portal.</summary>
        /// <remarks>
        /// Pre: <paramref name="portalDir"/> and <paramref name="portalFacing"/> are finite and non-zero;
        ///      <paramref name="planetRadius"/> is finite and &gt; 0; <paramref name="offsetM"/> is finite and &gt;= 0.
        /// Post: unit vector stepped by <paramref name="offsetM"/> along the tangent projection of <paramref name="portalFacing"/>.
        /// Side effects: none.
        /// </remarks>
        public static float3 ComputeSurfaceExitDirection(
            float3 portalDir,
            float3 portalFacing,
            float planetRadius,
            float offsetM = SurfaceExitOffsetM)
        {
            Contract.Requires(math.all(math.isfinite(portalDir)) && math.lengthsq(portalDir) > 0f,
                "portalDir must be finite and non-zero");
            Contract.Requires(math.all(math.isfinite(portalFacing)) && math.lengthsq(portalFacing) > 0f,
                "portalFacing must be finite and non-zero");
            Contract.Requires(math.isfinite(planetRadius) && planetRadius > 0f, "planetRadius must be finite and > 0");
            Contract.Requires(math.isfinite(offsetM) && offsetM >= 0f, "offsetM must be finite and >= 0");

            float3 up = math.normalize(portalDir);
            float3 tangent = portalFacing - up * math.dot(portalFacing, up);
            if (math.lengthsq(tangent) <= 1e-8f)
            {
                tangent = PlanetFrame.FromUp(up).East;
            }
            else
            {
                tangent = math.normalize(tangent);
            }

            return StepTangent(up, tangent, offsetM, planetRadius);
        }

        /// <summary>Whether the shadow-passage portal to the Singularity Dome is unlocked.</summary>
        /// <remarks>
        /// Pre: <paramref name="completedTrialsCount"/> &gt;= 0.
        /// Post: true iff all 10 trials are complete, the rival finale is done, or NG+ is unlocked.
        /// Side effects: none.
        /// </remarks>
        public static bool CanEnterSingularityDome(int completedTrialsCount, bool rivalQuestDone, bool ngPlusUnlocked)
        {
            Contract.Requires(completedTrialsCount >= 0, "completedTrialsCount must be >= 0");
            return completedTrialsCount >= RequiredTrialsToUnlock || rivalQuestDone || ngPlusUnlocked;
        }

        /// <summary>Whether the specified Singularity Dome battle stage is unlocked for entry/interaction.</summary>
        /// <remarks>
        /// Pre: <paramref name="stage"/> is a defined <see cref="SingularityDomeStage"/>.
        /// Post: OuterCurtain always true; InnerVault requires phase1Cleared; ChessboardFinale requires both prior phases.
        /// Side effects: none.
        /// </remarks>
        public static bool IsStageUnlocked(SingularityDomeStage stage, bool phase1Cleared, bool phase2Cleared)
        {
            Contract.Requires(Enum.IsDefined(typeof(SingularityDomeStage), stage), "stage must be defined");
            return stage switch
            {
                SingularityDomeStage.OuterCurtain => true,
                SingularityDomeStage.InnerVault => phase1Cleared,
                SingularityDomeStage.ChessboardFinale => phase1Cleared && phase2Cleared,
                _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "unsupported dome stage"),
            };
        }

        private static float3 StepTangent(float3 up, float3 unitTangent, float distanceM, float planetRadius)
        {
            float angle = distanceM / planetRadius;
            return math.normalize(up * math.cos(angle) + unitTangent * math.sin(angle));
        }
    }
}
