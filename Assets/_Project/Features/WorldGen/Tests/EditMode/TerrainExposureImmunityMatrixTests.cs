using System;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests.EditMode
{
    public sealed class TerrainExposureImmunityMatrixTests
    {
        [Test]
        public void All_ten_terrains_match_AdvancedTerrains_and_never_suppress_direct_hits()
        {
            Assert.That(TerrainExposureImmunityMatrix.All.Count, Is.EqualTo(10));
            Assert.That(TerrainExposureImmunityMatrix.All.Count, Is.EqualTo(AdvancedTerrains.All.Count));

            foreach (AdvancedTerrainSpec spec in AdvancedTerrains.All)
            {
                Assert.That(TerrainExposureImmunityMatrix.TryGetEntry(spec.Id, out TerrainExposureMatrixEntry entry), Is.True, spec.Id);
                Assert.That(entry.TerrainId, Is.EqualTo(spec.Id));
                Assert.That(entry.Element, Is.EqualTo(spec.Element));
                Assert.That(entry.MinPlanetSize, Is.EqualTo(spec.MinSize));
                Assert.That(entry.RequiredImmunity, Is.EqualTo(spec.Immunity));
                Assert.That(entry.SuppressesDirectHitOnImmunity, Is.False);
                Assert.That(entry.TickIntervalMs, Is.EqualTo(3000));

                TerrainExposureMatrixEntry byElement = TerrainExposureImmunityMatrix.ForElement(spec.Element);
                Assert.That(byElement.TerrainId, Is.EqualTo(spec.Id));

                foreach (string alias in spec.Aliases)
                {
                    Assert.That(TerrainExposureImmunityMatrix.TryGetEntry(alias.ToUpperInvariant(), out TerrainExposureMatrixEntry aliasEntry), Is.True, alias);
                    Assert.That(aliasEntry.TerrainId, Is.EqualTo(spec.Id));
                }
            }
        }

        [Test]
        public void Admission_matrix_covers_lead_all_assistant_vessels_and_trial_master_exemption()
        {
            AssistantVesselKind[] vessels =
            {
                AssistantVesselKind.TalismanCard,
                AssistantVesselKind.GlassBead,
                AssistantVesselKind.MagicCube,
            };

            foreach (TerrainExposureMatrixEntry entry in TerrainExposureImmunityMatrix.All)
            {
                // 1. Lead immunity -> AdmittedImmune (LeadImmunity)
                var leadParty = new[]
                {
                    new PartyUtilityContributor(PartySlotRole.Lead, AssistantVesselKind.None, entry.RequiredImmunity),
                };
                TerrainAdmissionResult leadResult = TerrainExposureImmunityMatrix.EvaluateAdmission(
                    entry.TerrainId, TerrainPlanetContext.RandomPlanet, leadParty, false, false);
                Assert.That(leadResult.Status, Is.EqualTo(TerrainAdmissionStatus.AdmittedImmune));
                Assert.That(leadResult.ExemptionSource, Is.EqualTo(TerrainExemptionSource.LeadImmunity));
                Assert.That(leadResult.BackgroundExposureWaived, Is.True);
                Assert.That(leadResult.DirectHitsStillActive, Is.True);
                Assert.That(leadResult.BackgroundDamagePermillePerTick, Is.EqualTo(0));
                Assert.That(leadResult.BackgroundAilmentPerTick, Is.EqualTo(0));

                // 2. VesselAssistant immunity -> allowed for ALL vessel kinds (field-utilities.md section 1)
                foreach (AssistantVesselKind vessel in vessels)
                {
                    var assistantParty = new[]
                    {
                        new PartyUtilityContributor(PartySlotRole.VesselAssistant, vessel, entry.RequiredImmunity),
                    };
                    TerrainAdmissionResult assistantResult = TerrainExposureImmunityMatrix.EvaluateAdmission(
                        entry.TerrainId, TerrainPlanetContext.RandomPlanet, assistantParty, false, false);
                    Assert.That(assistantResult.Status, Is.EqualTo(TerrainAdmissionStatus.AdmittedImmune));
                    Assert.That(assistantResult.ExemptionSource, Is.EqualTo(TerrainExemptionSource.VesselAssistantImmunity));
                    Assert.That(assistantResult.BackgroundExposureWaived, Is.True);
                    Assert.That(assistantResult.DirectHitsStillActive, Is.True);
                }

                // 3. Lead takes priority over VesselAssistant and TrialMaster when multiple are present
                var priorityParty = new[]
                {
                    new PartyUtilityContributor(PartySlotRole.VesselAssistant, AssistantVesselKind.MagicCube, entry.RequiredImmunity),
                    new PartyUtilityContributor(PartySlotRole.Lead, AssistantVesselKind.None, entry.RequiredImmunity),
                };
                TerrainAdmissionResult priorityResult = TerrainExposureImmunityMatrix.EvaluateAdmission(
                    entry.TerrainId, TerrainPlanetContext.RandomPlanet, priorityParty, true, false);
                Assert.That(priorityResult.ExemptionSource, Is.EqualTo(TerrainExemptionSource.LeadImmunity));

                // 4. Active uncompleted trial -> TrialMasterExemption
                TerrainAdmissionResult trialResult = TerrainExposureImmunityMatrix.EvaluateAdmission(
                    entry.TerrainId, TerrainPlanetContext.RandomPlanet, Array.Empty<PartyUtilityContributor>(), true, false);
                Assert.That(trialResult.Status, Is.EqualTo(TerrainAdmissionStatus.AdmittedImmune));
                Assert.That(trialResult.ExemptionSource, Is.EqualTo(TerrainExemptionSource.TrialMasterExemption));
                Assert.That(trialResult.BackgroundExposureWaived, Is.True);

                // 5. Completed trial -> NO exemption (trainer-battles.md repeat encounter rule)
                TerrainAdmissionResult completedRandom = TerrainExposureImmunityMatrix.EvaluateAdmission(
                    entry.TerrainId, TerrainPlanetContext.RandomPlanet, Array.Empty<PartyUtilityContributor>(), true, true);
                Assert.That(completedRandom.Status, Is.EqualTo(TerrainAdmissionStatus.DeniedMissingImmunity));
                Assert.That(completedRandom.ExemptionSource, Is.EqualTo(TerrainExemptionSource.None));
                Assert.That(completedRandom.IsAdmitted, Is.False);

                // 6. Home planet without exemption -> AdmittedWithSoftHazard
                TerrainAdmissionResult homeUnimmune = TerrainExposureImmunityMatrix.EvaluateAdmission(
                    entry.TerrainId, TerrainPlanetContext.HomePlanet, Array.Empty<PartyUtilityContributor>(), false, false);
                Assert.That(homeUnimmune.Status, Is.EqualTo(TerrainAdmissionStatus.AdmittedWithSoftHazard));
                Assert.That(homeUnimmune.IsAdmitted, Is.True);
                Assert.That(homeUnimmune.BackgroundExposureWaived, Is.False);
                Assert.That(homeUnimmune.BackgroundDamagePermillePerTick, Is.EqualTo(entry.ExposedBackgroundDamagePermillePerTick));
                Assert.That(homeUnimmune.BackgroundAilmentPerTick, Is.EqualTo(entry.ExposedBackgroundAilmentPerTick));
            }
        }

        [Test]
        public void Immunity_waives_background_penalties_but_preserves_surface_speed_and_movement_limits()
        {
            // Cave: unimmune suffers 500 permille extra slow, immune recovers to base surface speed (1000).
            TerrainAdmissionResult caveUnimmune = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "cave", TerrainPlanetContext.HomePlanet, Array.Empty<PartyUtilityContributor>(), false, false);
            Assert.That(caveUnimmune.EffectiveSpeedPermille, Is.EqualTo(500));

            var caveImmuneParty = new[]
            {
                new PartyUtilityContributor(PartySlotRole.Lead, AssistantVesselKind.None, FieldUtility.ImmuneCave),
            };
            TerrainAdmissionResult caveImmune = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "cave", TerrainPlanetContext.RandomPlanet, caveImmuneParty, false, false);
            Assert.That(caveImmune.EffectiveSpeedPermille, Is.EqualTo(1000));
            Assert.That(
                TerrainExposureImmunityMatrix.ComputeEffectiveSpeedPermille(800, 500, backgroundExposureWaived: true),
                Is.EqualTo(800));
            Assert.That(
                TerrainExposureImmunityMatrix.ComputeEffectiveSpeedPermille(800, 500, backgroundExposureWaived: false),
                Is.EqualTo(400));

            // Ice cap preserves slippery inertia even when immune.
            var iceParty = new[]
            {
                new PartyUtilityContributor(PartySlotRole.VesselAssistant, AssistantVesselKind.GlassBead, FieldUtility.ImmuneIceCap),
            };
            TerrainAdmissionResult iceImmune = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "ice_cap", TerrainPlanetContext.RandomPlanet, iceParty, false, false);
            Assert.That(iceImmune.ActiveMovementLimits.HasFlag(TerrainMovementLimitFlags.SlipperyInertia), Is.True);

            // Deep sea preserves swim/dive requirements and dungeon no-oxygen flag.
            var seaParty = new[]
            {
                new PartyUtilityContributor(PartySlotRole.Lead, AssistantVesselKind.None, FieldUtility.ImmuneDeepSea),
            };
            TerrainAdmissionResult seaImmune = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "deep_sea", TerrainPlanetContext.RandomPlanet, seaParty, false, false);
            Assert.That(seaImmune.ActiveMovementLimits.HasFlag(TerrainMovementLimitFlags.RequiresSwimOrDive), Is.True);
            Assert.That(seaImmune.ActiveMovementLimits.HasFlag(TerrainMovementLimitFlags.RequiresDiveDepth), Is.True);
            Assert.That(seaImmune.ActiveMovementLimits.HasFlag(TerrainMovementLimitFlags.NoOxygenDrainInDungeon), Is.True);

            // Space preserves fly/levitate orbit requirements and momentum/thrust.
            var spaceParty = new[]
            {
                new PartyUtilityContributor(PartySlotRole.VesselAssistant, AssistantVesselKind.TalismanCard, FieldUtility.ImmuneSpace),
            };
            TerrainAdmissionResult spaceImmune = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "space", TerrainPlanetContext.RandomPlanet, spaceParty, false, false);
            Assert.That(spaceImmune.ActiveMovementLimits.HasFlag(TerrainMovementLimitFlags.RequiresFlyOrLevitate), Is.True);
            Assert.That(spaceImmune.ActiveMovementLimits.HasFlag(TerrainMovementLimitFlags.RequiresLevitateOrbit), Is.True);
            Assert.That(spaceImmune.ActiveMovementLimits.HasFlag(TerrainMovementLimitFlags.MomentumAndThrust), Is.True);

            // Visibility cap clears when immune (labyrinth 12m -> 0 uncapped).
            TerrainAdmissionResult labExposed = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "labyrinth", TerrainPlanetContext.HomePlanet, Array.Empty<PartyUtilityContributor>(), false, false);
            Assert.That(labExposed.EffectiveVisibilityDecimeters, Is.EqualTo(120));
            TerrainAdmissionResult labTrial = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "labyrinth", TerrainPlanetContext.RandomPlanet, Array.Empty<PartyUtilityContributor>(), true, false);
            Assert.That(labTrial.EffectiveVisibilityDecimeters, Is.EqualTo(0));
        }

        [Test]
        public void Ledger_prevents_duplicate_settlement_across_background_and_direct_hit_channels()
        {
            TerrainAdmissionResult homeExposed = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "volcano", TerrainPlanetContext.HomePlanet, Array.Empty<PartyUtilityContributor>(), false, false);

            var ledger = new HazardEventLedger();
            var directHit = new HazardDamageRequest(
                eventId: 1001L,
                targetId: 7,
                channel: HazardEventChannel.DirectHit,
                rawDamagePermille: 120,
                rawAilmentBuildup: 40,
                elementResistancePermille: 250,
                isTargetInvincible: false);

            HazardDamageResolution first = ledger.Resolve(homeExposed, directHit);
            Assert.That(first.Outcome, Is.EqualTo(HazardResolutionOutcome.Applied));
            Assert.That(first.AppliedDamagePermille, Is.EqualTo(90));
            Assert.That(first.AppliedAilmentBuildup, Is.EqualTo(40));

            // Attempt to also bill the same logical event as BackgroundExposure -> suppressed!
            var duplicateBackground = new HazardDamageRequest(
                eventId: 1001L,
                targetId: 7,
                channel: HazardEventChannel.BackgroundExposure,
                rawDamagePermille: 20,
                rawAilmentBuildup: 35,
                elementResistancePermille: 0,
                isTargetInvincible: false);

            HazardDamageResolution second = ledger.Resolve(homeExposed, duplicateBackground);
            Assert.That(second.Outcome, Is.EqualTo(HazardResolutionOutcome.SuppressedDuplicate));
            Assert.That(second.AppliedDamagePermille, Is.EqualTo(0));
            Assert.That(second.AppliedAilmentBuildup, Is.EqualTo(0));
            Assert.That(ledger.SettledCount, Is.EqualTo(1));
            Assert.That(ledger.TryGetSettledChannel(first.Key, out HazardEventChannel channel), Is.True);
            Assert.That(channel, Is.EqualTo(HazardEventChannel.DirectHit));

            // Different target id with same event id settles independently.
            var otherTarget = new HazardDamageRequest(
                eventId: 1001L,
                targetId: 8,
                channel: HazardEventChannel.DirectHit,
                rawDamagePermille: 120,
                rawAilmentBuildup: 40,
                elementResistancePermille: 0,
                isTargetInvincible: false);
            HazardDamageResolution other = ledger.Resolve(homeExposed, otherTarget);
            Assert.That(other.Outcome, Is.EqualTo(HazardResolutionOutcome.Applied));
            Assert.That(other.AppliedDamagePermille, Is.EqualTo(120));
            Assert.That(ledger.SettledCount, Is.EqualTo(2));

            ledger.Clear();
            Assert.That(ledger.SettledCount, Is.EqualTo(0));
        }

        [Test]
        public void Direct_hit_respects_resistance_and_invincibility_even_when_terrain_immune()
        {
            var volcanoParty = new[]
            {
                new PartyUtilityContributor(PartySlotRole.Lead, AssistantVesselKind.None, FieldUtility.ImmuneVolcano),
            };
            TerrainAdmissionResult volcanoImmune = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "volcano", TerrainPlanetContext.RandomPlanet, volcanoParty, false, false);

            // Background exposure is waived by terrain immunity.
            var bgReq = new HazardDamageRequest(2001L, 1, HazardEventChannel.BackgroundExposure, 20, 35, 0, false);
            HazardDamageResolution bgRes = TerrainExposureImmunityMatrix.ResolveEvent(volcanoImmune, bgReq);
            Assert.That(bgRes.Outcome, Is.EqualTo(HazardResolutionOutcome.WaivedByExemption));
            Assert.That(bgRes.AppliedDamagePermille, Is.EqualTo(0));
            Assert.That(bgRes.AppliedAilmentBuildup, Is.EqualTo(0));

            // Direct hit still applies and scales deterministically by elemental resistance (clamped to -1000..1000).
            var hitReq = new HazardDamageRequest(2002L, 1, HazardEventChannel.DirectHit, 100, 20, -250, false);
            HazardDamageResolution hitRes = TerrainExposureImmunityMatrix.ResolveEvent(volcanoImmune, hitReq);
            Assert.That(hitRes.Outcome, Is.EqualTo(HazardResolutionOutcome.Applied));
            Assert.That(hitRes.AppliedDamagePermille, Is.EqualTo(125));
            Assert.That(hitRes.AppliedAilmentBuildup, Is.EqualTo(20));

            // 1000 resistance reduces direct hit damage to 0; >1000 clamps at 1000.
            Assert.That(TerrainExposureImmunityMatrix.ApplyElementResistancePermille(100, 1500), Is.EqualTo(0));
            Assert.That(TerrainExposureImmunityMatrix.ApplyElementResistancePermille(100, -1500), Is.EqualTo(200));

            // Combat invincibility negates direct hit damage and ailment.
            var invReq = new HazardDamageRequest(2003L, 1, HazardEventChannel.MechanicalImpact, 100, 20, 0, true);
            HazardDamageResolution invRes = TerrainExposureImmunityMatrix.ResolveEvent(volcanoImmune, invReq);
            Assert.That(invRes.Outcome, Is.EqualTo(HazardResolutionOutcome.NegatedByInvincibility));
            Assert.That(invRes.AppliedDamagePermille, Is.EqualTo(0));
            Assert.That(invRes.AppliedAilmentBuildup, Is.EqualTo(0));
        }

        [Test]
        public void Unknown_terrain_and_null_contributors_are_handled_safely()
        {
            TerrainAdmissionResult unknown = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "grassland", TerrainPlanetContext.RandomPlanet, Array.Empty<PartyUtilityContributor>(), false, false);
            Assert.That(unknown.Status, Is.EqualTo(TerrainAdmissionStatus.UnknownTerrain));
            Assert.That(unknown.IsAdmitted, Is.False);

            Assert.Throws<ContractException>(() =>
                TerrainExposureImmunityMatrix.EvaluateAdmission("volcano", TerrainPlanetContext.RandomPlanet, null, false, false));
        }


        [Test]
        public void Ledger_allows_direct_hit_after_waived_background_exposure_with_same_key()
        {
            var contributors = new[] { new PartyUtilityContributor(PartySlotRole.Lead, AssistantVesselKind.None, FieldUtility.ImmuneVolcano) };
            TerrainAdmissionResult admission = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "volcano", TerrainPlanetContext.RandomPlanet, contributors, false, false);
            var ledger = new HazardEventLedger();

            var bgReq = new HazardDamageRequest(404L, 7, HazardEventChannel.BackgroundExposure, 100, 20, 0, false);
            HazardDamageResolution bgRes = ledger.Resolve(admission, bgReq);
            Assert.That(bgRes.Outcome, Is.EqualTo(HazardResolutionOutcome.WaivedByExemption));

            var directReq = new HazardDamageRequest(404L, 7, HazardEventChannel.DirectHit, 250, 40, 0, false);
            HazardDamageResolution directRes = ledger.Resolve(admission, directReq);
            Assert.That(directRes.Outcome, Is.EqualTo(HazardResolutionOutcome.Applied));
            Assert.That(directRes.AppliedDamagePermille, Is.EqualTo(250));

            HazardDamageResolution dupRes = ledger.Resolve(admission, directReq);
            Assert.That(dupRes.Outcome, Is.EqualTo(HazardResolutionOutcome.SuppressedDuplicate));
        }
    }
}
