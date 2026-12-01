using System;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Creatures
{
    /// <summary>One creature individual in the player's collection. REQ: docs/design/lobby-meta.md#收服道具 (vessel is per individual).</summary>
    /// <remarks>
    /// Pre: construct only through the public constructor; <c>default(OwnedCreature)</c> has InstanceId 0 and is
    ///      rejected by every rule entry point.
    /// Post: immutable; InstanceId &gt;= 1, SpeciesId non-empty, Vessel defined, Exp &gt;= 0, Habit defined, NicheId non-null,
    ///       Diel null or defined, Look null or a constructed IndividualLook.
    /// Side effects: none.
    /// </remarks>
    public readonly struct OwnedCreature
    {
        /// <summary>Creates an individual whose visual and functional vessels match.</summary>
        /// <remarks>
        /// Pre: instanceId &gt;= 1; speciesId non-empty (the CreatureDef id of its current form);
        ///      vessel is a defined VesselKind; exp &gt;= 0.
        /// Post: properties equal the arguments, VisualVessel == vessel, NicheId == "", Habit == Tolerant.
        /// Side effects: none.
        /// </remarks>
        public OwnedCreature(int instanceId, string speciesId, VesselKind vessel, int exp)
            : this(instanceId, speciesId, vessel, exp, vessel, "", Habit.Tolerant)
        {
        }

        /// <summary>Creates an individual with explicit functional and visual vessels.</summary>
        /// <remarks>
        /// Pre: instanceId &gt;= 1; speciesId non-empty (the CreatureDef id of its current form);
        ///      vessel and visualVessel are defined VesselKind values; exp &gt;= 0.
        /// Post: properties equal the arguments, NicheId == "", Habit == Tolerant.
        /// Side effects: none.
        /// </remarks>
        public OwnedCreature(int instanceId, string speciesId, VesselKind vessel, int exp, VesselKind visualVessel)
            : this(instanceId, speciesId, vessel, exp, visualVessel, "", Habit.Tolerant)
        {
        }

        /// <summary>Creates an individual with explicit functional/visual vessels and ecology (niche and habit).</summary>
        /// <remarks>
        /// Pre: instanceId &gt;= 1; speciesId non-empty; vessel and visualVessel are defined VesselKind values;
        ///      exp &gt;= 0; habit is a defined Habit.
        /// Post: properties equal the arguments (null nicheId is normalized to ""); Diel == null (not drawn yet).
        /// Side effects: none.
        /// </remarks>
        public OwnedCreature(int instanceId, string speciesId, VesselKind vessel, int exp, VesselKind visualVessel,
            string nicheId, Habit habit)
            : this(instanceId, speciesId, vessel, exp, visualVessel, nicheId, habit, null)
        {
        }

        /// <summary>Creates an individual with explicit vessels, ecology and diel activity.</summary>
        /// <remarks>
        /// Pre: as the seven-argument constructor; diel null (not drawn yet) or a defined DielActivity.
        /// Post: properties equal the arguments (null nicheId is normalized to ""); Look == null (not drawn yet).
        /// Side effects: none.
        /// </remarks>
        public OwnedCreature(int instanceId, string speciesId, VesselKind vessel, int exp, VesselKind visualVessel,
            string nicheId, Habit habit, DielActivity? diel)
            : this(instanceId, speciesId, vessel, exp, visualVessel, nicheId, habit, diel, null)
        {
        }

        /// <summary>Creates an individual with explicit vessels, ecology, diel activity and look.</summary>
        /// <remarks>
        /// Pre: as the eight-argument constructor; look null (not drawn yet) or a constructed IndividualLook.
        /// Post: properties equal the arguments (null nicheId is normalized to ""); Affix == null.
        /// Side effects: none.
        /// </remarks>
        public OwnedCreature(int instanceId, string speciesId, VesselKind vessel, int exp, VesselKind visualVessel,
            string nicheId, Habit habit, DielActivity? diel, IndividualLook? look)
            : this(instanceId, speciesId, vessel, exp, visualVessel, nicheId, habit, diel, look, null)
        {
        }

        /// <summary>Creates an individual with explicit vessels, ecology, diel activity, look and innate affix.</summary>
        /// <remarks>
        /// Pre: as the nine-argument constructor; affix null or a constructed CreatureAffix.
        /// Post: properties equal the arguments (null nicheId is normalized to "").
        /// Side effects: none.
        /// </remarks>
        public OwnedCreature(int instanceId, string speciesId, VesselKind vessel, int exp, VesselKind visualVessel,
            string nicheId, Habit habit, DielActivity? diel, IndividualLook? look, CreatureAffix affix)
        {
            Contract.Requires(instanceId >= 1, "instanceId must be >= 1");
            Contract.Requires(!string.IsNullOrEmpty(speciesId), "speciesId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(VesselKind), vessel), "vessel must be a defined VesselKind");
            Contract.Requires(Enum.IsDefined(typeof(VesselKind), visualVessel), "visualVessel must be a defined VesselKind");
            Contract.Requires(exp >= 0, "exp must be >= 0");
            Contract.Requires(Enum.IsDefined(typeof(Habit), habit), "habit must be a defined Habit");
            Contract.Requires(!diel.HasValue || Enum.IsDefined(typeof(DielActivity), diel.Value),
                "diel must be null or a defined DielActivity");
            Contract.Requires(!look.HasValue ||
                IndividualLook.IsValid(look.Value.SizePermille, look.Value.ShadePermille, look.Value.Marks),
                "look must be null or a constructed IndividualLook");
            InstanceId = instanceId;
            SpeciesId = speciesId;
            Vessel = vessel;
            VisualVessel = visualVessel;
            Exp = exp;
            NicheId = nicheId ?? "";
            Habit = habit;
            Diel = diel;
            Look = look;
            Affix = affix;
        }

        /// <summary>Stable id of this individual, unique within the collection.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1 unless default(OwnedCreature). Side effects: none.</remarks>
        public int InstanceId { get; }

        /// <summary>CreatureDef id of the form this individual currently has.</summary>
        /// <remarks>Pre: none. Post: non-empty unless default(OwnedCreature). Side effects: none.</remarks>
        public string SpeciesId { get; }

        /// <summary>Functional capture-item category used for partner provisions and field utilities.</summary>
        /// <remarks>Pre: none. Post: a defined VesselKind. Side effects: none.</remarks>
        public VesselKind Vessel { get; }

        /// <summary>Appearance capture-item category recorded at capture/hatch time; preserved on late-game vessel conversion.</summary>
        /// <remarks>Pre: none. Post: a defined VesselKind. Side effects: none.</remarks>
        public VesselKind VisualVessel { get; }

        /// <summary>Accumulated experience; a threshold for evolution, never consumed by it.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Exp { get; }

        /// <summary>Individual ecological niche id, or empty string before one-time migration. REQ: docs/design/creature-ecology.md.</summary>
        /// <remarks>Pre: none. Post: non-null (empty when unset). Side effects: none.</remarks>
        public string NicheId { get; }

        /// <summary>Individual behavioural habit (independent of species). REQ: docs/design/creature-ecology.md#習性.</summary>
        /// <remarks>Pre: none. Post: a defined Habit. Side effects: none.</remarks>
        public Habit Habit { get; }

        /// <summary>Whether this individual already has a drawn niche and habit.</summary>
        /// <remarks>Pre: none. Post: true iff NicheId is non-empty. Side effects: none.</remarks>
        public bool HasEcology => !string.IsNullOrEmpty(NicheId);

        /// <summary>Individual diel activity kept from capture, or null before its one-time draw (creature-ecology.md#晝夜活動性).</summary>
        /// <remarks>Pre: none. Post: null or a defined DielActivity. Side effects: none.</remarks>
        public DielActivity? Diel { get; }

        /// <summary>
        /// Cosmetic traits kept from capture (size, coat shade, scar marks; healed, so no HP effect), or null before its
        /// one-time draw. REQ: planet-world.md#自然生物.
        /// </summary>
        /// <remarks>Pre: none. Post: null or a constructed IndividualLook. Side effects: none.</remarks>
        public IndividualLook? Look { get; }

        /// <summary>
        /// Permanent innate affix rolled at acquisition (hatched egg, captured BOSS, or mythic), or null for wilds/starters.
        /// REQ: docs/design/creatures.md#個體詞綴.
        /// </summary>
        /// <remarks>Pre: none. Post: null or a validated CreatureAffix. Side effects: none.</remarks>
        public CreatureAffix Affix { get; }

        /// <summary>True when this individual carries an innate affix.</summary>
        /// <remarks>Pre: none. Post: Affix != null. Side effects: none.</remarks>
        public bool HasAffix => Affix != null;

        /// <summary>The same individual in another form, keeping its current ecology and affix.</summary>
        /// <remarks>
        /// Pre: this is a constructed value (InstanceId &gt;= 1); newSpeciesId non-empty.
        /// Post: InstanceId, Vessel, VisualVessel, Exp, NicheId, Habit, Diel, Look and Affix unchanged; SpeciesId == newSpeciesId.
        /// Side effects: none (returns a new value).
        /// </remarks>
        public OwnedCreature WithSpecies(string newSpeciesId)
        {
            Contract.Requires(InstanceId >= 1, "cannot change the species of default(OwnedCreature)");
            return new OwnedCreature(InstanceId, newSpeciesId, Vessel, Exp, VisualVessel, NicheId, Habit, Diel, Look, Affix);
        }

        /// <summary>The same individual in another form with redrawn ecology (evolution redraws niche, habit and diel, keeping affix).</summary>
        /// <remarks>
        /// Pre: this is a constructed value (InstanceId &gt;= 1); newSpeciesId and nicheId non-empty; habit is a defined
        ///      Habit; diel null (not drawn) or defined.
        /// Post: InstanceId, Vessel, VisualVessel, Exp, Look and Affix unchanged (evolution keeps the look and affix);
        ///       SpeciesId, NicheId, Habit and Diel updated.
        /// Side effects: none (returns a new value).
        /// </remarks>
        public OwnedCreature WithSpecies(string newSpeciesId, string nicheId, Habit habit, DielActivity? diel = null)
        {
            Contract.Requires(InstanceId >= 1, "cannot change the species of default(OwnedCreature)");
            Contract.Requires(!string.IsNullOrEmpty(nicheId), "nicheId must be non-empty");
            return new OwnedCreature(InstanceId, newSpeciesId, Vessel, Exp, VisualVessel, nicheId, habit, diel, Look, Affix);
        }

        /// <summary>The same individual with ecology assigned (e.g. one-time migration of a legacy save).</summary>
        /// <remarks>
        /// Pre: this is a constructed value (InstanceId &gt;= 1); nicheId non-empty; habit is a defined Habit; diel null or
        ///      defined.
        /// Post: InstanceId, SpeciesId, Vessel, VisualVessel, Exp, Look and Affix unchanged; NicheId == nicheId; Habit == habit;
        ///       Diel == diel.
        /// Side effects: none (returns a new value).
        /// </remarks>
        public OwnedCreature WithEcology(string nicheId, Habit habit, DielActivity? diel = null)
        {
            Contract.Requires(InstanceId >= 1, "cannot assign ecology on default(OwnedCreature)");
            Contract.Requires(!string.IsNullOrEmpty(nicheId), "nicheId must be non-empty");
            return new OwnedCreature(InstanceId, SpeciesId, Vessel, Exp, VisualVessel, nicheId, habit, diel, Look, Affix);
        }

        /// <summary>The same individual with a converted functional capture-item category (appearance, ecology and affix unchanged).</summary>
        /// <remarks>
        /// Pre: this is a constructed value (InstanceId &gt;= 1); newVessel is a defined VesselKind.
        /// Post: InstanceId, SpeciesId, Exp, VisualVessel, NicheId, Habit, Diel, Look and Affix unchanged; Vessel == newVessel.
        /// Side effects: none (returns a new value).
        /// </remarks>
        public OwnedCreature WithVessel(VesselKind newVessel)
        {
            Contract.Requires(InstanceId >= 1, "cannot change the vessel of default(OwnedCreature)");
            Contract.Requires(Enum.IsDefined(typeof(VesselKind), newVessel), "vessel must be a defined VesselKind");
            return new OwnedCreature(InstanceId, SpeciesId, newVessel, Exp, VisualVessel, NicheId, Habit, Diel, Look, Affix);
        }

        /// <summary>The same individual with its cosmetic look assigned (capture record or one-time legacy migration).</summary>
        /// <remarks>
        /// Pre: this is a constructed value (InstanceId &gt;= 1); look constructed.
        /// Post: every other property unchanged; Look == look.
        /// Side effects: none (returns a new value).
        /// </remarks>
        public OwnedCreature WithLook(IndividualLook look)
        {
            Contract.Requires(InstanceId >= 1, "cannot assign a look on default(OwnedCreature)");
            return new OwnedCreature(InstanceId, SpeciesId, Vessel, Exp, VisualVessel, NicheId, Habit, Diel, look, Affix);
        }

        /// <summary>The same individual with an innate affix assigned.</summary>
        /// <remarks>
        /// Pre: this is a constructed value (InstanceId &gt;= 1).
        /// Post: every other property unchanged; Affix == affix.
        /// Side effects: none (returns a new value).
        /// </remarks>
        public OwnedCreature WithAffix(CreatureAffix affix)
        {
            Contract.Requires(InstanceId >= 1, "cannot assign an affix on default(OwnedCreature)");
            return new OwnedCreature(InstanceId, SpeciesId, Vessel, Exp, VisualVessel, NicheId, Habit, Diel, Look, affix);
        }
    }
}
