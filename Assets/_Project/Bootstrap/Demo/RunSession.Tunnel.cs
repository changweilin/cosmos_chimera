using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Subterranean tunnel portal presentation, independent interior scene switching (reusing P3-07
    /// <see cref="RoomDungeonGeometry"/>), and party creature follow-through (P3-16).
    /// REQ: docs/design/settlement-structures.md#隧道.
    /// </summary>
    public sealed partial class RunSession
    {
        private const float TunnelInteractRadiusM = 4.5f;

        private sealed class TunnelInstance
        {
            public TunnelPlan Plan;
            public TunnelInteriorSpec Spec;
            public RoomDungeonGeometry Geometry;
            public PlanetWalls Walls;
            public GameObject SurfacePortalARoot;
            public GameObject SurfacePortalBRoot;
            public GameObject InteriorRoot;
            public PlanetTerrain InteriorTerrain;
            public DungeonAtmosphere Mood;
            public bool Spawned;
            public readonly List<int> InteriorUnits = new List<int>();
            public readonly List<int> ParkedUnits = new List<int>();
            public readonly List<UnityEngine.Object> Owned = new List<UnityEngine.Object>();
        }

        private TunnelNetworkPlan _tunnelNetwork;
        private readonly List<TunnelInstance> _tunnels = new List<TunnelInstance>();
        private TunnelInstance _activeTunnel;
        private bool _tunnelTransitPending;
        private float3 _tunnelTransitDir;
        private readonly List<GameObject> _tunnelHiddenRoots = new List<GameObject>();
        private readonly List<Behaviour> _tunnelDisabledBehaviours = new List<Behaviour>();
        private readonly List<int> _tunnelSuspendedWild = new List<int>();
        private Material _tunnelTerrainMaterial;
        private Shader _tunnelToonShader;

        private bool TunnelInside => _activeTunnel != null;

        internal int TunnelCountForTests => _tunnels.Count;
        internal bool TunnelInsideForTests => TunnelInside;
        internal int ActiveTunnelIdForTests => _activeTunnel != null ? _activeTunnel.Plan.TunnelId : -1;

        internal bool EnterTunnelForTests(int tunnelIndex, bool fromExitPortal = false)
        {
            if (tunnelIndex < 0 || tunnelIndex >= _tunnels.Count || TrialInside || TunnelInside || SingularityDomeInside || StrongholdInside)
            {
                return false;
            }

            if ((_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle)
            {
                return false;
            }

            EnterTunnel(_tunnels[tunnelIndex], fromExitPortal);
            return true;
        }

        internal bool ExitTunnelForTests(bool throughExitPortal)
        {
            if (!TunnelInside)
            {
                return false;
            }

            ExitTunnel(throughExitPortal);
            return true;
        }

        private void ConfigureTunnels(in PlanetConfig config, Func<float3, bool> isLand, Material terrainMaterial, Shader toonShader)
        {
            DisposeTunnels();
            if (_setup.IsBeginnerQuest || _plan == null)
            {
                return;
            }

            PlanetSize size = _setup.IsLobbyPlanet ? PlanetSize.Planet : BossDraw.SizeFor(_setup.BossStage);
            int maxTunnels = TunnelInteriorPlanner.MaxTunnelsForPlanetSize(size);
            if (maxTunnels <= 0)
            {
                return;
            }

            _tunnelTerrainMaterial = terrainMaterial;
            _tunnelToonShader = toonShader;

            TunnelConfig baseCfg = TunnelConfig.ForPlanet(config);
            var cfg = new TunnelConfig(
                math.min(baseCfg.MaxTunnelCount, maxTunnels),
                baseCfg.MinArcLengthM,
                baseCfg.MaxArcLengthM,
                baseCfg.MinClearanceM,
                baseCfg.MinPortalSpacingM,
                baseCfg.SampleStepM,
                baseCfg.TargetDepthM);

            float radius = config.Radius;
            float3 landingDir = _plan.LandingDirection;

            bool IsClearSurfacePortal(float3 dir, bool requirePreferredTerrain)
            {
                if (isLand != null && !isLand(dir)) return false;
                if (_surface != null && !_surface.IsOffWalls(dir)) return false;
                if (math.acos(math.clamp(math.dot(dir, landingDir), -1f, 1f)) * radius < 30f) return false;
                if (_layout != null)
                {
                    for (int s = 0; s < _layout.Settlements.Count; s++)
                    {
                        RunSettlement st = _layout.Settlements[s];
                        float estRadiusM = st.Kind switch
                        {
                            SettlementKind.CityState => 52f,
                            SettlementKind.City => 44f,
                            SettlementKind.Town => 34f,
                            _ => 26f,
                        };
                        if (math.acos(math.clamp(math.dot(dir, st.Center), -1f, 1f)) * radius < estRadiusM + 14f)
                        {
                            return false;
                        }
                    }
                }

                if (_landmarks != null)
                {
                    for (int l = 0; l < _landmarks.Landmarks.Count; l++)
                    {
                        RunLandmark lm = _landmarks.Landmarks[l];
                        if (math.acos(math.clamp(math.dot(dir, lm.Direction), -1f, 1f)) * radius < lm.FootprintRadiusM + 10f)
                        {
                            return false;
                        }
                    }
                }

                if (requirePreferredTerrain && _terrainAt != null)
                {
                    return TunnelInteriorPlanner.IsPreferredTunnelTerrain(_terrainAt(dir).Id);
                }

                return true;
            }

            // Prefer mountain/canyon landforms first; if a planet has none, fall back to general clear dry land.
            _tunnelNetwork = TunnelConnectivityPlanner.Plan(config, _setup.Seed, cfg, d => IsClearSurfacePortal(d, true));
            if (_tunnelNetwork.Tunnels.Count == 0)
            {
                _tunnelNetwork = TunnelConnectivityPlanner.Plan(config, _setup.Seed, cfg, d => IsClearSurfacePortal(d, false));
            }

            for (int i = 0; i < _tunnelNetwork.Tunnels.Count; i++)
            {
                TunnelPlan plan = _tunnelNetwork.Tunnels[i];
                TunnelInteriorSpec spec = TunnelInteriorPlanner.BuildInterior(plan, _setup.Seed);
                RoomDungeonGeometry geom = RoomDungeonGeometry.Build(spec.Corridor, radius, plan.EntryPortal.UnitDirection);
                var inst = new TunnelInstance
                {
                    Plan = plan,
                    Spec = spec,
                    Geometry = geom,
                    Walls = geom.BuildWalls(config),
                };

                if (toonShader != null)
                {
                    inst.SurfacePortalARoot = BuildTunnelPortalArch(
                        $"Tunnel_{plan.TunnelId}_PortalA", plan.EntryPortal, config, toonShader, inst.Owned);
                    inst.SurfacePortalBRoot = BuildTunnelPortalArch(
                        $"Tunnel_{plan.TunnelId}_PortalB", plan.ExitPortal, config, toonShader, inst.Owned);
                }

                _tunnels.Add(inst);
            }
        }

        private GameObject BuildTunnelPortalArch(string name, in TunnelPortal portal, in PlanetConfig config,
            Shader toonShader, List<UnityEngine.Object> owned)
        {
            float alt = _surface != null ? _surface.GroundAltitude(portal.UnitDirection) : 0f;
            float3 world = config.ToWorld(portal.UnitDirection, alt);
            var root = new GameObject(name);
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)portal.InwardTangent, (Vector3)portal.UnitDirection));

            Material stoneMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.38f, 0.36f, 0.34f), 0f);
            Material darkMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.05f, 0.05f, 0.07f), 0f);
            Material glowMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.32f, 0.78f, 0.92f), 0f);
            owned.Add(stoneMat);
            owned.Add(darkMat);
            owned.Add(glowMat);

            // Left/Right stone jambs + lintel + dark cave opening + glowing threshold pad.
            GameObject left = GameObject.CreatePrimitive(PrimitiveType.Cube);
            left.transform.SetParent(root.transform, false);
            left.transform.localPosition = new Vector3(-2.1f, 2.0f, 0f);
            left.transform.localScale = new Vector3(1.1f, 4.0f, 1.6f);
            left.GetComponent<Renderer>().sharedMaterial = stoneMat;

            GameObject right = GameObject.CreatePrimitive(PrimitiveType.Cube);
            right.transform.SetParent(root.transform, false);
            right.transform.localPosition = new Vector3(2.1f, 2.0f, 0f);
            right.transform.localScale = new Vector3(1.1f, 4.0f, 1.6f);
            right.GetComponent<Renderer>().sharedMaterial = stoneMat;

            GameObject top = GameObject.CreatePrimitive(PrimitiveType.Cube);
            top.transform.SetParent(root.transform, false);
            top.transform.localPosition = new Vector3(0f, 4.1f, 0f);
            top.transform.localScale = new Vector3(5.3f, 1.1f, 1.8f);
            top.GetComponent<Renderer>().sharedMaterial = stoneMat;

            GameObject mouth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(mouth.GetComponent<Collider>());
            mouth.transform.SetParent(root.transform, false);
            mouth.transform.localPosition = new Vector3(0f, 1.8f, 0.35f);
            mouth.transform.localScale = new Vector3(3.1f, 3.6f, 0.4f);
            mouth.GetComponent<Renderer>().sharedMaterial = darkMat;

            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pad.GetComponent<Collider>());
            pad.transform.SetParent(root.transform, false);
            pad.transform.localPosition = new Vector3(0f, 0.05f, -1.2f);
            pad.transform.localScale = new Vector3(2.4f, 0.04f, 2.4f);
            pad.GetComponent<Renderer>().sharedMaterial = glowMat;

            return root;
        }

        private void StepTunnel()
        {
            if (!_tunnelTransitPending || _rig == null || _rig.Character == null)
            {
                return;
            }

            // Release kinematic hold once the destination terrain collider is ready beneath the character.
            float3 up = _tunnelTransitDir;
            Vector3 probe = (Vector3)_rig.Config.ToWorld(up, (_surface != null ? _surface.GroundAltitude(up) : 0f) + 2f);
            if (Physics.Raycast(probe, -(Vector3)up, 8f))
            {
                _tunnelTransitPending = false;
                _rig.Character.GetComponent<Rigidbody>().isKinematic = false;
                _rig.Character.enabled = true;
            }
        }

        private bool TryTunnelInteract()
        {
            if (TrialInside || SingularityDomeInside || StrongholdInside || _tunnels.Count == 0 || _rig == null || _rig.Character == null)
            {
                return false;
            }

            float3 playerDir = _rig.Config.ToDirection(PlayerPosition());
            float radius = _rig.Config.Radius;

            if (TunnelInside)
            {
                // Inside tunnel: check proximity to Portal A (EntryRoomIndex) or Portal B (ExitRoomIndex) pads.
                float3 padA = _activeTunnel.Geometry.RoomCenter(_activeTunnel.Spec.EntryRoomIndex);
                float3 padB = _activeTunnel.Geometry.RoomCenter(_activeTunnel.Spec.ExitRoomIndex);
                float distA = math.acos(math.clamp(math.dot(playerDir, padA), -1f, 1f)) * radius;
                float distB = math.acos(math.clamp(math.dot(playerDir, padB), -1f, 1f)) * radius;

                if (distA <= TunnelInteractRadiusM)
                {
                    ExitTunnel(throughExitPortal: false);
                    return true;
                }

                if (distB <= TunnelInteractRadiusM)
                {
                    ExitTunnel(throughExitPortal: true);
                    return true;
                }

                return false;
            }

            // On surface: check proximity to any tunnel's Portal A or Portal B.
            for (int i = 0; i < _tunnels.Count; i++)
            {
                TunnelInstance t = _tunnels[i];
                float distA = TunnelConnectivityPlanner.ComputeSurfaceArcMeters(playerDir, t.Plan.EntryPortal.UnitDirection, radius);
                float distB = TunnelConnectivityPlanner.ComputeSurfaceArcMeters(playerDir, t.Plan.ExitPortal.UnitDirection, radius);
                if (distA <= TunnelInteractRadiusM || distB <= TunnelInteractRadiusM)
                {
                    if ((_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle ||
                        HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
                    {
                        Toast("戰鬥中無法進入隧道。");
                        return true;
                    }

                    bool fromB = distB < distA;
                    EnterTunnel(t, fromB);
                    return true;
                }
            }

            return false;
        }

        private void EnterTunnel(TunnelInstance tunnel, bool enteredFromExitPortal)
        {
            if (tunnel.InteriorRoot == null)
            {
                tunnel.InteriorRoot = new GameObject($"InteriorTunnel_{tunnel.Plan.TunnelId}");
                if (_tunnelTerrainMaterial != null)
                {
                    tunnel.InteriorTerrain = tunnel.InteriorRoot.AddComponent<PlanetTerrain>();
                    var flat = new PlanetHeight(_setup.Seed ^ (ulong)(tunnel.Plan.TunnelId + 97), 0f, 1f, 1);
                    tunnel.InteriorTerrain.Configure(_rig.Config, flat, _rig.Character.transform, _tunnelTerrainMaterial,
                        default, 0f, tunnel.Walls.View, tunnel.Walls.HeightM);
                }

                BuildTunnelInteriorMarkers(tunnel);
                if (_rig.Camera != null && _rig.Sun != null)
                {
                    tunnel.Mood = tunnel.InteriorRoot.AddComponent<DungeonAtmosphere>();
                    tunnel.Mood.Configure(_rig.Camera, _rig.Sun, _rig.Character.transform, DungeonMood.For("cave"));
                }
            }

            SetSurfaceShownForTunnel(false);
            tunnel.InteriorRoot.SetActive(true);
            if (_worldObjects != null)
            {
                _worldObjects.InsideDungeon = true;
            }

            if (_objectPhysics != null)
            {
                _objectPhysics.SpawnParent = tunnel.InteriorRoot.transform;
            }

            _surface.Interior = tunnel.Walls;
            _activeTunnel = tunnel;
            tunnel.Mood?.SetInside(true);
            SyncSilentCanopyState(immediate: false);

            // Suspend surface wild creatures while inside the tunnel.
            _tunnelSuspendedWild.Clear();
            foreach (EncounterUnit u in _encounter.Units)
            {
                if (u.Side == EncounterSide.Wild && !u.IsTrainerOwned && u.Fielded && !tunnel.InteriorUnits.Contains(u.Id))
                {
                    _encounter.Remove(u.Id);
                    _tunnelSuspendedWild.Add(u.Id);
                }
            }

            if (!tunnel.Spawned)
            {
                SpawnTunnelInteriorContent(tunnel);
            }
            else
            {
                for (int i = 0; i < tunnel.ParkedUnits.Count; i++)
                {
                    _encounter.Restore(tunnel.ParkedUnits[i]);
                }

                tunnel.ParkedUnits.Clear();
            }

            int arrivalRoom = enteredFromExitPortal ? tunnel.Spec.ExitRoomIndex : tunnel.Spec.EntryRoomIndex;
            float3 arrivalDir = tunnel.Geometry.RoomCenter(arrivalRoom);
            TeleportPlayerAndPartyForTunnel(arrivalDir);
            Toast($"進入地下隧道 #{tunnel.Plan.TunnelId + 1}（另一端洞口可通往山體對側）");
        }

        private void ExitTunnel(bool throughExitPortal)
        {
            TunnelInstance tunnel = _activeTunnel;
            if (tunnel == null)
            {
                return;
            }

            tunnel.ParkedUnits.Clear();
            for (int i = 0; i < tunnel.InteriorUnits.Count; i++)
            {
                int id = tunnel.InteriorUnits[i];
                if (_encounter.Units[id].Fielded)
                {
                    _encounter.Remove(id);
                    tunnel.ParkedUnits.Add(id);
                }
            }

            for (int i = 0; i < _tunnelSuspendedWild.Count; i++)
            {
                int id = _tunnelSuspendedWild[i];
                if (_wild.TryGetValue(id, out WildInfo wi) && !wi.Gone && !_encounter.Units[id].Fielded)
                {
                    _encounter.Restore(id);
                }
            }

            _tunnelSuspendedWild.Clear();
            _surface.Interior = null;
            _activeTunnel = null;
            if (_worldObjects != null)
            {
                _worldObjects.InsideDungeon = false;
            }

            if (_objectPhysics != null)
            {
                _objectPhysics.SpawnParent = null;
            }

            tunnel.Mood?.SetInside(false);
            if (tunnel.InteriorRoot != null)
            {
                tunnel.InteriorRoot.SetActive(false);
            }

            SetSurfaceShownForTunnel(true);
            SyncSilentCanopyState(immediate: false);

            TunnelPortal exitPortal = throughExitPortal ? tunnel.Plan.ExitPortal : tunnel.Plan.EntryPortal;
            float3 surfaceExitDir = TunnelInteriorPlanner.ComputeSurfaceExitDirection(
                exitPortal, _rig.Config.Radius, TunnelInteriorPlanner.SurfaceExitOffsetM);
            TeleportPlayerAndPartyForTunnel(surfaceExitDir);
            Toast(throughExitPortal ? "已從隧道出口 B 離開至地表" : "已從隧道出口 A 離開至地表");
        }

        private void BuildTunnelInteriorMarkers(TunnelInstance tunnel)
        {
            if (_tunnelToonShader == null)
            {
                return;
            }

            Material padMat = PlanetLook.CreatureMaterial(_tunnelToonShader, new Color(0.32f, 0.86f, 0.96f), 0f);
            Material oreMat = PlanetLook.CreatureMaterial(_tunnelToonShader, new Color(0.84f, 0.68f, 0.28f), 0f);
            tunnel.Owned.Add(padMat);
            tunnel.Owned.Add(oreMat);

            PlaceInteriorPad(tunnel.InteriorRoot.transform, "ExitPad_A",
                tunnel.Geometry.RoomCenter(tunnel.Spec.EntryRoomIndex), padMat);
            PlaceInteriorPad(tunnel.InteriorRoot.transform, "ExitPad_B",
                tunnel.Geometry.RoomCenter(tunnel.Spec.ExitRoomIndex), padMat);

            for (int o = 0; o < tunnel.Spec.OreLocalOffsets.Count; o++)
            {
                float3 oreDir = tunnel.Geometry.LocalToDirection(tunnel.Spec.OreLocalOffsets[o]);
                float3 world = _rig.Config.ToWorld(oreDir, 0f);
                GameObject ore = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ore.name = $"TunnelOreVein_{o}";
                ore.transform.SetParent(tunnel.InteriorRoot.transform, false);
                ore.transform.SetPositionAndRotation(
                    new Vector3(world.x, world.y, world.z) + (Vector3)oreDir * 0.6f,
                    Quaternion.LookRotation((Vector3)PlanetFrame.FromUp(oreDir).North, (Vector3)oreDir));
                ore.transform.localScale = new Vector3(1.3f, 1.2f, 1.3f);
                ore.GetComponent<Renderer>().sharedMaterial = oreMat;
            }
        }

        private void PlaceInteriorPad(Transform parent, string name, float3 dir, Material mat)
        {
            float3 world = _rig.Config.ToWorld(dir, 0.05f);
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pad.GetComponent<Collider>());
            pad.name = name;
            pad.transform.SetParent(parent, false);
            pad.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)PlanetFrame.FromUp(dir).North, (Vector3)dir));
            pad.transform.localScale = new Vector3(2.8f, 0.05f, 2.8f);
            pad.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private void SpawnTunnelInteriorContent(TunnelInstance tunnel)
        {
            tunnel.Spawned = true;
            if (_wildPool == null || _wildPool.Count == 0 || tunnel.Spec.WildLocalOffsets.Count == 0)
            {
                return;
            }

            int level = _progression.WildLevel(D0Difficulty, 1, SpawnRole.Normal);
            CreatureDef chosen = _wildPool[0];
            for (int i = 0; i < _wildPool.Count; i++)
            {
                if (_wildPool[i].Stage == CreatureStage.Juvenile)
                {
                    chosen = _wildPool[i];
                    break;
                }
            }

            for (int w = 0; w < tunnel.Spec.WildLocalOffsets.Count; w++)
            {
                float3 dir = tunnel.Geometry.LocalToDirection(tunnel.Spec.WildLocalOffsets[w]);
                float3 pos = _rig.Config.ToWorld(dir, 0f);
                ulong key = WildIndividual.KeyFor(_setup.Seed ^ (ulong)(tunnel.Plan.TunnelId + 300), (ulong)w);
                WildIndividual ind = WildIndividual.Draw(chosen, "cave", key);
                EncounterUnit u = _encounter.AddWild(chosen, null, pos, level, ind);
                tunnel.InteriorUnits.Add(u.Id);
                _wild[u.Id] = new WildInfo
                {
                    Spawn = -1,
                    TreasureRegion = 0,
                    Level = level,
                };
                CreateView(u, SpawnRole.Normal);
            }
        }

        private void TeleportPlayerAndPartyForTunnel(float3 dir)
        {
            if (_interactTarget >= 0)
            {
                CloseInteract();
            }

            // Clear cross-zone target locks on portal transition.
            _lockedTarget = -1;
            _lockedObjectId = -1;

            float groundAlt = _surface != null ? _surface.GroundAltitude(dir) : 0f;
            Vector3 at = _rig.Config.ToWorld(dir, groundAlt + 0.3f);
            _rig.Character.Teleport(at);
            _rig.Character.enabled = false;
            _rig.Character.GetComponent<Rigidbody>().isKinematic = true;
            _tunnelTransitDir = dir;
            _tunnelTransitPending = true;

            // REQ: settlement-structures.md#隧道 — fielded main & follower creatures move with the player
            // into/out of the tunnel (BesidePlayer), preserving HP, cooldowns and ailments.
            float3 player = new float3(at.x, at.y, at.z);
            int slot = 0;
            foreach (int id in _partyUnits)
            {
                if (_encounter.Units[id].Fielded)
                {
                    _encounter.Unfield(id);
                    _encounter.Field(id, BesidePlayer(player, slot++), false, _nowMs);
                }
            }
        }

        private void SetSurfaceShownForTunnel(bool shown)
        {
            if (!shown)
            {
                _tunnelHiddenRoots.Clear();
                _tunnelDisabledBehaviours.Clear();
                HideForTunnel(_rig.Terrain != null ? _rig.Terrain.gameObject : null);
                foreach (Transform child in transform)
                {
                    HideForTunnel(child.gameObject);
                }

                WaterSurface water = GetComponent<WaterSurface>();
                if (water != null)
                {
                    HideForTunnel(water.Root);
                }

                DisableForTunnel(GetComponent<GrassField>());
                DisableForTunnel(GetComponent<ScatterField>());
                DisableForTunnel(GetComponent<FarScenery>());
                return;
            }

            for (int i = 0; i < _tunnelHiddenRoots.Count; i++)
            {
                if (_tunnelHiddenRoots[i] != null) _tunnelHiddenRoots[i].SetActive(true);
            }

            for (int i = 0; i < _tunnelDisabledBehaviours.Count; i++)
            {
                if (_tunnelDisabledBehaviours[i] != null) _tunnelDisabledBehaviours[i].enabled = true;
            }

            _tunnelHiddenRoots.Clear();
            _tunnelDisabledBehaviours.Clear();
        }

        private void HideForTunnel(GameObject go)
        {
            if (go != null && go.activeSelf)
            {
                go.SetActive(false);
                _tunnelHiddenRoots.Add(go);
            }
        }

        private void DisableForTunnel(Behaviour b)
        {
            if (b != null && b.enabled)
            {
                b.enabled = false;
                _tunnelDisabledBehaviours.Add(b);
            }
        }

        private void DisposeTunnels()
        {
            for (int i = 0; i < _tunnels.Count; i++)
            {
                TunnelInstance t = _tunnels[i];
                if (t.SurfacePortalARoot != null) Destroy(t.SurfacePortalARoot);
                if (t.SurfacePortalBRoot != null) Destroy(t.SurfacePortalBRoot);
                if (t.InteriorRoot != null)
                {
                    // Immediate so its OnDestroy completes any mesh jobs reading t.Walls before freeing buffers.
                    DestroyImmediate(t.InteriorRoot);
                }
                t.Walls?.Dispose();
                t.Walls = null;
                for (int o = 0; o < t.Owned.Count; o++)
                {
                    if (t.Owned[o] != null) Destroy(t.Owned[o]);
                }
            }

            _tunnels.Clear();
            _activeTunnel = null;
            _tunnelTransitPending = false;
            _tunnelHiddenRoots.Clear();
            _tunnelDisabledBehaviours.Clear();
            _tunnelSuspendedWild.Clear();
        }
    }
}
