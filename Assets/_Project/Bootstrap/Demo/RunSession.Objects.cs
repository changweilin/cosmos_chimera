using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        // REQ: combat.md#實體碰撞 (D0-W2). Writes the transform as well as the body: PlayerPosition reads the transform, and
        // a second catch-up tick in the same frame must see the pushed position or it would push again.
        // Generation-side and presentation-side effects of a destruction; drops lie on the ground until the pickup rule
        // (Q-M6) exists.
        private void ApplyObjectEvents()
        {
            int freezeMs = _envMaterials != null ? _envMaterials.FreezeMs : 4000;
            IReadOnlyList<ObjectEvent> objectEvents = _encounter.ObjectEvents;
            for (int oe = 0; oe < objectEvents.Count; oe++)
            {
                ObjectEvent ev = objectEvents[oe];
                // The replenishable tutorial patch belongs to the observation hill, not streamed scenery.
                if (ev.ObjectId == TutorialGrassId)
                    continue;
                if (ev.Reactions != ObjectReaction.None && _objectReactionView != null &&
                    _worldObjects.TryGet(ev.ObjectId, out DestructibleCandidate candidate))
                {
                    _objectReactionView.Emit(ev.ObjectId, ev.Reactions, candidate.Center, candidate.HitRadiusM,
                        _rig.Config, freezeMs, _nowMs);
                }

                FireAftermath(ev);
                // V26: Burst matching leaves/embers on wind-gust hits or destruction of foliage.
                if (_weatherView != null && _worldObjects.TryGet(ev.ObjectId, out DestructibleCandidate vegCand) &&
                    (ev.Kind == ObjectEventKind.Destroyed || (ev.Reactions & ObjectReaction.Gust) != 0) &&
                    (vegCand.Composition.Dominant.Id == "wood" || vegCand.Composition.Dominant.Id == "plant"))
                {
                    bool burnt = ev.Kind == ObjectEventKind.Destroyed && ev.Cause == DestroyCause.Burnt;
                    _weatherView.EmitTreeBurst(vegCand.Center, _rig.Config.ToDirection(vegCand.Center), burnt, _planetSeason ?? Season.Summer);
                }
                if (ev.Kind != ObjectEventKind.Destroyed)
                {
                    ShoveObject(ev);
                    continue;
                }

                _worldObjects.OnDestroyed(ev.ObjectId);
                if (ev.Harvested && WorldObjects.IsCrop(ev.ObjectId)) HarvestCropKnockdown(ev);
                else if (ev.Harvested) HarvestKnockdown(ev);
                ShatterObject(ev);
                if (WorldObjects.IsTreasure(ev.ObjectId))
            {
                int region = (int)(ev.ObjectId - WorldObjects.TreasureIdBase);
                _dungeonView?.RemoveMarker(region);
                int rolls = 1 + _plan.Regions[region].Tier;
                for (int i = 0; i < rolls; i++)
                {
                    if (_drops.TryRoll(SpawnRole.Elite, _plan.Elements.Elements, _plan.Elements.Percents, ref _materialRng, out MaterialStack drop))
                    {
                        _outcome.Materials.Add(drop);
                        Toast(_copy.Ui("ui.hud.material_drop").Replace("{material}", _copy.Material(drop.Key)));
                    }
                }
            }
            else if (WorldObjects.IsCrop(ev.ObjectId))
                {
                    _cropView?.Remove((int)(ev.ObjectId - WorldObjects.CropIdBase));
                }
                else if (WorldObjects.IsWall(ev.ObjectId))
                {
                    // ShatterObject already threw the debris and dropped the collider; fold the drawn stretch away.
                    _settlementView?.RemoveWall((int)(ev.ObjectId - WorldObjects.WallIdBase));
                }
                else if (WorldObjects.IsDungeonProp(ev.ObjectId))
                {
                    NotifyDungeonPropDestroyed(ev.ObjectId);
                    // REQ: P3-07, Q-W3 — breaking a RoomDungeon treasure chest rolls tiered elite loot drops.
                    if (_trial != null && _trial.TreasurePropIds.Remove(ev.ObjectId))
                    {
                        int rolls = 1 + _trial.Tier;
                        for (int i = 0; i < rolls; i++)
                        {
                            if (_drops.TryRoll(SpawnRole.Elite, _plan.Elements.Elements, _plan.Elements.Percents, ref _materialRng, out MaterialStack drop))
                            {
                                _outcome.Materials.Add(drop);
                                Toast(_copy.Ui("ui.hud.material_drop").Replace("{material}", _copy.Material(drop.Key)));
                            }
                        }
                    }
                }
                else if (WorldObjects.IsSettlementProp(ev.ObjectId))
                {
                    // ShatterObject already replaced the drawn prop with debris; nothing else stands on it.
                }
                else if (ev.ObjectId >= WorldObjects.FieldIdBase)
                {
                    var root = _fieldView?.Root((int)(ev.ObjectId - WorldObjects.FieldIdBase));
                    if (root) root.SetActive(false);
                }
                else if (WorldObjects.IsBuilding(ev.ObjectId))
                {
                    _settlementView?.RemoveBuilding((int)(ev.ObjectId - WorldObjects.BuildingIdBase));
                }
                else
                {
                    _scatterField?.Remove(ev.ObjectId);
                }
            }
        }

        // REQ: destructibles.md#物理 — a hit shoves the object (first hit wakes it into a rigidbody); presentation only.
        private void ShoveObject(in ObjectEvent ev)
        {
            if (_objectPhysics == null || !_worldObjects.CanBeShoved(ev.ObjectId) ||
                !_worldObjects.TryGet(ev.ObjectId, out DestructibleCandidate c) ||
                !TryCasterPosition(ev.SourceId, out float3 source))
            {
                return;
            }

            float massKg = ObjectMassKg(c);
            float3 impulse = ImpulseFor(ev, c, source, massKg);
            if (math.lengthsq(impulse) == 0f)
            {
                return;
            }

            GameObject root = ObjectRoot(ev.ObjectId);
            if (root != null)
            {
                _objectPhysics.Wake(ev.ObjectId, root, math.max(massKg, 1f), impulse, c.Center);
            }
        }

        // REQ: destructibles.md#破壞與掉落 — the object is replaced by debris where it stands now (a woken one may have
        // rolled away from its generated spot). The drawn scatter root is ours after ObjectRoot detaches it.
        private void ShatterObject(in ObjectEvent ev)
        {
            if (_objectPhysics == null || !_worldObjects.TryGet(ev.ObjectId, out DestructibleCandidate c))
            {
                return;
            }

            float massKg = ObjectMassKg(c);
            float3 impulse = TryCasterPosition(ev.SourceId, out float3 source) ? ImpulseFor(ev, c, source, massKg) : float3.zero;
            GameObject woken = _objectPhysics.WokenRoot(ev.ObjectId);
            GameObject root = ObjectRoot(ev.ObjectId);
            float3 center = woken != null ? (float3)woken.GetComponent<Rigidbody>().worldCenterOfMass : c.Center;
            _objectPhysics.Shatter(ev.ObjectId, root, center, c.HitRadiusM, massKg, impulse, ev.Drop);
            if (root != null && !WorldObjects.IsBuilding(ev.ObjectId))
            {
                Destroy(root);
            }
        }

        private float ObjectMassKg(in DestructibleCandidate c)
        {
            float massKg = ObjectImpulse.MassKg(c.Composition, c.VolumeL);
            int index = _objectTable?.IndexOf(c.Id) ?? -1;
            return index >= 0 ? massKg * _objectTable.MassMultiplier(index) : massKg;
        }

        private float3 ImpulseFor(in ObjectEvent ev, in DestructibleCandidate c, float3 source, float massKg)
        {
            int gust = (ev.Reactions & ObjectReaction.Gust) != 0 ? _envMaterials.GustImpulsePercent : 100;
            return ObjectImpulse.Compute(_rig.Config, source, c.Center, ev.Power, gust, massKg, _objectPhysics.Tuning);
        }

        // REQ: docs/design/destructibles.md#地上的素材 (Q-M6) — 1 m auto-pickup into run materials.
        private void CollectGroundPickups(float3 playerPosition)
        {
            if (_objectPhysics == null)
            {
                return;
            }

            _pickupBuffer.Clear();
            if (_objectPhysics.CollectPickups(playerPosition, _pickupBuffer) == 0)
            {
                return;
            }

            for (int i = 0; i < _pickupBuffer.Count; i++)
            {
                GroundDrop drop = _pickupBuffer[i];
                int tier = drop.Kind == GroundDropKind.Gem ? 3 : 1;
                _outcome.Materials.Add(new MaterialStack(new MaterialKey(drop.Element, tier), math.max(1, _utilityModifiers.PickupMultiplier)));
            }
        }

        // REQ: everyday-objects.md#擺設點 (Q-A17) — Floor props block creatures and can be hit like the dungeon's
        // wall-foot props; WallLean tools are registered too, so ids stay RunProps indices, but never hit or block.
        private void AttachSettlementProps(System.Func<float3, float> groundAltitude)
        {
            var bodies = new List<WorldObjects.PropBody>(_placedProps.Count);
            var settlementOf = new List<int>(_placedProps.Count);
            var solid = new List<bool>(_placedProps.Count);
            foreach (SettlementProps.Placed p in _placedProps)
            {
                bodies.Add(new WorldObjects.PropBody(p.Prop.Direction, groundAltitude(p.Prop.Direction), p.Prop.RadiusM,
                    p.HeightM, p.Substance, p.VolumeL, false, p.NameKey));
                settlementOf.Add(p.Prop.Settlement);
                solid.Add(RunProps.Blocks(p.Prop.Stance));
            }

            _worldObjects.AttachSettlementProps(bodies, settlementOf, solid);
        }

        // The drawn root of an object: its woken body, its building, or its scatter item (detached from streaming, since
        // the caller is about to turn it into a rigidbody or debris). Null when nothing is drawn there.
        private GameObject ObjectRoot(long id)
        {
            GameObject woken = _objectPhysics.WokenRoot(id);
            if (woken != null)
            {
                return woken;
            }

            if (WorldObjects.IsCrop(id)) return _cropView?.Root((int)(id - WorldObjects.CropIdBase));
            if (WorldObjects.IsWall(id))
            {
                int wall = (int)(id - WorldObjects.WallIdBase);
                return _settlementView != null && wall < _settlementView.WallSegments.Count ? _settlementView.WallSegments[wall] : null;
            }

            if (WorldObjects.IsSettlementProp(id)) return _propView?.Root((int)(id - WorldObjects.SettlementPropIdBase));
            if (WorldObjects.IsDungeonProp(id)) return TrialPropRoot(id);
            if (id >= WorldObjects.FieldIdBase) return _fieldView?.Root((int)(id - WorldObjects.FieldIdBase));
            if (WorldObjects.IsTreasure(id))
            {
                return _dungeonView?.MarkerFor((int)(id - WorldObjects.TreasureIdBase));
            }

            if (WorldObjects.IsBuilding(id))
            {
                GameObject b = _settlementView != null ? _settlementView.Buildings[(int)(id - WorldObjects.BuildingIdBase)] : null;
                return b != null && b.activeSelf ? b : null;
            }

            return _scatterField != null ? _scatterField.Detach(id) : null;
        }
    }
}
