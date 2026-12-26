using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Tundra footing classification (P3-44): dry frost mound vs thawed seasonal mud hollow.</summary>
    /// <remarks>Pre: none. Post: stable integer values. Side effects: none.</remarks>
    public enum TundraFootingKind
    {
        DryFrostMound = 0,
        ThawedMudHollow = 1,
        FrozenGround = 2,
    }

    /// <summary>Swamp surface footing classification (P3-48): solid peat island, shallow wading, or deep mud.</summary>
    /// <remarks>Pre: none. Post: stable integer values. Side effects: none.</remarks>
    public enum SwampFootingKind
    {
        SolidPeatIsland = 0,
        ShallowWading = 1,
        DeepMud = 2,
    }

    /// <summary>Canyon upstream flash-flood stage (P3-48).</summary>
    /// <remarks>Pre: none. Post: stable integer values. Side effects: none.</remarks>
    public enum CanyonFloodStage
    {
        Dry = 0,
        Warning = 1,
        FlashFlood = 2,
    }

    /// <summary>Dynamic river-valley ford evaluation under precipitation (P3-48).</summary>
    /// <remarks>Pre: returned by <see cref="LandformTraversalRules.EvaluateRiverFordState"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct RiverFordState
    {
        /// <summary>Creates a river ford state.</summary>
        /// <remarks>Pre: waterRiseM &gt;= 0, totalDepthM &gt;= 0. Post: fields initialized. Side effects: none.</remarks>
        public RiverFordState(float waterRiseM, float totalDepthM, bool needsAlternateFord, bool mainRouteBlocked, float moveSpeedScale)
        {
            WaterRiseM = waterRiseM;
            TotalDepthM = totalDepthM;
            NeedsAlternateFord = needsAlternateFord;
            MainRouteBlocked = mainRouteBlocked;
            MoveSpeedScale = moveSpeedScale;
        }

        /// <summary>Extra water stage added by rainfall (m).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float WaterRiseM { get; }

        /// <summary>Resulting local water depth at the ford sample (m).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float TotalDepthM { get; }

        /// <summary>True when depth exceeds safe shallow wading (&gt; 0.65 m) and players should pick a higher ford.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool NeedsAlternateFord { get; }

        /// <summary>Always false for main-route points (rising rivers never seal the main line).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool MainRouteBlocked { get; }

        /// <summary>Movement speed multiplier from local ford depth.</summary>
        /// <remarks>Pre: none. Post: in (0, 1]. Side effects: none.</remarks>
        public float MoveSpeedScale { get; }
    }

    /// <summary>Forest canopy clearing and shrub-cover stealth state (P3-48).</summary>
    /// <remarks>Pre: returned by <see cref="LandformTraversalRules.EvaluateForestCover"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct ForestCoverState
    {
        /// <summary>Creates a forest cover evaluation snapshot.</summary>
        /// <remarks>Pre: none. Post: fields initialized. Side effects: none.</remarks>
        public ForestCoverState(bool inCanopyClearing, bool hasStealthCover)
        {
            InCanopyClearing = inCanopyClearing;
            HasStealthCover = hasStealthCover;
        }

        /// <summary>True when standing in an open canopy gap / clearing.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool InCanopyClearing { get; }

        /// <summary>True when concealed by shrubs, tree cover, or crouch posture.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool HasStealthCover { get; }
    }

    /// <summary>Desert dune footing evaluation (P3-48).</summary>
    /// <remarks>Pre: returned by <see cref="LandformTraversalRules.EvaluateDesertSurface"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct DesertFootingState
    {
        /// <summary>Creates a desert footing snapshot.</summary>
        /// <remarks>Pre: moveSpeedScale &gt; 0. Post: fields initialized. Side effects: none.</remarks>
        public DesertFootingState(bool isLeewardSlipFace, bool isQuicksand, float moveSpeedScale)
        {
            IsLeewardSlipFace = isLeewardSlipFace;
            IsQuicksand = isQuicksand;
            MoveSpeedScale = moveSpeedScale;
        }

        /// <summary>True on a steep downwind slip face (slope &gt; 18 deg facing downwind).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsLeewardSlipFace { get; }

        /// <summary>True only when water saturation allows quicksand formation.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsQuicksand { get; }

        /// <summary>Movement speed multiplier for this footing.</summary>
        /// <remarks>Pre: none. Post: in (0, 1]. Side effects: none.</remarks>
        public float MoveSpeedScale { get; }
    }

    /// <summary>Canyon flash-flood evaluation state (P3-48).</summary>
    /// <remarks>Pre: returned by <see cref="LandformTraversalRules.EvaluateCanyonFlood"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct CanyonFloodState
    {
        /// <summary>Creates a canyon flash-flood snapshot.</summary>
        /// <remarks>Pre: none. Post: fields initialized. Side effects: none.</remarks>
        public CanyonFloodState(CanyonFloodStage stage, bool isOnSafeTerrace, bool floodActiveHere, bool mainRouteBlocked, float moveSpeedScale)
        {
            Stage = stage;
            IsOnSafeTerrace = isOnSafeTerrace;
            FloodActiveHere = floodActiveHere;
            MainRouteBlocked = mainRouteBlocked;
            MoveSpeedScale = moveSpeedScale;
        }

        /// <summary>Current flood escalation stage.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="CanyonFloodStage"/>. Side effects: none.</remarks>
        public CanyonFloodStage Stage { get; }

        /// <summary>True when high enough on canyon terraces to stay clear of the flood wave.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsOnSafeTerrace { get; }

        /// <summary>True when flood water currently covers this point.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool FloodActiveHere { get; }

        /// <summary>Always false for main-route points (terraces preserve the main path).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool MainRouteBlocked { get; }

        /// <summary>Movement speed multiplier at this position.</summary>
        /// <remarks>Pre: none. Post: in (0, 1]. Side effects: none.</remarks>
        public float MoveSpeedScale { get; }
    }

    /// <summary>Quantitative bare-terrain silhouette metrics used to differentiate P3-46 landforms without vegetation.</summary>
    /// <remarks>Pre: returned by <see cref="LandformTraversalRules.MeasureStampShape"/>. Post: finite non-negative metrics. Side effects: none.</remarks>
    public readonly struct LandformShapeMetrics
    {
        /// <summary>Creates a bare-terrain shape metrics record.</summary>
        /// <remarks>Pre: none. Post: fields initialized. Side effects: none.</remarks>
        public LandformShapeMetrics(
            float medianSlope,
            float p90Slope,
            float flatSummitFraction,
            float ridgeSharpness,
            float dipVsScarpAsymmetry,
            float domeConvexityFraction)
        {
            MedianSlope = medianSlope;
            P90Slope = p90Slope;
            FlatSummitFraction = flatSummitFraction;
            RidgeSharpness = ridgeSharpness;
            DipVsScarpAsymmetry = dipVsScarpAsymmetry;
            DomeConvexityFraction = domeConvexityFraction;
        }

        /// <summary>Median gradient magnitude across the stamp interior.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float MedianSlope { get; }

        /// <summary>90th-percentile gradient magnitude across the stamp interior.</summary>
        /// <remarks>Pre: none. Post: &gt;= MedianSlope. Side effects: none.</remarks>
        public float P90Slope { get; }

        /// <summary>Fraction of upper-half elevation samples that are nearly flat (slope &lt; 0.08).</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float FlatSummitFraction { get; }

        /// <summary>Mean absolute Laplacian magnitude of high-relief samples (high on sharp mountain ridges).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float RidgeSharpness { get; }

        /// <summary>Ratio of steepest opposing signed-slope percentiles (high on tilted slate cuestas).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float DipVsScarpAsymmetry { get; }

        /// <summary>Fraction of elevated samples curving convexly downward on all sides (high on granite domes).</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float DomeConvexityFraction { get; }
    }

    /// <summary>Quantitative coastal profile metrics separating archipelago reefs/shoals from steep fjords (P3-47).</summary>
    /// <remarks>Pre: returned by <see cref="LandformTraversalRules.MeasureCoastalProfile"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct CoastalProfileMetrics
    {
        /// <summary>Creates a coastal profile metrics record.</summary>
        /// <remarks>Pre: none. Post: fields initialized. Side effects: none.</remarks>
        public CoastalProfileMetrics(float shallowShoalFraction, float steepBankFraction, int landingSiteCount)
        {
            ShallowShoalFraction = shallowShoalFraction;
            SteepBankFraction = steepBankFraction;
            LandingSiteCount = landingSiteCount;
        }

        /// <summary>Fraction of sea samples near sea level (&lt;= 0.08 normalized depth) suitable for shoal wading.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float ShallowShoalFraction { get; }

        /// <summary>Fraction of shoreline land samples with steep rock banks.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float SteepBankFraction { get; }

        /// <summary>Number of gentle dry shoreline samples adjacent to water.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int LandingSiteCount { get; }
    }

    /// <summary>
    /// Pure C# traversal, footing, dynamic hydrology, and bare-shape verification rules for P3-43..48.
    /// Zero UnityEngine dependencies.
    /// </summary>
    /// <remarks>
    /// REQ: docs/design/landform-identity.md.
    /// Pre: per method. Post: stateless, deterministic pure evaluation. Side effects: none.
    /// </remarks>
    public static class LandformTraversalRules
    {
        /// <summary>Maximum safe shallow wading depth before a river ford prompts an alternate crossing (m).</summary>
        /// <remarks>Pre: none. Post: constant 0.65f. Side effects: none.</remarks>
        public const float ShallowFordLimitM = 0.65f;

        /// <summary>Minimum height above canyon channel floor considered a safe flood terrace (m).</summary>
        /// <remarks>Pre: none. Post: constant 2.2f. Side effects: none.</remarks>
        public const float CanyonSafeTerraceHeightM = 2.2f;

        /// <summary>Rain permille threshold triggering a canyon flash-flood warning.</summary>
        /// <remarks>Pre: none. Post: constant 350. Side effects: none.</remarks>
        public const int CanyonWarningRainPermille = 350;

        /// <summary>Rain permille threshold triggering an active canyon flash flood.</summary>
        /// <remarks>Pre: none. Post: constant 650. Side effects: none.</remarks>
        public const int CanyonFloodRainPermille = 650;

        /// <summary>Returns true if a volcano_foothills stamp contains a dry cooled-ridge path bypassing the hot center crater.</summary>
        /// <remarks>Pre: stamp non-null. Post: deterministic BFS over the ring around the crater. Side effects: none.</remarks>
        public static bool HasCooledRidgeBypass(TemplateSource stamp, int hotRadiusCells = 24)
        {
            Contract.Requires(stamp != null, "stamp is required");
            Contract.Requires(hotRadiusCells >= 1 && hotRadiusCells < stamp.Size / 2, "hotRadiusCells out of range");

            const int step = 4;
            int n = stamp.Size / step;
            int half = stamp.Size / 2;
            int start = (n / 4) * n + (n / 2);
            int goal = ((3 * n) / 4) * n + (n / 2);

            return GridBfs(stamp, step, start, goal, (x, y, h, w) =>
            {
                if (w == 1) return false;
                int dx = x - half;
                int dy = y - half;
                return dx * dx + dy * dy > hotRadiusCells * hotRadiusCells;
            }, maxStepDelta: 12000);
        }

        /// <summary>Returns true if a basalt_terrace stamp provides a connected stepped ascent route from low edge to terrace top.</summary>
        /// <remarks>Pre: stamp non-null; planetRadiusM &gt; 0. Post: deterministic BFS checking adjacent column-step reachability. Side effects: none.</remarks>
        public static bool HasBasaltStepAscentRoute(TemplateSource stamp, float planetRadiusM)
        {
            Contract.Requires(stamp != null, "stamp is required");
            Contract.Requires(planetRadiusM > 0f, "planetRadiusM must be > 0");

            const int step = 4;
            int n = stamp.Size / step;
            int lowCell = 0;
            int highCell = 0;
            ushort minH = ushort.MaxValue;
            ushort maxH = 0;

            for (int gy = 2; gy < n - 2; gy++)
            {
                for (int gx = 2; gx < n - 2; gx++)
                {
                    ushort h = stamp.Heights[(gy * step) * stamp.Size + (gx * step)];
                    if (h < minH) { minH = h; lowCell = gy * n + gx; }
                    if (h > maxH) { maxH = h; highCell = gy * n + gx; }
                }
            }

            if (maxH <= minH) return false;
            return GridBfs(stamp, step, lowCell, highCell, (_, _, _, w) => w != 1, maxStepDelta: 14000);
        }

        /// <summary>Returns true if a rift_valley stamp has both a longitudinal floor path and a transverse dry crossing.</summary>
        /// <remarks>Pre: stamp non-null. Post: checks dry land connectivity between opposite margins. Side effects: none.</remarks>
        public static bool HasRiftValleyFloorAndCrossingRoute(TemplateSource stamp)
        {
            Contract.Requires(stamp != null, "stamp is required");
            const int step = 4;
            int n = stamp.Size / step;
            bool ew = FindDryBorderPath(stamp, step, n, eastWest: true, maxStepDelta: 18000);
            bool ns = FindDryBorderPath(stamp, step, n, eastWest: false, maxStepDelta: 18000);
            return ew && ns;
        }

        /// <summary>Evaluates tundra footing (P3-44): dry frost mounds stay firm while thawed hollows slow movement.</summary>
        /// <remarks>Pre: localMound01 finite. Post: speedScale in [0.72, 1.0]. Side effects: none.</remarks>
        public static TundraFootingKind EvaluateTundraFooting(float groundAltM, float seaLevelM, float localMound01, Season? season, out float moveSpeedScale)
        {
            Contract.Requires(math.isfinite(groundAltM) && math.isfinite(seaLevelM) && math.isfinite(localMound01), "inputs must be finite");
            if (season == Season.Winter || !season.HasValue)
            {
                moveSpeedScale = 1.0f;
                return TundraFootingKind.FrozenGround;
            }

            bool isDryMound = localMound01 >= 0.48f || (groundAltM - seaLevelM) >= 1.2f;
            if (isDryMound)
            {
                moveSpeedScale = 1.0f;
                return TundraFootingKind.DryFrostMound;
            }

            moveSpeedScale = 0.72f;
            return TundraFootingKind.ThawedMudHollow;
        }

        /// <summary>Verifies an ice_field stamp forms a continuous dome sloping downward outside isolated nunataks.</summary>
        /// <remarks>Pre: stamp non-null. Post: true when inner median exceeds outer rim median and water is absent. Side effects: none.</remarks>
        public static bool VerifyIceDomeContinuity(TemplateSource iceField)
        {
            Contract.Requires(iceField != null, "iceField is required");
            int seaCount = 0;
            for (int i = 0; i < iceField.Water.Length; i++)
            {
                if (iceField.Water[i] == 1) seaCount++;
            }

            if (seaCount != 0) return false;
            float innerMean = MeanHeightInRing(iceField, 0f, 0.35f);
            float outerMean = MeanHeightInRing(iceField, 0.65f, 0.92f);
            return innerMean > outerMean + 4000f;
        }

        /// <summary>Verifies a glacier stamp has walkable dry/moraine paths bypassing the snout crevasse stretch.</summary>
        /// <remarks>Pre: stamp non-null. Post: true when both edges connect along dry cells with gentle steps. Side effects: none.</remarks>
        public static bool VerifyGlacierMoraineBypass(TemplateSource glacier)
        {
            Contract.Requires(glacier != null, "glacier is required");
            const int step = 4;
            int n = glacier.Size / step;
            return FindDryBorderPath(glacier, step, n, eastWest: true, maxStepDelta: 15000) ||
                   FindDryBorderPath(glacier, step, n, eastWest: false, maxStepDelta: 15000);
        }

        /// <summary>Verifies a tundra stamp contains both thaw lakes (water) and raised dry frost mounds.</summary>
        /// <remarks>Pre: stamp non-null. Post: true when lakes and dry mounds coexist. Side effects: none.</remarks>
        public static bool VerifyTundraDryMounds(TemplateSource tundra)
        {
            Contract.Requires(tundra != null, "tundra is required");
            int seaQ = (int)(tundra.SeaNorm * 65536f);
            int lakes = 0;
            int dryMounds = 0;
            for (int i = 0; i < tundra.Heights.Length; i++)
            {
                if (tundra.Water[i] == 1) lakes++;
                else if (tundra.Heights[i] > seaQ + 6000) dryMounds++;
            }

            return lakes > 0 && dryMounds > tundra.Heights.Length / 10;
        }

        /// <summary>Verifies a cirque stamp has a walkable dry path from inside the basin lake margin out to the stamp rim.</summary>
        /// <remarks>Pre: stamp non-null. Post: BFS from any dry tarn-adjacent cell reaches the outer ring. Side effects: none.</remarks>
        public static bool VerifyCirqueOutletSaddle(TemplateSource cirque)
        {
            Contract.Requires(cirque != null, "cirque is required");
            const int step = 4;
            int n = cirque.Size / step;
            int tarnEdge = -1;
            for (int gy = 2; gy < n - 2 && tarnEdge < 0; gy++)
            {
                for (int gx = 2; gx < n - 2; gx++)
                {
                    int idx = (gy * step) * cirque.Size + (gx * step);
                    if (cirque.Water[idx] == 1) continue;
                    bool nearLake =
                        cirque.Water[((gy - 1) * step) * cirque.Size + (gx * step)] == 1 ||
                        cirque.Water[((gy + 1) * step) * cirque.Size + (gx * step)] == 1 ||
                        cirque.Water[(gy * step) * cirque.Size + ((gx - 1) * step)] == 1 ||
                        cirque.Water[(gy * step) * cirque.Size + ((gx + 1) * step)] == 1;
                    if (nearLake)
                    {
                        tarnEdge = gy * n + gx;
                        break;
                    }
                }
            }

            if (tarnEdge < 0) return false;
            return CanReachBorder(cirque, step, n, tarnEdge, maxStepDelta: 18000);
        }

        /// <summary>Verifies a moraine stamp mixes kettle lakes with dry drumlin crests connecting across the field.</summary>
        /// <remarks>Pre: stamp non-null. Post: true when kettle lakes exist and opposite sides remain connected. Side effects: none.</remarks>
        public static bool VerifyMoraineDrumlinGravelBands(TemplateSource moraine)
        {
            Contract.Requires(moraine != null, "moraine is required");
            int lakes = 0;
            for (int i = 0; i < moraine.Water.Length; i++)
            {
                if (moraine.Water[i] == 1) lakes++;
            }

            if (lakes == 0) return false;
            const int step = 4;
            int n = moraine.Size / step;
            return FindDryBorderPath(moraine, step, n, eastWest: true, maxStepDelta: 14000) ||
                   FindDryBorderPath(moraine, step, n, eastWest: false, maxStepDelta: 14000);
        }

        /// <summary>Measures bare-terrain shape metrics for P3-46 differentiation without vegetation or materials.</summary>
        /// <remarks>Pre: stamp non-null; planetRadiusM &gt; 0. Post: deterministic quantitative profile. Side effects: none.</remarks>
        public static LandformShapeMetrics MeasureStampShape(TemplateSource stamp, float planetRadiusM)
        {
            Contract.Requires(stamp != null, "stamp is required");
            Contract.Requires(planetRadiusM > 0f, "planetRadiusM must be > 0");

            float amplitudeM = planetRadiusM * PlanetTemplates.AmplitudeFractionOfRadius *
                               math.clamp(stamp.ReliefM / 2500f, 0.35f, 1f);
            float cellM = (planetRadiusM * 2f * math.tan(TemplatePlanner.DefaultHalfAngleRad)) / stamp.Size;
            float scale = amplitudeM / (65535f * math.max(0.1f, cellM));

            var slopes = new List<float>();
            var signedX = new List<float>();
            var signedY = new List<float>();
            int upperSamples = 0;
            int flatUpper = 0;
            int convexSamples = 0;
            int elevatedSamples = 0;
            double lapSum = 0.0;
            int lapCount = 0;

            ushort minH = ushort.MaxValue;
            ushort maxH = 0;
            for (int i = 0; i < stamp.Heights.Length; i++)
            {
                ushort h = stamp.Heights[i];
                if (h < minH) minH = h;
                if (h > maxH) maxH = h;
            }

            float midH = (minH + maxH) * 0.5f;
            int s = stamp.Size;
            for (int y = 16; y < s - 16; y += 2)
            {
                for (int x = 16; x < s - 16; x += 2)
                {
                    int idx = y * s + x;
                    float h = stamp.Heights[idx];
                    float hx = (stamp.Heights[idx + 1] - stamp.Heights[idx - 1]) * 0.5f * scale;
                    float hy = (stamp.Heights[idx + s] - stamp.Heights[idx - s]) * 0.5f * scale;
                    float slope = math.sqrt(hx * hx + hy * hy);
                    slopes.Add(slope);
                    signedX.Add(hx);
                    signedY.Add(hy);

                    if (h >= midH)
                    {
                        upperSamples++;
                        if (slope < 0.08f) flatUpper++;
                        float lap = (stamp.Heights[idx + 1] + stamp.Heights[idx - 1] +
                                     stamp.Heights[idx + s] + stamp.Heights[idx - s] - 4f * h) * scale;
                        lapSum += math.abs(lap);
                        lapCount++;
                    }

                    if (h > minH + (maxH - minH) * 0.35f)
                    {
                        elevatedSamples++;
                        float d2x = stamp.Heights[idx + 1] + stamp.Heights[idx - 1] - 2f * h;
                        float d2y = stamp.Heights[idx + s] + stamp.Heights[idx - s] - 2f * h;
                        if (d2x < -20f && d2y < -20f) convexSamples++;
                    }
                }
            }

            slopes.Sort();
            signedX.Sort();
            signedY.Sort();

            float median = slopes.Count > 0 ? slopes[slopes.Count / 2] : 0f;
            float p90 = slopes.Count > 0 ? slopes[(int)(slopes.Count * 0.9f)] : 0f;
            float flatSummit = upperSamples > 0 ? (float)flatUpper / upperSamples : 0f;
            float ridge = lapCount > 0 ? (float)(lapSum / lapCount) : 0f;
            float asymX = AxisAsymmetry(signedX);
            float asymY = AxisAsymmetry(signedY);
            float asym = math.max(asymX, asymY);
            float convex = elevatedSamples > 0 ? (float)convexSamples / elevatedSamples : 0f;

            return new LandformShapeMetrics(median, p90, flatSummit, ridge, asym, convex);
        }

        /// <summary>Measures coastal shoal and steep-bank ratios separating archipelago from fjord (P3-47).</summary>
        /// <remarks>Pre: stamp non-null; planetRadiusM &gt; 0. Post: deterministic coastal metrics. Side effects: none.</remarks>
        public static CoastalProfileMetrics MeasureCoastalProfile(TemplateSource stamp, float planetRadiusM)
        {
            Contract.Requires(stamp != null, "stamp is required");
            Contract.Requires(planetRadiusM > 0f, "planetRadiusM must be > 0");

            int s = stamp.Size;
            float amplitudeM = planetRadiusM * PlanetTemplates.AmplitudeFractionOfRadius *
                               math.clamp(stamp.ReliefM / 2500f, 0.35f, 1f);
            float cellM = (planetRadiusM * 2f * math.tan(TemplatePlanner.DefaultHalfAngleRad)) / s;
            float scale = amplitudeM / (65535f * math.max(0.1f, cellM));

            int seaSamples = 0;
            int shallowSea = 0;
            int shoreLand = 0;
            int steepShore = 0;
            int landings = 0;

            for (int y = 24; y < s - 24; y += 2)
            {
                for (int x = 24; x < s - 24; x += 2)
                {
                    int idx = y * s + x;
                    if (stamp.Water[idx] == 1)
                    {
                        seaSamples++;
                        float n = stamp.Heights[idx] * (1f / 65535f);
                        float depthM = ((stamp.SeaNorm - n) / math.max(0.01f, 1f - stamp.SeaNorm) + 0.12f) * amplitudeM;
                        if (depthM <= 2.5f)
                        {
                            shallowSea++;
                        }

                        continue;
                    }

                    bool touchesWater = stamp.Water[idx - 2] == 1 || stamp.Water[idx + 2] == 1 ||
                                        stamp.Water[idx - 2 * s] == 1 || stamp.Water[idx + 2 * s] == 1;
                    if (!touchesWater) continue;

                    shoreLand++;
                    float hx = (stamp.Heights[idx + 1] - stamp.Heights[idx - 1]) * 0.5f * scale;
                    float hy = (stamp.Heights[idx + s] - stamp.Heights[idx - s]) * 0.5f * scale;
                    float slope = math.sqrt(hx * hx + hy * hy);
                    if (slope >= 0.32f) steepShore++;
                    else if (slope <= 0.16f) landings++;
                }
            }

            float shoalFrac = seaSamples > 0 ? (float)shallowSea / seaSamples : 0f;
            float steepFrac = shoreLand > 0 ? (float)steepShore / shoreLand : 0f;
            return new CoastalProfileMetrics(shoalFrac, steepFrac, landings);
        }

        /// <summary>Evaluates dynamic river_valley ford depth and crossing guidance under rainfall (P3-48).</summary>
        /// <remarks>Pre: rainPermille in [0, 1000]; riverMask in [0, 1]. Post: never marks a main-route point blocked. Side effects: none.</remarks>
        public static RiverFordState EvaluateRiverFordState(int rainPermille, float riverMask, float groundAltM, float seaLevelM, bool onMainRoute)
        {
            Contract.Requires(rainPermille >= 0 && rainPermille <= 1000, "rainPermille must be in [0, 1000]");
            Contract.Requires(math.isfinite(riverMask), "riverMask must be finite");

            float riseM = (rainPermille / 1000f) * 0.95f;
            float baseDepthM = math.saturate(riverMask) * 0.35f + math.max(0f, seaLevelM - groundAltM);
            float totalDepthM = onMainRoute ? math.min(baseDepthM + riseM * 0.35f, ShallowFordLimitM * 0.9f) : baseDepthM + riseM;
            bool needsAlternate = !onMainRoute && riverMask > 0.25f && totalDepthM > ShallowFordLimitM;
            float speedScale = totalDepthM > ShallowFordLimitM ? 0.62f : totalDepthM > 0.25f ? 0.85f : 1.0f;
            return new RiverFordState(riseM, totalDepthM, needsAlternate, mainRouteBlocked: false, speedScale);
        }

        /// <summary>Evaluates forest canopy clearings vs shrub/tree stealth cover (P3-48).</summary>
        /// <remarks>Pre: canopyDensity finite. Post: deterministic booleans. Side effects: none.</remarks>
        public static ForestCoverState EvaluateForestCover(float canopyDensity, bool nearShrubOrTreeCover, bool isCrouching)
        {
            Contract.Requires(math.isfinite(canopyDensity), "canopyDensity must be finite");
            return new ForestCoverState(
                inCanopyClearing: canopyDensity < 0.25f,
                hasStealthCover: nearShrubOrTreeCover || isCrouching);
        }

        /// <summary>Evaluates swamp footing between solid peat islands, shallow wading, and deep mud (P3-48).</summary>
        /// <remarks>Pre: groundAltM, seaLevelM, hummock01 finite. Post: speedScale in [0.55, 1.0]. Side effects: none.</remarks>
        public static SwampFootingKind EvaluateSwampSurface(float groundAltM, float seaLevelM, float hummock01, bool onRoad, out float moveSpeedScale)
        {
            Contract.Requires(math.isfinite(groundAltM) && math.isfinite(seaLevelM) && math.isfinite(hummock01), "inputs must be finite");
            if (onRoad || hummock01 >= 0.56f || (groundAltM - seaLevelM) >= 1.35f)
            {
                moveSpeedScale = 1.0f;
                return SwampFootingKind.SolidPeatIsland;
            }

            if (groundAltM >= seaLevelM + 0.35f)
            {
                moveSpeedScale = 0.85f;
                return SwampFootingKind.ShallowWading;
            }

            moveSpeedScale = 0.55f;
            return SwampFootingKind.DeepMud;
        }

        /// <summary>Evaluates desert windward/leeward slip-face footing and saturation-gated quicksand (P3-48).</summary>
        /// <remarks>Pre: slopeDeg &gt;= 0; moisturePermille in [0, 1000]. Post: quicksand only when saturated. Side effects: none.</remarks>
        public static DesertFootingState EvaluateDesertSurface(float slopeDeg, bool facingDownwind, int moisturePermille, LiquidWaterState water)
        {
            Contract.Requires(math.isfinite(slopeDeg) && slopeDeg >= 0f, "slopeDeg must be >= 0");
            Contract.Requires(moisturePermille >= 0 && moisturePermille <= 1000, "moisturePermille must be in [0, 1000]");

            bool quicksand = moisturePermille >= GeneralLandformRules.QuicksandSaturationMoisturePermille ||
                             water == LiquidWaterState.PersistentLiquid;
            bool slipFace = slopeDeg > 18f && facingDownwind;
            float speed = quicksand ? 0.45f : slipFace ? 0.68f : 1.0f;
            return new DesertFootingState(slipFace, quicksand, speed);
        }

        /// <summary>Evaluates canyon flash-flood escalation from upstream rain (P3-48).</summary>
        /// <remarks>Pre: upstreamRainPermille in [0, 1000]; heightAboveFloorM finite. Post: terraces and main routes remain safe. Side effects: none.</remarks>
        public static CanyonFloodState EvaluateCanyonFlood(int upstreamRainPermille, float heightAboveFloorM, bool onMainRoute)
        {
            Contract.Requires(upstreamRainPermille >= 0 && upstreamRainPermille <= 1000, "upstreamRainPermille must be in [0, 1000]");
            Contract.Requires(math.isfinite(heightAboveFloorM), "heightAboveFloorM must be finite");

            CanyonFloodStage stage = upstreamRainPermille >= CanyonFloodRainPermille
                ? CanyonFloodStage.FlashFlood
                : upstreamRainPermille >= CanyonWarningRainPermille
                    ? CanyonFloodStage.Warning
                    : CanyonFloodStage.Dry;

            bool safeTerrace = onMainRoute || heightAboveFloorM >= CanyonSafeTerraceHeightM;
            bool floodHere = stage == CanyonFloodStage.FlashFlood && !safeTerrace;
            float speed = floodHere ? 0.58f : 1.0f;
            return new CanyonFloodState(stage, safeTerrace, floodHere, mainRouteBlocked: false, speed);
        }

        private static float AxisAsymmetry(List<float> sorted)
        {
            if (sorted.Count < 10) return 0f;
            float p10 = math.abs(sorted[(int)(sorted.Count * 0.10f)]);
            float p90 = math.abs(sorted[(int)(sorted.Count * 0.90f)]);
            float lo = math.min(p10, p90);
            float hi = math.max(p10, p90);
            if (hi < 0.05f) return 0f;
            return hi / math.max(0.02f, lo);
        }

        private static float MeanHeightInRing(TemplateSource s, float rMin, float rMax)
        {
            int half = s.Size / 2;
            double sum = 0.0;
            int count = 0;
            for (int y = 0; y < s.Size; y += 2)
            {
                for (int x = 0; x < s.Size; x += 2)
                {
                    float dx = (x - half) / (float)half;
                    float dy = (y - half) / (float)half;
                    float r = math.sqrt(dx * dx + dy * dy);
                    if (r < rMin || r > rMax) continue;
                    sum += s.Heights[y * s.Size + x];
                    count++;
                }
            }

            return count > 0 ? (float)(sum / count) : 0f;
        }

        private static bool FindDryBorderPath(TemplateSource stamp, int step, int n, bool eastWest, int maxStepDelta)
        {
            var visited = new bool[n * n];
            var queue = new Queue<int>();
            for (int k = 2; k < n - 2; k++)
            {
                int gx = eastWest ? 2 : k;
                int gy = eastWest ? k : 2;
                int idx = (gy * step) * stamp.Size + (gx * step);
                if (stamp.Water[idx] == 1) continue;
                int id = gy * n + gx;
                visited[id] = true;
                queue.Enqueue(id);
            }

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                int cx = cur % n;
                int cy = cur / n;
                if ((eastWest && cx >= n - 3) || (!eastWest && cy >= n - 3))
                {
                    return true;
                }

                ushort ch = stamp.Heights[(cy * step) * stamp.Size + (cx * step)];
                TryEnqueue(stamp, step, n, cx - 1, cy, ch, maxStepDelta, visited, queue);
                TryEnqueue(stamp, step, n, cx + 1, cy, ch, maxStepDelta, visited, queue);
                TryEnqueue(stamp, step, n, cx, cy - 1, ch, maxStepDelta, visited, queue);
                TryEnqueue(stamp, step, n, cx, cy + 1, ch, maxStepDelta, visited, queue);
            }

            return false;
        }

        private static bool CanReachBorder(TemplateSource stamp, int step, int n, int start, int maxStepDelta)
        {
            var visited = new bool[n * n];
            var queue = new Queue<int>();
            visited[start] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                int cx = cur % n;
                int cy = cur / n;
                if (cx <= 2 || cx >= n - 3 || cy <= 2 || cy >= n - 3)
                {
                    return true;
                }

                ushort ch = stamp.Heights[(cy * step) * stamp.Size + (cx * step)];
                TryEnqueue(stamp, step, n, cx - 1, cy, ch, maxStepDelta, visited, queue);
                TryEnqueue(stamp, step, n, cx + 1, cy, ch, maxStepDelta, visited, queue);
                TryEnqueue(stamp, step, n, cx, cy - 1, ch, maxStepDelta, visited, queue);
                TryEnqueue(stamp, step, n, cx, cy + 1, ch, maxStepDelta, visited, queue);
            }

            return false;
        }

        private static void TryEnqueue(TemplateSource stamp, int step, int n, int nx, int ny, ushort curH,
            int maxStepDelta, bool[] visited, Queue<int> queue)
        {
            if (nx < 0 || nx >= n || ny < 0 || ny >= n) return;
            int id = ny * n + nx;
            if (visited[id]) return;
            int idx = (ny * step) * stamp.Size + (nx * step);
            if (stamp.Water[idx] == 1) return;
            if (math.abs(stamp.Heights[idx] - curH) > maxStepDelta) return;
            visited[id] = true;
            queue.Enqueue(id);
        }

        private static bool GridBfs(TemplateSource stamp, int step, int start, int goal,
            Func<int, int, ushort, byte, bool> passable, int maxStepDelta)
        {
            int n = stamp.Size / step;
            var visited = new bool[n * n];
            var queue = new Queue<int>();
            int sx = start % n;
            int sy = start / n;
            int sIdx = (sy * step) * stamp.Size + (sx * step);
            if (!passable(sx * step, sy * step, stamp.Heights[sIdx], stamp.Water[sIdx])) return false;

            visited[start] = true;
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                if (cur == goal) return true;
                int cx = cur % n;
                int cy = cur / n;
                ushort ch = stamp.Heights[(cy * step) * stamp.Size + (cx * step)];

                EnqueueIfPassable(stamp, step, n, cx - 1, cy, ch, maxStepDelta, passable, visited, queue);
                EnqueueIfPassable(stamp, step, n, cx + 1, cy, ch, maxStepDelta, passable, visited, queue);
                EnqueueIfPassable(stamp, step, n, cx, cy - 1, ch, maxStepDelta, passable, visited, queue);
                EnqueueIfPassable(stamp, step, n, cx, cy + 1, ch, maxStepDelta, passable, visited, queue);
            }

            return false;
        }

        private static void EnqueueIfPassable(TemplateSource stamp, int step, int n, int nx, int ny, ushort curH,
            int maxStepDelta, Func<int, int, ushort, byte, bool> passable, bool[] visited, Queue<int> queue)
        {
            if (nx < 0 || nx >= n || ny < 0 || ny >= n) return;
            int id = ny * n + nx;
            if (visited[id]) return;
            int idx = (ny * step) * stamp.Size + (nx * step);
            ushort h = stamp.Heights[idx];
            byte w = stamp.Water[idx];
            if (!passable(nx * step, ny * step, h, w)) return;
            if (math.abs(h - curH) > maxStepDelta) return;
            visited[id] = true;
            queue.Enqueue(id);
        }
    }
}
