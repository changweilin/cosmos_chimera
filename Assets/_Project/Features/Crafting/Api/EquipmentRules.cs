using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Crafting
{
    /// <summary>Combined departure bonuses for one wearer.</summary>
    /// <remarks>Pre: created by EquipmentRules. Post: immutable. Side effects: none.</remarks>
    public readonly struct EquipmentModifiers
    {
        internal EquipmentModifiers(int hp, int speed, int roll, int yinDefence, int yangDefence, List<EffectSpec> effects,
            in WeaponLoadout weapons, bool handsValid, List<Element> floorElements = null)
        {
            PlayerHpPercent = hp; PlayerSpeedPercent = speed; PlayerRollPercent = roll; CreatureEffects = effects.AsReadOnly();
            PlayerYinDefence = yinDefence; PlayerYangDefence = yangDefence;
            Weapons = weapons; HandsValid = handsValid;
            FloorElements = floorElements == null ? Array.AsReadOnly(Array.Empty<Element>()) : floorElements.AsReadOnly();
        }
        /// <summary>Combined player maximum HP bonus.</summary>
        /// <remarks>Pre: none. Post: 0..600 (six non-weapon slots × 100). Side effects: none.</remarks>
        public int PlayerHpPercent { get; }
        /// <summary>Combined player move-speed bonus, clamped to prevent nonpositive speed.</summary>
        /// <remarks>Pre: none. Post: -90..600. Side effects: none.</remarks>
        public int PlayerSpeedPercent { get; }
        /// <summary>Combined player roll cooldown modifier.</summary>
        /// <remarks>Pre: none. Post: -90..600. Side effects: none.</remarks>
        public int PlayerRollPercent { get; }
        /// <summary>Combined player yin defence points from shield and armor (combat.md#玩家角色的守).</summary>
        /// <remarks>Pre: none. Post: 0..7 × EquipmentSpec.MaxPlayerDefence. Side effects: none.</remarks>
        public int PlayerYinDefence { get; }
        /// <summary>Combined player yang defence points from shield and armor (combat.md#玩家角色的守).</summary>
        /// <remarks>Pre: none. Post: 0..7 × EquipmentSpec.MaxPlayerDefence. Side effects: none.</remarks>
        public int PlayerYangDefence { get; }
        /// <summary>Combat modifiers applied to the player master combatant from equipped gear.</summary>
        /// <remarks>Pre: constructed modifiers. Post: immutable, at most EffectBook.MaxEquipmentEffects entries. Side effects: none.</remarks>
        public IReadOnlyList<EffectSpec> CreatureEffects { get; }
        /// <summary>Weapons and shield for the player wearer; unarmed (default) for non-player owners or invalid hands.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public WeaponLoadout Weapons { get; }
        /// <summary>False when the held hands no longer match the wearer's grips (e.g. after evolving); those hands then give nothing.</summary>
        /// <remarks>Pre: none. Post: false when the held pair permits no grip (e.g. a two-handed main hand with any off-hand item), even for the player. Side effects: none.</remarks>
        public bool HandsValid { get; }
        /// <summary>Elements whose mastery is floored at 100% by accessory elemental enchants.</summary>
        /// <remarks>Pre: constructed modifiers. Post: immutable non-null list. Side effects: none.</remarks>
        public IReadOnlyList<Element> FloorElements { get; }
    }

    /// <summary>Resolves saved equipment against current definitions while retaining retired ids in the loadout.</summary>
    /// <remarks>Pre: valid departure assignments. Post: unknown retired items and known items that no longer fit their saved slot or wearer contribute no effects. Side effects: allocates.</remarks>
    public static class EquipmentRules
    {
        private static readonly GripMode[] TwoHandedOnly = { GripMode.TwoHanded };
        private static readonly GripMode[] DualOnly = { GripMode.DualWield };
        private static readonly GripMode[] ShieldOnly = { GripMode.OneHandShield };
        private static readonly GripMode[] SingleOneHanded = { GripMode.DualWield, GripMode.OneHandShield };

        /// <summary>The player may use every slot (crafting.md#穿戴與數值).</summary>
        /// <remarks>Pre: none. Post: all three grips. Side effects: none.</remarks>
        public static IReadOnlyCollection<GripMode> PlayerGrips { get; } =
            Array.AsReadOnly(new[] { GripMode.TwoHanded, GripMode.DualWield, GripMode.OneHandShield });

        /// <summary>Grips any one of which permits the given hands.</summary>
        /// <remarks>
        /// Pre: none (null means the hand is empty or holds a retired item).
        /// Post: null when both hands are empty; empty when no grip permits the pair; otherwise the permitting grips
        ///       (one one-handed weapon alone is allowed by dual wield or one hand + shield).
        /// Side effects: none.
        /// </remarks>
        public static GripMode[] RequiredGrips(EquipmentKind? main, EquipmentKind? off)
        {
            if (main == null && off == null) return null;
            if (main == EquipmentKind.TwoHanded) return off == null ? TwoHandedOnly : Array.Empty<GripMode>();
            if (off == EquipmentKind.Shield) return main == null || main == EquipmentKind.OneHanded ? ShieldOnly : Array.Empty<GripMode>();
            if (main == EquipmentKind.OneHanded && off == EquipmentKind.OneHanded) return DualOnly;
            if (main == EquipmentKind.OneHanded && off == null) return SingleOneHanded;
            if (main == null && off == EquipmentKind.OneHanded) return DualOnly;
            return Array.Empty<GripMode>();
        }

        /// <summary>Collects one owner's equipment modifiers, adding each slot once.</summary>
        /// <remarks>
        /// REQ: crafting.md#穿戴與數值 — weapons give offense only to creatures; the player takes armor, shield and
        /// accessory effects only; two-handed adds grips.TwoHandedDamagePercent, dual wield alternates hands with
        /// grips.DualWieldSpeedPercent.
        /// Pre: owner nonnegative; entries, catalog, wearerGrips and tuning non-null.
        /// Post: additive bonuses; duplicate or invalid slots throw InvalidDataException; a retired id, or a known item whose
        ///       current definition no longer fits its saved slot or this owner, contributes nothing and leaves its hand empty
        ///       (it stays in the loadout so the wearer can unequip it); if the hands do not match wearerGrips, HandsValid
        ///       is false and both hands contribute nothing.
        /// Side effects: allocates.
        /// </remarks>
        public static EquipmentModifiers Collect(int owner, IReadOnlyList<EquippedItem> entries, CraftCatalog catalog,
            IReadOnlyCollection<GripMode> wearerGrips, GripTuning tuning)
        {
            Contract.Requires(owner >= 0 && entries != null && catalog != null && wearerGrips != null && tuning != null,
                "valid owner, entries, catalog, grips and tuning required");
            var slots = new HashSet<string>(StringComparer.Ordinal);
            var known = new List<(string Slot, EquipmentSpec Spec, EquippedItem Entry)>();
            EquipmentSpec main = null, off = null;
            foreach (EquippedItem entry in entries)
            {
                if (entry.Owner != owner) continue;
                if (!EquipmentSlots.IsValid(entry.Slot) || !CraftInventory.ValidId(entry.Item) || !slots.Add(entry.Slot))
                    throw new InvalidDataException("Invalid or duplicate equipment slot");
                if (!catalog.TryGetItem(entry.Item, out CraftItem item)) continue;
                EquipmentSpec spec = item.Equipment;
                // A data update can move a saved item to another slot or wearer; throwing here would lock both the
                // paper-doll page (no way to unequip) and departure, so it is treated like a retired id instead.
                if (spec == null || !spec.Fits(entry.Slot) || !spec.Allows(owner)) continue;
                known.Add((entry.Slot, spec, entry));
                if (entry.Slot == EquipmentSlots.MainHand) main = spec;
                else if (entry.Slot == EquipmentSlots.OffHand) off = spec;
            }

            GripMode[] required = RequiredGrips(main?.Kind, off?.Kind);
            bool handsValid = required == null || Allowed(required, wearerGrips);
            int hp = 0, speed = 0, roll = 0, yinDef = 0, yangDef = 0;
            var effects = new List<EffectSpec>();
            var floorElements = new List<Element>();
            foreach ((string slot, EquipmentSpec spec, EquippedItem entry) in known)
            {
                bool hand = slot == EquipmentSlots.MainHand || slot == EquipmentSlots.OffHand;
                if (hand && !handsValid) continue;
                hp += spec.PlayerHpPercent; speed += spec.PlayerSpeedPercent; roll += spec.PlayerRollPercent;
                yinDef += spec.PlayerYinDefence; yangDef += spec.PlayerYangDefence;
                if (owner == 0)
                {
                    effects.AddRange(spec.CreatureEffects);
                    if (entry.Enchants != null)
                    {
                        for (int i = 0; i < entry.Enchants.Count; i++)
                        {
                            EquippedEnchantSlot enchant = entry.Enchants[i];
                            if (enchant.Effects != null) effects.AddRange(enchant.Effects);
                            if (enchant.FloorElement.HasValue && !floorElements.Contains(enchant.FloorElement.Value))
                                floorElements.Add(enchant.FloorElement.Value);
                        }
                    }
                }
            }
            if (effects.Count > EffectBook.MaxEquipmentEffects)
                throw new InvalidDataException($"Combined equipment has more than {EffectBook.MaxEquipmentEffects} effects");
            WeaponLoadout weapons = owner != 0 || !handsValid ? default : BuildWeapons(main, off, tuning);
            return new EquipmentModifiers(hp, Math.Max(-90, speed), Math.Max(-90, roll), yinDef, yangDef, effects, weapons,
                handsValid, floorElements);
        }

        private static WeaponLoadout BuildWeapons(EquipmentSpec main, EquipmentSpec off, GripTuning tuning)
        {
            bool shield = off != null && off.Kind == EquipmentKind.Shield;
            ShieldTrait trait = shield && off.HasShieldType ? CraftingExpansionRules.ShieldTraitFor(off.ShieldType) : ShieldTrait.None;
            bool mainWeapon = main != null && main.IsWeapon, offWeapon = off != null && off.IsWeapon;
            if (mainWeapon && offWeapon)
                return new WeaponLoadout(2, main.Weapon, off.Weapon, 0, tuning.DualWieldSpeedPercent, false, false,
                    ShieldTrait.None, tuning.RangeSynergyDamagePercent, tuning.PolaritySynergyDamagePercent);
            if (mainWeapon || offWeapon)
            {
                EquipmentSpec hand = mainWeapon ? main : off;
                int power = hand.Kind == EquipmentKind.TwoHanded ? tuning.TwoHandedDamagePercent : 0;
                bool canGuardAttack = CraftingExpansionRules.SupportsGuardAttack(shield, main, off);
                return new WeaponLoadout(1, hand.Weapon, default, power, 0, shield, canGuardAttack, trait,
                    tuning.RangeSynergyDamagePercent, tuning.PolaritySynergyDamagePercent);
            }
            return new WeaponLoadout(0, default, default, 0, 0, shield, false, trait,
                tuning.RangeSynergyDamagePercent, tuning.PolaritySynergyDamagePercent);
        }

        private static bool Allowed(GripMode[] required, IReadOnlyCollection<GripMode> grips)
        {
            foreach (GripMode mode in required) foreach (GripMode g in grips) if (g == mode) return true;
            return false;
        }

        /// <summary>Share of a sub-partner's creature equipment effect that reaches its main, in percent.</summary>
        /// <remarks>REQ: docs/design/crafting.md#穿戴與數值. Pre: none. Post: constant. Side effects: none.</remarks>
        public const int PartnerSharePercent = 25;

        /// <summary>Scales one sub-partner equipment effect to <see cref="PartnerSharePercent"/>, rounding away from zero.</summary>
        /// <remarks>
        /// REQ: crafting.md#穿戴與數值 (Q-C42: each item scaled on its own, then rounded away from zero, so +5 → +2, −5 → −2).
        /// Grip bonuses and weapon base numbers are not effects and never reach the main.
        /// Pre: effect constructed and non-instant. Post: same type/element/stacks; |Delta| = ceil(|effect.Delta| × 25 / 100),
        ///      sign kept; 0 stays 0. Side effects: none.
        /// </remarks>
        public static EffectSpec ScalePartner(in EffectSpec effect)
        {
            Contract.Requires(!effect.IsInstant && effect.MaxStacks >= 1, "partner equipment needs constructed non-instant effects");
            int magnitude = (Math.Abs(effect.Delta) * PartnerSharePercent + 99) / 100;
            int delta = effect.Delta < 0 ? -magnitude : magnitude;
            return new EffectSpec(effect.Type, effect.AnyElement, effect.Element, delta, 0, effect.MaxStacks);
        }

        /// <summary>Applies player HP and roll bonuses to the base configuration without shortening roll duration or invulnerability.</summary>
        /// <remarks>Pre: baseline constructed. Post: max HP positive, cooldown at least roll duration; overflow saturates. Side effects: none.</remarks>
        public static PlayerVitalsConfig ApplyPlayer(in PlayerVitalsConfig baseline, in EquipmentModifiers modifiers)
        {
            Contract.Requires(baseline.MaxHp > 0, "baseline must be constructed");
            long hp = (long)baseline.MaxHp * (100 + modifiers.PlayerHpPercent) / 100;
            long cooldown = ((long)baseline.RollCooldownMs * (100 + modifiers.PlayerRollPercent) + 99) / 100;
            return new PlayerVitalsConfig((int)Math.Min(int.MaxValue, hp), baseline.RollDurationMs, baseline.RollInvulnerableMs,
                (int)Math.Min(int.MaxValue, Math.Max(baseline.RollDurationMs, cooldown)));
        }
    }
}
