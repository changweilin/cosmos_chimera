using System;
using System.Collections.Generic;
using Cosmimera.Crafting;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.Food;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private CraftCatalog _craftCatalog;
        private readonly CraftInventory _craftInventory = new CraftInventory();
        private readonly EquipmentLoadout _runEquipment = new EquipmentLoadout();
        private bool _dualWeaponDegradeOffHand;
        private readonly CraftGathering _craftGathering = new CraftGathering();
        private readonly List<GatheringNode> _gatheringNodes = new List<GatheringNode>();
        private readonly List<CraftStack> _craftYields = new List<CraftStack>();
        private string _craftedVessel;
        private EquipmentModifiers _playerEquipment;
        private int _playerWeaponTypeParam;
        private readonly HarvestPiles _harvestPiles = new HarvestPiles();
        private readonly Dictionary<int, GameObject> _harvestPileViews = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, Mesh> _harvestPileMeshes = new Dictionary<int, Mesh>();
        private readonly List<int> _harvestPicked = new List<int>(4);

        // REQ: crafting.md#武器數值模型 (Q-A42) — Animator WeaponType is the main-hand weapon type + 1 (0 for unarmed or an
        // untyped draft weapon); it picks the weapon-type clips inside the shared weapon_anim_group.
        private int MainHandWeaponTypeParam(IReadOnlyList<EquippedItem> equipment)
        {
            if (equipment == null || _craftCatalog == null) return 0;
            foreach (EquippedItem e in equipment)
            {
                if (e.Owner != 0 || e.Slot != "main_hand") continue;
                if (_craftCatalog.TryGetItem(e.Item, out CraftItem item) && item.Equipment != null && item.Equipment.HasWeaponType)
                    return (int)item.Equipment.WeaponType + 1;
            }

            return 0;
        }

        private void ConfigureCrafting()
        {
            _craftCatalog = CraftJournal.LoadCatalog();
            if (_setup.CraftStock != null && !_craftInventory.TryExchange(Array.Empty<CraftStack>(), _setup.CraftStock))
                throw new InvalidOperationException("Departure crafting stock exceeds capacity");
            if (_setup.CraftLooks != null) _craftInventory.RestoreLooks(_setup.CraftLooks);
            _runEquipment.Restore(_setup.Equipment ?? Array.Empty<EquippedItem>());
        }

        private void RefreshRunEquipmentModifiers()
        {
            IReadOnlyList<EquippedItem> snap = _runEquipment.Snapshot();
            _setup.Equipment = snap;
            _playerEquipment = EquipmentRules.Collect(0, snap, _craftCatalog, EquipmentRules.PlayerGrips, _balance.Grips);
            _playerWeaponTypeParam = MainHandWeaponTypeParam(snap);
            _encounter?.SetPlayerEquipment(_playerEquipment.CreatureEffects, _playerEquipment.Weapons, _playerEquipment.PlayerHpPercent);
        }

        private void DegradePlayerWeaponOnHit()
        {
            bool degraded = false;
            bool broke = false;
            bool hasMain = _runEquipment.TryGetEntry(0, EquipmentSlots.MainHand, out EquippedItem mainEntry) &&
                !mainEntry.IsBroken && _craftCatalog.TryGetItem(mainEntry.Item, out CraftItem mItem) &&
                mItem.Equipment != null && mItem.Equipment.IsWeapon;
            bool hasOff = _runEquipment.TryGetEntry(0, EquipmentSlots.OffHand, out EquippedItem offEntry) &&
                !offEntry.IsBroken && _craftCatalog.TryGetItem(offEntry.Item, out CraftItem oItem) &&
                oItem.Equipment != null && oItem.Equipment.IsWeapon;
            string slot = hasMain && hasOff
                ? (_dualWeaponDegradeOffHand ? EquipmentSlots.OffHand : EquipmentSlots.MainHand)
                : (hasMain ? EquipmentSlots.MainHand : (hasOff ? EquipmentSlots.OffHand : null));
            if (hasMain && hasOff) _dualWeaponDegradeOffHand = !_dualWeaponDegradeOffHand;
            if (slot != null && _runEquipment.DegradeSlot(0, slot, 1))
            {
                degraded = true;
                if (_runEquipment.TryGetEntry(0, slot, out EquippedItem after) && after.IsBroken) broke = true;
            }
            if (degraded) _setup.Equipment = _runEquipment.Snapshot();
            if (broke) RefreshRunEquipmentModifiers();
        }

        private static readonly string[] ArmorDurabilitySlots =
            { EquipmentSlots.Head, EquipmentSlots.Upper, EquipmentSlots.Hands, EquipmentSlots.Lower };

        private void DegradePlayerArmorOnHit()
        {
            bool degraded = false;
            bool broke = false;
            for (int i = 0; i < ArmorDurabilitySlots.Length; i++)
            {
                string slot = ArmorDurabilitySlots[i];
                if (_runEquipment.DegradeSlot(0, slot, 1))
                {
                    degraded = true;
                    if (_runEquipment.TryGetEntry(0, slot, out EquippedItem after) && after.IsBroken) broke = true;
                }
            }
            if (degraded) _setup.Equipment = _runEquipment.Snapshot();
            if (broke) RefreshRunEquipmentModifiers();
        }

        private void DegradePlayerShieldOnBlock()
        {
            if (!_runEquipment.TryGetEntry(0, EquipmentSlots.OffHand, out EquippedItem offEntry) || offEntry.IsBroken) return;
            if (!_craftCatalog.TryGetItem(offEntry.Item, out CraftItem item) || item.Equipment == null ||
                item.Equipment.Kind != EquipmentKind.Shield) return;
            if (!_runEquipment.DegradeSlot(0, EquipmentSlots.OffHand, 1)) return;
            _setup.Equipment = _runEquipment.Snapshot();
            if (_runEquipment.TryGetEntry(0, EquipmentSlots.OffHand, out EquippedItem after) && after.IsBroken)
                RefreshRunEquipmentModifiers();
        }

        private void DrawFieldGathering(AdventurePanel ui)
        {
            ui.Heading(_copy.Ui("ui.craft.gather"));
            ui.Label(_copy.Ui("ui.craft.once"));
            _gatheringNodes.Clear();
            _worldObjects?.QueryGathering(_rig.Config.ToDirection(PlayerPosition()), Encounter.InteractRadiusM, _gatheringNodes);
            bool any = false;
            string season = SeasonId();
            foreach (GatheringNode node in _gatheringNodes)
            {
                CraftResult result = _craftGathering.Preview(node.Id, node.Source, season, _craftCatalog,
                    _enabledUtilities, _craftInventory, _craftYields);
                if (result == CraftResult.NoResource || (result == CraftResult.MissingSkill && !_showLockedGathering)) continue;
                any = true;
                ui.Label(_copy.Ui("ui.craft.node").Replace("{source}", _copy.Ui("ui.object." + node.Source))
                    .Replace("{result}", _copy.Ui("craft.result." + result)));
                foreach (CraftStack stack in _craftYields) ui.Label("· " + _copy.Ui(stack.Id) + " ×" + stack.Quantity);
                if (!ui.Button(_copy.Ui("ui.skills.use"), result == CraftResult.Success)) continue;
                result = _craftGathering.TryGather(node.Id, node.Source, season, _craftCatalog, _enabledUtilities,
                    _craftInventory, _craftYields);
                ui.Message = _copy.Ui("craft.result." + result);
                if (result == CraftResult.Success)
                {
                    ApplySeasonalGatherBonus(node.Source);
                    MiningBonus(node.Id);
                }
                GUIUtility.ExitGUI();
            }
            if (!any) ui.Label(_copy.Ui("ui.craft.no_nodes"));
        }

        private string SeasonId() => (_setup.Season ?? Seasons.For(_setup.Seed)).ToString().ToLowerInvariant();

        // REQ: destructibles.md#傷害 (Q-C77) — the main's own skill plus its sub-partners' (out-of-combat harvest utilities are not vessel-restricted); not the rest of the team.
        private HashSet<FieldUtility> HarvestUtilitiesOf(int slot)
        {
            var subs = new List<OwnedCreature>();
            if (_setup.Partners != null)
                foreach (int subId in _setup.Partners.SubsOf(_setup.PartyIds[slot])) subs.Add(OwnedAtDeparture(subId));
            HashSet<FieldUtility> raw = subs.Count == 0 ? new HashSet<FieldUtility>()
                : FieldUtilityRules.CollectTeamUtilities(Array.Empty<OwnedCreature>(), subs, new GameDatabaseSpeciesLookup(_setup.Database));
            if (_setup.Party[slot].FieldUtility != FieldUtility.None) raw.Add(_setup.Party[slot].FieldUtility);
            if (_setup.Services?.Save == null)
            {
                return raw;
            }

            return FieldUtilityUnlockRules.FilterUnlocked(raw, BuildStorySnapshot());
        }

        // REQ: destructibles.md#傷害 擊倒＝收成 — a full bag still spends the harvest; it waits on the ground instead.
        private void HarvestKnockdown(in ObjectEvent ev)
        {
            if (!_worldObjects.TryGetGatherSource(ev.ObjectId, out string source) ||
                !_worldObjects.TryGet(ev.ObjectId, out DestructibleCandidate c)) return;
            CraftResult result = _craftGathering.HarvestOnKnockdown(ev.ObjectId, source, SeasonId(), _craftCatalog,
                ev.Mined ? (IReadOnlyCollection<FieldUtility>)MiningUtilities(_encounter.Units[ev.SourceId].HarvestUtilities) : _encounter.Units[ev.SourceId].HarvestUtilities,
                _craftInventory, _craftYields);
            if (result == CraftResult.Success)
            {
                Toast(_copy.Ui("ui.craft.harvest").Replace("{items}", HarvestText(_craftYields)));
            }
            else if (result == CraftResult.CapacityExceeded)
            {
                int id = _harvestPiles.Add(c.Center, _craftYields);
                _harvestPileViews[id] = PileView(id, c.Center);
                Toast(_copy.Ui("ui.craft.harvest_ground").Replace("{items}", HarvestText(_craftYields)));
            }
        }

        // REQ: planet-world.md#礦物 (Q-W66) — an earth or metal move mines every ore, as if it held both mining skills.
        // Allocates per knockdown event only, never per frame.
        private static HashSet<FieldUtility> MiningUtilities(IReadOnlyCollection<FieldUtility> caster)
        {
            var utilities = new HashSet<FieldUtility>(caster) { FieldUtility.DropRateUp, FieldUtility.MagnetPickupDouble };
            return utilities;
        }

        // REQ: planet-world.md#季節 (P3-26 / SM-04) — apply seasonal gatherable yield modulation deterministically.
        private void ApplySeasonalGatherBonus(string gatherSource)
        {
            if (_seasonEcology == null || _craftYields.Count == 0)
            {
                return;
            }

            for (int i = 0; i < _craftYields.Count; i++)
            {
                CraftStack stack = _craftYields[i];
                int adjusted = SeasonEcologyRuntime.AdjustGatherYield(
                    stack.Quantity, _seasonEcology.Season, gatherSource, ref _materialRng);
                int delta = adjusted - stack.Quantity;
                if (delta > 0)
                {
                    _craftInventory.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack(stack.Id, delta) });
                }
            }
        }

        // REQ: planet-world.md#礦物 (P3-27, Q-W65 暫定) — mining a mineral by hand (life skill or pickaxe) may give one
        // more raw ore and a jewel. Drawn from the host drop stream in a fixed order so peers agree.
        private void MiningBonus(long nodeId)
        {
            if (_worldObjects == null || !_worldObjects.TryGet(nodeId, out DestructibleCandidate c) || !c.Mineral) return;
            _envMaterials.Mining.RollInteraction(ref _materialRng, out bool extraOre, out bool jewel);
            if (extraOre)
            {
                foreach (CraftStack stack in _craftYields)
                {
                    if (!_craftCatalog.TryGetItem(stack.Id, out CraftItem item) ||
                        (item.Utility != FieldUtility.DropRateUp && item.Utility != FieldUtility.MagnetPickupDouble)) continue;
                    // A full bag only loses the bonus ore; the gather itself already succeeded.
                    if (_craftInventory.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack(stack.Id, 1) }))
                        Toast(_copy.Ui("ui.craft.harvest").Replace("{items}", _copy.Ui(stack.Id) + " ×1"));
                    break;
                }
            }

            if (jewel)
            {
                var drop = new MaterialStack(new MaterialKey(c.GemElement ?? c.Composition.Dominant.Element, 3), 1);
                _outcome.Materials.Add(drop);
                Toast(_copy.Ui("ui.hud.material_drop").Replace("{material}", _copy.Material(drop.Key)));
            }
        }

        private void CollectHarvestPiles(float3 playerPosition)
        {
            if (_harvestPiles.Count == 0) return;
            _harvestPicked.Clear();
            _harvestPiles.Collect(playerPosition, ObjectPhysics.AutoPickupRadiusM, _craftInventory, _harvestPicked);
            foreach (int id in _harvestPicked)
            {
                if (_harvestPileViews.TryGetValue(id, out GameObject view) && view != null) Destroy(view);
                _harvestPileViews.Remove(id);
                if (_harvestPileMeshes.TryGetValue(id, out Mesh m) && m != null) Destroy(m);
                _harvestPileMeshes.Remove(id);
            }
        }

        private string HarvestText(List<CraftStack> stacks)
        {
            var parts = new string[stacks.Count];
            for (int i = 0; i < parts.Length; i++) parts[i] = _copy.Ui(stacks[i].Id) + " ×" + stacks[i].Quantity;
            return string.Join("、", parts);
        }

        private void DisposeHarvestPileViews()
        {
            foreach (GameObject go in _harvestPileViews.Values)
            {
                if (go != null) Destroy(go);
            }
            _harvestPileViews.Clear();
            foreach (Mesh m in _harvestPileMeshes.Values)
            {
                if (m != null) Destroy(m);
            }
            _harvestPileMeshes.Clear();
        }

        private GameObject PileView(int id, float3 center)
        {
            Mesh mesh = ItemMeshes.BuildHarvestBundle(_setup.Seed ^ unchecked((ulong)id * 0x9E3779B97F4A7C15UL));
            _harvestPileMeshes[id] = mesh;
            var view = new GameObject("HarvestPile");
            view.transform.SetParent(transform, false);
            view.transform.position = center;
            view.transform.localScale = Vector3.one * 0.9f;
            view.AddComponent<MeshFilter>().sharedMesh = mesh;
            view.AddComponent<MeshRenderer>().sharedMaterial = _gearMaterial;
            return view;
        }

        private void DrawCraftedItems(AdventurePanel ui)
        {
            CraftJournal.DrawStock(ui, _copy, _craftInventory, _craftCatalog, Thumbnails());
            ui.Heading(_copy.Ui("ui.craft.equipment"));
            foreach (EquippedItem entry in _setup.Equipment ?? Array.Empty<EquippedItem>())
            {
                string wearer = entry.Owner == 0 ? _copy.Ui("ui.craft.player") : _copy.Name(OwnedAtDeparture(entry.Owner).SpeciesId);
                bool hasItem = _craftCatalog.TryGetItem(entry.Item, out CraftItem gear);
                Texture2D eqThumb = hasItem ? Thumbnails().GetCraftItem(gear, entry.Look) : null;
                ui.BeginVisualCard(eqThumb, wearer + " · " + _copy.Ui("ui.craft.slot." + entry.Slot) + " · " + _copy.Ui(entry.Item));
                if (hasItem) CraftJournal.DrawGearStats(ui, _copy, gear);
                ui.EndCard();
            }
            if (_craftedVessel != null)
            {
                ui.Label(_copy.Ui("ui.craft.capture_armed").Replace("{item}", _copy.Ui(_craftedVessel)));
                if (ui.Button(_copy.Ui("ui.craft.capture_cancel"))) { _craftedVessel = null; GUIUtility.ExitGUI(); }
            }
            foreach (VesselKind vessel in Enum.GetValues(typeof(VesselKind)))
            {
                string id = CraftedVesselId(vessel);
                if (_craftInventory.Count(id) == 0) continue;
                if (!_craftCatalog.TryGetItem(id, out CraftItem item)) continue;
                string text = _copy.Ui("ui.craft.capture_use").Replace("{item}", _copy.Ui(id))
                    .Replace("{bonus}", item.CaptureBonusPercent.ToString());
                ui.BeginVisualCard(Thumbnails().GetCraftItem(item), _copy.Ui(id) + $" ×{_craftInventory.Count(id)}");
                bool armed = ui.Button(text);
                ui.EndCard();
                if (armed) { _vessel = vessel; _craftedVessel = id; GUIUtility.ExitGUI(); }
            }
            // REQ: crafting.md#進階收服器皿配方 — allow arming crafted 10-element advanced vessels from the bag.
            foreach (CraftItem item in _craftCatalog.Items)
            {
                if (item.Category != "capture" || item.Capture == null || item.Capture.Mode != "advanced") continue;
                int count = _craftInventory.Count(item.Id);
                if (count == 0) continue;
                string text = _copy.Ui("ui.craft.capture_use").Replace("{item}", _copy.Ui(item.Id))
                    .Replace("{bonus}", item.Capture.AdvancedBonusPercent.ToString());
                ui.BeginVisualCard(Thumbnails().GetCraftItem(item), _copy.Ui(item.Id) + $" ×{count}");
                bool armed = ui.Button(text);
                ui.EndCard();
                if (armed)
                {
                    _vessel = PartnerVesselKindFor(item.Capture.PartnerVesselKind);
                    _craftedVessel = item.Id;
                    GUIUtility.ExitGUI();
                }
            }
            if (_craftInventory.Count("craft_snare") > 0)
            {
                Texture2D snareThumb = _craftCatalog.TryGetItem("craft_snare", out CraftItem snareItem)
                    ? Thumbnails().GetCraftItem(snareItem) : null;
                ui.BeginVisualCard(snareThumb, _copy.Ui("craft_snare") + $" ×{_craftInventory.Count("craft_snare")}");
                bool placed = ui.Button(_copy.Ui("ui.craft.trap_use"));
                ui.EndCard();
                if (placed)
                {
                    ui.Message = _copy.Ui("gather.reason." + TryUseCraftedTrap());
                    GUIUtility.ExitGUI();
                }
            }
        }

        private static string CraftedVesselId(VesselKind vessel)
        {
            switch (vessel)
            {
                case VesselKind.TalismanCard: return "craft_talisman_card";
                case VesselKind.GlassBead: return "craft_glass_bead";
                case VesselKind.MagicCube: return "craft_magic_cube";
                default: throw new ArgumentOutOfRangeException(nameof(vessel));
            }
        }

        private static VesselKind PartnerVesselKindFor(string partnerVesselKind)
        {
            switch (partnerVesselKind)
            {
                case "talisman_card": return VesselKind.TalismanCard;
                case "glass_bead": return VesselKind.GlassBead;
                case "magic_cube": return VesselKind.MagicCube;
                default: return VesselKind.GlassBead;
            }
        }

        private bool TryConsumeCraftedVessel(out int bonus) =>
            TryConsumeCraftedVessel(out bonus, out _);

        private bool TryConsumeCraftedVessel(out int bonus, out CraftCaptureSpec captureSpec)
        {
            bonus = 0;
            captureSpec = null;
            if (_craftedVessel == null) return true;
            if (!_craftCatalog.TryGetItem(_craftedVessel, out CraftItem item) || item.Category != "capture") return false;
            // Checked before consuming: an unspecced vessel that no longer matches the chosen kind must stay in the bag.
            if (item.Capture == null && _craftedVessel != CraftedVesselId(_vessel)) return false;
            if (CraftRules.TryConsumeCaptureVessel(item, _craftInventory) != CraftResult.Success) return false;

            bonus = item.CaptureBonusPercent;
            captureSpec = item.Capture;
            _craftedVessel = null;
            return true;
        }

        private GatheringRefusalReason TryUseCraftedTrap()
        {
            if (_craftInventory.Count("craft_snare") == 0) return GatheringRefusalReason.NoPoolAvailable;
            GatheringContext environment = GatheringEnvironment();
            var utilities = new HashSet<FieldUtility>(_enabledUtilities) { FieldUtility.SetTrap };
            var context = new GatheringContext(FieldUtilityRules.ComputeTeamModifiers(utilities), environment.OnGround,
                environment.HasOpenSky, environment.NearWater, environment.HasFoliage, environment.HasFarmland, environment.ExtraDropBonusPercent);
            GatheringRefusalReason result = _traps.TryPlaceTrap(context, _nowMs, out _);
            if (result == GatheringRefusalReason.None)
                _craftInventory.TryExchange(new[] { new CraftStack("craft_snare", 1) }, Array.Empty<CraftStack>());
            return result;
        }

        private bool TryCollectTrapMaterials()
        {
            var utilities = new HashSet<FieldUtility>(_enabledUtilities) { FieldUtility.SetTrap };
            var materials = new List<CraftStack>();
            string season = (_setup.Season ?? Seasons.For(_setup.Seed)).ToString().ToLowerInvariant();
            foreach (TrapState trap in _traps.ActiveTraps)
            {
                if (!trap.IsReady(_nowMs)) continue;
                CraftResult result = _craftGathering.Preview((1L << 50) + trap.Id, "set_trap", season, _craftCatalog,
                    utilities, _craftInventory, _craftYields);
                if (result == CraftResult.CapacityExceeded) return false;
                if (result == CraftResult.Success) materials.AddRange(_craftYields);
            }
            if (!_craftInventory.CanExchange(Array.Empty<CraftStack>(), materials)) return false;
            int collected = _traps.CollectReadyTraps(_foodCatalog, _foodInventory, _nowMs, ref _foodRng, _gathered);
            if (collected > 0) _craftInventory.TryExchange(Array.Empty<CraftStack>(), materials);
            return true;
        }
    }
}
