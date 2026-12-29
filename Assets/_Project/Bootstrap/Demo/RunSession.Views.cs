using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private readonly List<CombatFeedback.WindupTelegraphSnapshot> _windupTelegraphBuffer =
            new List<CombatFeedback.WindupTelegraphSnapshot>(8);

        private void CreateView(EncounterUnit u, SpawnRole role)
        {
            // REQ: art-asset-pipeline.md#佔位模型 — the factory is the model-replacement seam; D0 uses placeholders.
            ICreatureView view = _viewFactory.Create(
                new CreatureViewRequest(u.Def, u.Side == EncounterSide.Player, role, u.BodyRadiusM, LookOf(u)));
            _views[u.Id] = view;
            _viewDefs[u.Id] = u.Def;
            _viewRoles[u.Id] = role;
            EnsureViewCacheCapacity(u.Id);
            _viewSynced[u.Id] = false;
            AttachUnitGearAndShield(u, view.Root);
            // Combat can attach the camera before the first render-frame pose update.
            view.Root.position = u.Position;
            view.Root.gameObject.SetActive(u.Fielded);
        }

        // REQ: planet-world.md#自然生物 — wild units show their drawn look, party creatures the look kept from capture.
        private IndividualLook LookOf(EncounterUnit u)
        {
            if (u.Individual != null)
            {
                return u.Individual.Look;
            }

            if (_setup.Owned != null && _unitSaveIds.TryGetValue(u.Id, out int saveId))
            {
                foreach (OwnedCreature o in _setup.Owned)
                {
                    if (o.InstanceId == saveId && o.Look.HasValue)
                    {
                        return o.Look.Value;
                    }
                }
            }

            return IndividualLook.Neutral;
        }

        // REQ: gear-looks.md#範圍, #宙獸格擋護盾 — party creatures carry their equipped weapons/shields in virtual big
        // hands, hang their charm in front, and show their armour-derived pattern on the block shield VFX.
        private void AttachUnitGearAndShield(EncounterUnit u, Transform root)
        {
            GearLookSpec upper = null;
            GearLookSpec lower = null;
            if (_unitSaveIds.TryGetValue(u.Id, out int saveId) && _setup.Equipment != null && _craftCatalog != null)
            {
                List<PaperdollGear> worn = CreatureGearAttachments.CollectFor(saveId, _setup.Equipment, _craftCatalog);
                if (worn.Count > 0)
                {
                    var gearRoot = new GameObject("CreatureGear").transform;
                    gearRoot.SetParent(root, false);
                    Bounds body = CreatureGearAttachments.ComputeBounds(root.gameObject);
                    for (int i = 0; i < worn.Count; i++)
                    {
                        PaperdollGear g = worn[i];
                        if (g.Slot == Crafting.EquipmentSlots.Upper) upper = g.Spec;
                        else if (g.Slot == Crafting.EquipmentSlots.Lower) lower = g.Spec;
                        else CreatureGearAttachments.AttachCreatureGear(root, gearRoot, g, _gearMaterial, _handMaterial, body, _gearMeshes);
                    }
                }
            }

            if (_gearMaterial != null)
            {
                BlockShieldSpec shieldSpec = GearLooks.BlockShieldFor(upper, lower, PlaceholderCreatureViewFactory.ColorOf(u.Def));
                _blockShields[u.Id] = CreatureGearAttachments.AttachBlockShield(root, shieldSpec, _gearMaterial, u.BodyRadiusM, _gearMeshes);
            }
        }

        private void SyncViews()
        {
            _windupTelegraphBuffer.Clear();
            IReadOnlyList<EncounterUnit> units = _encounter.Units;
            for (int ui = 0; ui < units.Count; ui++)
            {
                EncounterUnit u = units[ui];
                if (!_views.TryGetValue(u.Id, out ICreatureView view))
                {
                    continue;
                }

                if (_viewDefs.TryGetValue(u.Id, out CreatureDef shownDef) && shownDef != u.Def)
                {
                    view.Dispose();
                    CreateView(u, _viewRoles[u.Id]);
                    view = _views[u.Id];
                }

                Transform t = view.Root;
                bool wildGone = _wild.TryGetValue(u.Id, out WildInfo wi) && wi.Gone;
                bool visible = (u.Fielded || (_wild.ContainsKey(u.Id) && !wildGone)) && !wildGone && !u.IsHidden &&
                    !IsHiddenByTrial(u);

                _objectPhysics?.SyncPusher(u.Id, visible && !u.Combatant.IsFainted, u.Position, u.CollisionRadiusM);
                if (IsFleeing(u.Id))
                {
                    continue;
                }

                if (t.gameObject.activeSelf != visible)
                {
                    t.gameObject.SetActive(visible);
                    if (u.Id < _viewSynced.Length) _viewSynced[u.Id] = false;
                }

                if (!visible)
                {
                    continue;
                }

                EnsureViewCacheCapacity(u.Id);
                float3 up = _rig.Config.ToDirection(u.Position);
                if (HoldForHitstop(u, t))
                {
                    continue;
                }

                float3 viewPos = u.Position;
                bool overloaded = u.Combatant.IsOverloaded && u.Def == u.BaseDef;
                float speedMps = _viewSynced[u.Id] && Time.deltaTime > 1e-5f
                    ? math.distance(_viewLastPos[u.Id], viewPos) / Time.deltaTime
                    : 0f;
                if (!_viewSynced[u.Id] ||
                    math.distancesq(_viewLastPos[u.Id], viewPos) > 1e-10f ||
                    math.distancesq(_viewLastFwd[u.Id], u.Forward) > 1e-10f)
                {
                    t.SetPositionAndRotation(viewPos, quaternion.LookRotationSafe(u.Forward, up));
                    _viewLastPos[u.Id] = viewPos;
                    _viewLastFwd[u.Id] = u.Forward;
                }

                if (!_viewSynced[u.Id] || _viewLastOverload[u.Id] != overloaded)
                {
                    t.localScale = overloaded ? new Vector3(1.15f, 1.15f, 1.15f) : Vector3.one;
                    _viewLastOverload[u.Id] = overloaded;
                }

                _viewSynced[u.Id] = true;
                if (view is IAnimatedCreatureView animView)
                {
                    animView.SyncMotion(speedMps, u.IsBlocking, u.Combatant.IsFainted, Time.deltaTime);
                }

                if (u.Combatant.IsFainted)
                {
                    view.ShowFainted();
                }

                if (_blockShields.TryGetValue(u.Id, out GameObject shield) && shield != null)
                {
                    bool showShield = u.IsBlocking && !u.Combatant.IsFainted;
                    if (shield.activeSelf != showShield)
                    {
                        shield.SetActive(showShield);
                    }
                }

                // REQ: docs/design/combat-feel.md#BOSS-戰加強 (P2-16) — ground telegraph ring during hostile move windup.
                if (u.Side == EncounterSide.Wild && !u.Combatant.IsFainted &&
                    u.WindupSlot != EncounterUnit.NoWindup && u.WindupEndsAtMs > _nowMs)
                {
                    MoveDef windupMove = u.WindupSlot >= 0 && u.WindupSlot < u.Moves.Count ? u.MoveDefAt(u.WindupSlot) : null;
                    float totalMs = math.max(1L, u.WindupEndsAtMs - u.WindupStartedAtMs);
                    float progress = math.clamp(1f - (u.WindupEndsAtMs - _nowMs) / totalMs, 0f, 1f);
                    float radiusM = windupMove != null
                        ? math.clamp(windupMove.BaseRangeMm * 0.0005f, math.max(1.0f, u.BodyRadiusM * 1.2f), 8f)
                        : math.max(1.2f, u.BodyRadiusM * 1.5f);
                    float3 center = u.Position;
                    if (_encounter.TryFieldWarning(u.Id, out float3 anchor, out float fieldRadius))
                    {
                        center = anchor;
                        radiusM = fieldRadius;
                    }
                    float3 warningUp = _rig.Config.ToDirection(center);
                    _windupTelegraphBuffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                        center + warningUp * 0.06f, warningUp, radiusM, progress, u.IsBoss));
                }
            }

            if (_encounter.LabyrinthAmbush is float3 source)
            {
                float3 player = PlayerPosition();
                float3 up = _rig.Config.ToDirection(player);
                float3 delta = source - player;
                float3 bearing = math.normalizesafe(delta - up * math.dot(delta, up));
                // Increasing rings point towards the attacker even behind the camera.
                for (int i = 1; i <= 3; i++)
                {
                    float3 dir = _rig.Config.ToDirection(player + bearing * (i * 1.15f));
                    float3 mark = _rig.Config.ToWorld(dir, _surface.GroundAltitude(dir) + 0.08f);
                    _windupTelegraphBuffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                        mark, dir, 0.25f + 0.15f * i, ((_nowMs + i * 150) % 600) / 600f, true, terrain: true));
                }
            }

            if (_trial?.Spec.Id == "labyrinth" && _trial.Maze)
            {
                RoomDungeonGeometry geometry = _trial.Geometry;
                int room = geometry.RoomAt(_rig.Config.ToDirection(PlayerPosition()));
                if (room >= 0)
                {
                    for (int side = RoomDungeon.North; side <= RoomDungeon.West; side <<= 1)
                    {
                        int next = geometry.Dungeon.Neighbour(room, side);
                        if (next < 0 || next == geometry.Dungeon.BossRoom || room == geometry.Dungeon.BossRoom ||
                            !_trial.VisitedRooms.Contains(next)) continue;
                        float3 dir = math.normalize(geometry.RoomCenter(room) + geometry.RoomCenter(next));
                        float3 mark = _rig.Config.ToWorld(dir, _surface.GroundAltitude(dir) + 0.06f);
                        _windupTelegraphBuffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                            mark, dir, 0.45f, 1f, false, terrain: true, safe: true));
                    }
                }
            }
            if (_encounter.Optics is Encounter.TempleRoom optics)
            {
                for (int i = 0; i < 13; i++)
                {
                    if (!optics.Sample(i, _nowMs, out float3 dir, out float progress)) continue;
                    float3 mark = _rig.Config.ToWorld(dir, _surface.GroundAltitude(dir) + 0.06f);
                    _windupTelegraphBuffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                        mark, dir, optics.Radius, progress, true, terrain: true));
                }
            }
            if (_recoveryAnchor is float3 tether)
            {
                float3 mark = _rig.Config.ToWorld(tether, _surface.GroundAltitude(tether) + 0.06f);
                _windupTelegraphBuffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                    mark, tether, 1f, 1f, false, terrain: true, safe: true));
            }
            if (_spaceStage == SpaceStage.RotatingCabin && (_leaking || _arenaDriftWarning && !_cabinVacuum))
            {
                int cabin = _trial.Geometry.RoomAt(_rig.Config.ToDirection(PlayerPosition()));
                if (cabin >= 0)
                {
                    float3 hole = Encounter.RoomFeatureCenter(_trial.Geometry, cabin);
                    float3 mark = _rig.Config.ToWorld(hole, _surface.GroundAltitude(hole) + 0.06f);
                    _windupTelegraphBuffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                        mark, hole, 1.5f, _leaking ? 1f : 0.5f, true, terrain: true));
                }
            }
            if (_netClient != null && _netHost == null)
            {
                AppendSyncedRemoteDungeonWarnings(_windupTelegraphBuffer);
            }
            else
            {
                if (_encounter.TryDungeonPulse(out float3 ground, out float phase, out bool safe))
                {
                    float3 up = _rig.Config.ToDirection(ground);
                    _windupTelegraphBuffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                        ground + up * 0.06f, up, _encounter.DungeonWarningRadius, phase, true, true, safe));
                    // Inner metal plate / press and outer conductive liquid share one warning clock.
                    if (!safe && _encounter.DungeonWarningRadius == Encounter.DungeonPulseRadius &&
                        _trial?.Spec.Id is "tower" or "laboratory")
                        _windupTelegraphBuffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                            ground + up * 0.08f, up, Encounter.DungeonPulseRadius * 0.5f, phase, false, terrain: true));
                }
                if (_encounter.DungeonRefuge is float3 landing)
                {
                    float3 up = _rig.Config.ToDirection(landing);
                    _windupTelegraphBuffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                        landing + up * 0.06f, up, 0.65f, 1f, false, terrain: true, safe: true));
                }
            }
            _feedback?.SyncWindupTelegraphs(_windupTelegraphBuffer);
            SyncCharacterFollowerView();
        }

        private void EnsureViewCacheCapacity(int unitId)
        {
            if (unitId < _viewSynced.Length)
            {
                return;
            }

            int size = math.max(unitId + 1, math.max(_viewSynced.Length * 2, 16));
            Array.Resize(ref _viewHeld, size);
            Array.Resize(ref _heldViewPos, size);
            Array.Resize(ref _viewSynced, size);
            Array.Resize(ref _viewLastPos, size);
            Array.Resize(ref _viewLastFwd, size);
            Array.Resize(ref _viewLastOverload, size);
        }

        // REQ: combat-feel.md#分層 — hitstop holds only the view (pose + small jitter); u.Position and the tick keep running,
        // so the view snaps to the rule position when the hold ends. Fainted units are never held (ShowFainted must run).
        private bool HoldForHitstop(EncounterUnit u, Transform t)
        {
            EnsureViewCacheCapacity(u.Id);
            if (_hitFeel == null || u.Combatant.IsFainted || !_hitFeel.IsFrozen(u.Id))
            {
                if (_viewHeld[u.Id])
                {
                    _viewHeld[u.Id] = false;
                    _viewSynced[u.Id] = false;
                }

                return false;
            }

            if (!_viewHeld[u.Id])
            {
                _viewHeld[u.Id] = true;
                _heldViewPos[u.Id] = t.position;
                _viewSynced[u.Id] = false;
            }

            t.position = _heldViewPos[u.Id] + _hitFeel.Jitter(u.BodyRadiusM * 0.06f);
            return true;
        }

        private bool IsFleeing(int unitId)
        {
            for (int i = 0; i < _fleeing.Count; i++)
            {
                if (_fleeing[i].UnitId == unitId)
                {
                    return true;
                }
            }

            return false;
        }

        private void StartFleeing(int unitId)
        {
            if (!_views.TryGetValue(unitId, out ICreatureView view))
            {
                return;
            }

            EncounterUnit u = _encounter.Units[unitId];
            float3 pos = u.Position;
            float3 up = _rig.Config.ToDirection(pos);
            float3 away = pos - PlayerPosition();
            away -= up * math.dot(away, up);
            if (math.lengthsq(away) < 1e-6f)
            {
                away = u.Forward - up * math.dot(u.Forward, up);
            }

            if (math.lengthsq(away) < 1e-6f)
            {
                away = math.cross(up, math.abs(up.x) < 0.9f ? new float3(1f, 0f, 0f) : new float3(0f, 1f, 0f));
            }

            float3 dir = math.normalize(away);
            view.Root.gameObject.SetActive(true);
            _fleeing.Add(new FleeingView
            {
                UnitId = unitId,
                Position = pos,
                Direction = dir,
                BodyRadiusM = u.BodyRadiusM,
                RemainingSec = FleeDurationSec,
            });
        }

        private void UpdateFleeingViews(float dt)
        {
            if (_fleeing.Count == 0 || dt <= 0f)
            {
                return;
            }

            for (int i = _fleeing.Count - 1; i >= 0; i--)
            {
                FleeingView f = _fleeing[i];
                f.RemainingSec -= dt;
                if (!_views.TryGetValue(f.UnitId, out ICreatureView view))
                {
                    _fleeing.RemoveAt(i);
                    continue;
                }

                Transform t = view.Root;
                if (f.RemainingSec <= 0f)
                {
                    t.gameObject.SetActive(false);
                    _fleeing.RemoveAt(i);
                    continue;
                }

                float3 up = _rig.Config.ToDirection(f.Position);
                // Re-project the tangent direction onto the sphere as the creature runs across the curved surface.
                float3 dir = f.Direction - up * math.dot(f.Direction, up);
                dir = math.lengthsq(dir) > 1e-6f ? math.normalize(dir) : f.Direction;
                f.Direction = dir;

                float3 stepped = f.Position + dir * (FleeSpeedMps * dt);
                float3 surfaceDir = _rig.Config.ToDirection(stepped);
                float alt = _surface != null ? _surface.GroundAltitude(surfaceDir) : 0f;
                f.Position = _rig.Config.ToWorld(surfaceDir, alt + f.BodyRadiusM);

                t.SetPositionAndRotation(f.Position, quaternion.LookRotationSafe(dir, surfaceDir));
                float scale = f.RemainingSec < FleeFadeSec ? math.saturate(f.RemainingSec / FleeFadeSec) : 1f;
                t.localScale = new Vector3(scale, scale, scale);
            }
        }
    }
}
