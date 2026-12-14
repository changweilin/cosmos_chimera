using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Lobby.Tests
{
    public sealed class HomesteadAccessControlTests
    {
        [Test]
        public void Role_matrix_enforces_four_tiers_across_all_six_operations()
        {
            var policy = new HomesteadAccessPolicy(
                homesteadId: 1,
                ownerPlayerId: "owner_1",
                visitMode: HomesteadVisitMode.WhitelistOnly,
                maxConcurrentVisitors: 3);

            policy.SetMemberRole("owner_1", "builder_1", HomesteadAccessRole.CoBuilder);
            policy.SetMemberRole("owner_1", "visitor_1", HomesteadAccessRole.Visitor);
            policy.SetMemberRole("owner_1", "griefer_1", HomesteadAccessRole.Blocked);

            // Owner has full access to all 6 operations
            var demolishCtx = new HomesteadDemolishContext(10, "house", "owner_1", isCompletedBuilding: true, currentTick: 100L);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "owner_1", HomesteadOperation.Place).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "owner_1", HomesteadOperation.Demolish, demolishCtx).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "owner_1", HomesteadOperation.Move).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "owner_1", HomesteadOperation.Interact).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "owner_1", HomesteadOperation.AssignCreature).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "owner_1", HomesteadOperation.Harvest).Allowed, Is.True);

            // CoBuilder default: Place, Move, Interact allowed; Demolish, Harvest, AssignCreature disabled by default
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "builder_1", HomesteadOperation.Place).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "builder_1", HomesteadOperation.Move).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "builder_1", HomesteadOperation.Interact).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "builder_1", HomesteadOperation.Harvest).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.CoBuilderHarvestDisabled));
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "builder_1", HomesteadOperation.AssignCreature).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.CoBuilderAssignCreatureDisabled));
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "builder_1", HomesteadOperation.Demolish, demolishCtx).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.CoBuilderDemolishDisabled));

            // CoBuilder with delegated Harvest and AssignCreature enabled
            policy.ConfigureCoBuilderPermissions(
                "owner_1",
                allowCoBuilderDemolish: false,
                allowCoBuilderDemolishOwnerItems: false,
                requireDemolishConfirmationForCoBuilder: true,
                protectCompletedBuildingsFromCoBuilder: true,
                allowCoBuilderHarvest: true,
                allowCoBuilderAssignCreature: true);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "builder_1", HomesteadOperation.Harvest).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "builder_1", HomesteadOperation.AssignCreature).Allowed, Is.True);

            // Visitor: Interact allowed; all other 5 operations denied with InsufficientRole
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "visitor_1", HomesteadOperation.Interact).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "visitor_1", HomesteadOperation.Place).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.InsufficientRole));
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "visitor_1", HomesteadOperation.Move).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.InsufficientRole));
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "visitor_1", HomesteadOperation.Harvest).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.InsufficientRole));
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "visitor_1", HomesteadOperation.AssignCreature).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.InsufficientRole));
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "visitor_1", HomesteadOperation.Demolish, demolishCtx).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.InsufficientRole));

            // Blocked: denied across every operation with PlayerBlocked
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "griefer_1", HomesteadOperation.Interact).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.PlayerBlocked));
            Assert.That(HomesteadAccessControlRules.EvaluateOperation(policy, "griefer_1", HomesteadOperation.Place).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.PlayerBlocked));
        }

        [Test]
        public void Privilege_escalation_and_unauthorized_policy_mutations_are_rejected()
        {
            var policy = new HomesteadAccessPolicy(
                homesteadId: 2,
                ownerPlayerId: "owner_1",
                visitMode: HomesteadVisitMode.WhitelistOnly,
                maxConcurrentVisitors: 3);
            policy.SetMemberRole("owner_1", "builder_1", HomesteadAccessRole.CoBuilder);

            // Non-owner cannot mutate ACL or policy settings
            Assert.Throws<ContractException>(() =>
                policy.SetMemberRole("builder_1", "visitor_2", HomesteadAccessRole.CoBuilder));
            Assert.Throws<ContractException>(() =>
                policy.ConfigureVisitPolicy("builder_1", HomesteadVisitMode.OpenToRoom, 3));
            Assert.Throws<ContractException>(() =>
                policy.ConfigureCoBuilderPermissions("builder_1", true, true, false, false, true, true));
            Assert.Throws<ContractException>(() =>
                policy.RemoveMember("builder_1", "builder_1"));

            // Owner cannot assign Owner role via member table or overwrite self
            Assert.Throws<ContractException>(() =>
                policy.SetMemberRole("owner_1", "builder_1", HomesteadAccessRole.Owner));
            Assert.Throws<ContractException>(() =>
                policy.SetMemberRole("owner_1", "owner_1", HomesteadAccessRole.Blocked));

            // Non-owner Demolish without context is rejected as InvalidRequest
            HomesteadAccessDecision missingCtx = HomesteadAccessControlRules.EvaluateOperation(
                policy, "builder_1", HomesteadOperation.Demolish);
            Assert.That(missingCtx.Allowed, Is.False);
            Assert.That(missingCtx.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.InvalidRequest));
        }

        [Test]
        public void Visit_admission_enforces_whitelist_blocklist_owner_only_and_visitor_cap()
        {
            var policy = HomesteadAccessPolicy.CreateSinglePlayerDefault(1, "owner_1");
            policy.SetMemberRole("owner_1", "friend_a", HomesteadAccessRole.Visitor);
            policy.SetMemberRole("owner_1", "friend_b", HomesteadAccessRole.CoBuilder);
            policy.SetMemberRole("owner_1", "blocked_x", HomesteadAccessRole.Blocked);

            // OwnerOnly rejects even listed friends, but admits owner
            Assert.That(HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "owner_1", null).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "friend_a", null).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.OwnerOnlyMode));

            // Switch to WhitelistOnly with cap = 2
            policy.ConfigureVisitPolicy("owner_1", HomesteadVisitMode.WhitelistOnly, maxConcurrentVisitors: 2);
            Assert.That(HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "stranger_1", Array.Empty<string>()).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.NotWhitelisted));
            Assert.That(HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "blocked_x", Array.Empty<string>()).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.PlayerBlocked));
            Assert.That(HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "friend_a", Array.Empty<string>()).Allowed, Is.True);

            // Cap reached with 2 active visitors: new whitelisted peer denied, owner and already-active peer still admitted
            var activeAtCap = new[] { "owner_1", "friend_a", "friend_c" };
            policy.SetMemberRole("owner_1", "friend_c", HomesteadAccessRole.Visitor);

            Assert.That(HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "friend_b", activeAtCap).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.VisitorCapReached));
            Assert.That(HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "friend_a", activeAtCap).Allowed, Is.True);
            Assert.That(HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "owner_1", activeAtCap).Allowed, Is.True);

            // OpenToRoom admits unknown players as Visitor, but still enforces blocklist and cap
            policy.ConfigureVisitPolicy("owner_1", HomesteadVisitMode.OpenToRoom, maxConcurrentVisitors: 2);
            HomesteadAccessDecision openGuest = HomesteadAccessControlRules.EvaluateVisitAdmission(
                policy, "stranger_1", new[] { "friend_a" });
            Assert.That(openGuest.Allowed, Is.True);
            Assert.That(openGuest.EffectiveRole, Is.EqualTo(HomesteadAccessRole.Visitor));
            Assert.That(HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "blocked_x", new[] { "friend_a" }).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.PlayerBlocked));
            Assert.That(HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "stranger_1", activeAtCap).DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.VisitorCapReached));
        }

        [Test]
        public void Anti_grief_demolish_protection_and_two_step_confirmation_lock_work_end_to_end()
        {
            var policy = new HomesteadAccessPolicy(
                homesteadId: 3,
                ownerPlayerId: "owner_1",
                visitMode: HomesteadVisitMode.WhitelistOnly,
                maxConcurrentVisitors: 3,
                allowCoBuilderDemolish: true,
                allowCoBuilderDemolishOwnerItems: false,
                requireDemolishConfirmationForCoBuilder: true,
                protectCompletedBuildingsFromCoBuilder: true);
            policy.SetMemberRole("owner_1", "builder_1", HomesteadAccessRole.CoBuilder);
            var audit = new HomesteadDemolishAuditLog(maxEntries: 8);

            // 1. Completed building is protected from CoBuilder even if CoBuilder placed it
            var completedBldg = new HomesteadDemolishContext(
                placementId: 101,
                catalogId: "workshop",
                itemOwnerPlayerId: "builder_1",
                isCompletedBuilding: true,
                currentTick: 500L);
            HomesteadAccessDecision d1 = HomesteadAccessControlRules.EvaluateDemolish(policy, "builder_1", completedBldg, audit);
            Assert.That(d1.Allowed, Is.False);
            Assert.That(d1.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.ProtectedCompletedBuilding));

            // 2. Owner-placed object cannot be demolished by CoBuilder when AllowCoBuilderDemolishOwnerItems is false
            var ownerProp = new HomesteadDemolishContext(
                placementId: 102,
                catalogId: "lantern",
                itemOwnerPlayerId: "owner_1",
                isCompletedBuilding: false,
                currentTick: 510L);
            HomesteadAccessDecision d2 = HomesteadAccessControlRules.EvaluateDemolish(policy, "builder_1", ownerProp, audit);
            Assert.That(d2.Allowed, Is.False);
            Assert.That(d2.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.CannotDemolishOwnerStructure));

            // 3. CoBuilder's own object without confirmation lock -> DemolishConfirmationRequired
            var ownPropNoConfirm = new HomesteadDemolishContext(
                placementId: 103,
                catalogId: "barrel",
                itemOwnerPlayerId: "builder_1",
                isCompletedBuilding: false,
                currentTick: 520L);
            HomesteadAccessDecision d3 = HomesteadAccessControlRules.EvaluateDemolish(policy, "builder_1", ownPropNoConfirm, audit);
            Assert.That(d3.Allowed, Is.False);
            Assert.That(d3.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.DemolishConfirmationRequired));

            // 4. Expired confirmation lock -> DemolishConfirmationExpired
            HomesteadDemolishConfirmation expiredToken = HomesteadAccessControlRules.IssueDemolishConfirmation(
                placementId: 103,
                actorPlayerId: "builder_1",
                targetCatalogId: "barrel",
                currentTick: 100L,
                windowTicks: 50L);
            var ownPropExpired = new HomesteadDemolishContext(
                placementId: 103,
                catalogId: "barrel",
                itemOwnerPlayerId: "builder_1",
                isCompletedBuilding: false,
                currentTick: 530L,
                confirmation: expiredToken);
            HomesteadAccessDecision d4 = HomesteadAccessControlRules.EvaluateDemolish(policy, "builder_1", ownPropExpired, audit);
            Assert.That(d4.Allowed, Is.False);
            Assert.That(d4.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.DemolishConfirmationExpired));

            // 5. Valid confirmation lock -> Allowed and audited with WasConfirmed == true
            HomesteadDemolishConfirmation validToken = HomesteadAccessControlRules.IssueDemolishConfirmation(
                placementId: 103,
                actorPlayerId: "builder_1",
                targetCatalogId: "barrel",
                currentTick: 540L,
                windowTicks: 100L);
            var ownPropConfirmed = new HomesteadDemolishContext(
                placementId: 103,
                catalogId: "barrel",
                itemOwnerPlayerId: "builder_1",
                isCompletedBuilding: false,
                currentTick: 580L,
                confirmation: validToken);
            HomesteadAccessDecision d5 = HomesteadAccessControlRules.EvaluateDemolish(policy, "builder_1", ownPropConfirmed, audit);
            Assert.That(d5.Allowed, Is.True);
            Assert.That(d5.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.None));

            // Verify audit log recorded all 5 attempts in order
            Assert.That(audit.Count, Is.EqualTo(5));
            Assert.That(audit.TotalRecordedCount, Is.EqualTo(5L));
            Assert.That(audit.CountDeniedByActor("builder_1"), Is.EqualTo(4));
            IReadOnlyList<HomesteadDemolishAuditEntry> recent = audit.GetRecentEntries(2);
            Assert.That(recent.Count, Is.EqualTo(2));
            Assert.That(recent[0].SequenceId, Is.EqualTo(5L));
            Assert.That(recent[0].Allowed, Is.True);
            Assert.That(recent[0].WasConfirmed, Is.True);
            Assert.That(recent[1].SequenceId, Is.EqualTo(4L));
            Assert.That(recent[1].DenyReason, Is.EqualTo(HomesteadAccessDenyReason.DemolishConfirmationExpired));
        }

        [Test]
        public void Audit_log_evicts_oldest_entries_when_capacity_exceeded()
        {
            var policy = new HomesteadAccessPolicy(1, "owner_1", HomesteadVisitMode.WhitelistOnly, 3);
            policy.SetMemberRole("owner_1", "visitor_1", HomesteadAccessRole.Visitor);
            var audit = new HomesteadDemolishAuditLog(maxEntries: 3);

            for (int i = 1; i <= 5; i++)
            {
                var ctx = new HomesteadDemolishContext(i, "crate", "owner_1", false, i * 10L);
                HomesteadAccessControlRules.EvaluateDemolish(policy, "visitor_1", ctx, audit);
            }

            Assert.That(audit.Count, Is.EqualTo(3));
            Assert.That(audit.TotalRecordedCount, Is.EqualTo(5L));
            Assert.That(audit.Entries[0].SequenceId, Is.EqualTo(3L));
            Assert.That(audit.Entries[2].SequenceId, Is.EqualTo(5L));
        }

        [Test]
        public void LobbySave_adapter_falls_back_safely_on_legacy_saves_and_round_trips_acl_data()
        {
            // 1. Null DTO -> single-player OwnerOnly fallback
            HomesteadAccessPolicy fromNull = HomesteadAccessSaveAdapter.FromDtoOrDefault(
                null, fallbackHomesteadId: 7, fallbackOwnerPlayerId: "solo_hero", out HomesteadDemolishAuditLog nullAudit);
            Assert.That(fromNull.HomesteadId, Is.EqualTo(7));
            Assert.That(fromNull.OwnerPlayerId, Is.EqualTo("solo_hero"));
            Assert.That(fromNull.VisitMode, Is.EqualTo(HomesteadVisitMode.OwnerOnly));
            Assert.That(fromNull.MaxConcurrentVisitors, Is.EqualTo(0));
            Assert.That(fromNull.Members.Count, Is.EqualTo(0));
            Assert.That(nullAudit.Count, Is.EqualTo(0));

            // 2. Legacy LobbySave Homestead JSON lacking access_control fields -> OwnerOnly fallback
            const string legacyHomesteadJson =
                "{\"homestead_id\":2,\"display_name\":\"Verdant Haven\",\"seed\":999,\"planet_type_id\":\"verdant_planet\"}";
            HomesteadAccessPolicy fromLegacyJson = HomesteadAccessSaveAdapter.DeserializePolicyOrLegacyDefault(
                legacyHomesteadJson, fallbackHomesteadId: 2, fallbackOwnerPlayerId: "solo_hero", out HomesteadDemolishAuditLog legacyAudit);
            Assert.That(fromLegacyJson.HomesteadId, Is.EqualTo(2));
            Assert.That(fromLegacyJson.OwnerPlayerId, Is.EqualTo("solo_hero"));
            Assert.That(fromLegacyJson.VisitMode, Is.EqualTo(HomesteadVisitMode.OwnerOnly));
            Assert.That(fromLegacyJson.AllowCoBuilderDemolish, Is.False);
            Assert.That(fromLegacyJson.ProtectCompletedBuildingsFromCoBuilder, Is.True);
            Assert.That(legacyAudit.Count, Is.EqualTo(0));

            // 3. Full policy + audit log JSON round-trip
            var livePolicy = new HomesteadAccessPolicy(
                homesteadId: 3,
                ownerPlayerId: "host_alpha",
                visitMode: HomesteadVisitMode.WhitelistOnly,
                maxConcurrentVisitors: 3,
                allowCoBuilderDemolish: true,
                allowCoBuilderDemolishOwnerItems: false,
                requireDemolishConfirmationForCoBuilder: true,
                protectCompletedBuildingsFromCoBuilder: true,
                allowCoBuilderHarvest: true,
                allowCoBuilderAssignCreature: false);
            livePolicy.SetMemberRole("host_alpha", "coop_beta", HomesteadAccessRole.CoBuilder);
            livePolicy.SetMemberRole("host_alpha", "guest_gamma", HomesteadAccessRole.Visitor);
            livePolicy.SetMemberRole("host_alpha", "banned_delta", HomesteadAccessRole.Blocked);

            var liveAudit = new HomesteadDemolishAuditLog();
            var ctx = new HomesteadDemolishContext(42, "shrine", "host_alpha", isCompletedBuilding: true, currentTick: 900L);
            HomesteadAccessControlRules.EvaluateDemolish(livePolicy, "coop_beta", ctx, liveAudit);

            string json = HomesteadAccessSaveAdapter.SerializePolicyToJson(livePolicy, liveAudit);
            HomesteadAccessPolicy restored = HomesteadAccessSaveAdapter.DeserializePolicyOrLegacyDefault(
                json, fallbackHomesteadId: 99, fallbackOwnerPlayerId: "fallback_unused", out HomesteadDemolishAuditLog restoredAudit);

            Assert.That(restored.HomesteadId, Is.EqualTo(3));
            Assert.That(restored.OwnerPlayerId, Is.EqualTo("host_alpha"));
            Assert.That(restored.VisitMode, Is.EqualTo(HomesteadVisitMode.WhitelistOnly));
            Assert.That(restored.MaxConcurrentVisitors, Is.EqualTo(3));
            Assert.That(restored.AllowCoBuilderDemolish, Is.True);
            Assert.That(restored.AllowCoBuilderHarvest, Is.True);
            Assert.That(restored.AllowCoBuilderAssignCreature, Is.False);
            Assert.That(restored.Members.Count, Is.EqualTo(3));
            Assert.That(HomesteadAccessControlRules.ResolveEffectiveRole(restored, "coop_beta"),
                Is.EqualTo(HomesteadAccessRole.CoBuilder));
            Assert.That(HomesteadAccessControlRules.ResolveEffectiveRole(restored, "banned_delta"),
                Is.EqualTo(HomesteadAccessRole.Blocked));
            Assert.That(restoredAudit.Count, Is.EqualTo(1));
            Assert.That(restoredAudit.Entries[0].PlacementId, Is.EqualTo(42));
            Assert.That(restoredAudit.Entries[0].DenyReason,
                Is.EqualTo(HomesteadAccessDenyReason.ProtectedCompletedBuilding));

            // 4. Future unsupported schema version throws InvalidOperationException
            var futureDto = new HomesteadAccessPolicyDto
            {
                schema_version = HomesteadAccessSaveAdapter.CurrentSchemaVersion + 10,
                homestead_id = 3,
                owner_player_id = "host_alpha",
            };
            Assert.Throws<InvalidOperationException>(() =>
                HomesteadAccessSaveAdapter.FromDtoOrDefault(futureDto, 3, "host_alpha", out _));
        }

        [Test]
        public void HomesteadRules_bridge_combines_acl_gate_with_spatial_placement_validation()
        {
            HomesteadAccessPolicy policy = HomesteadSlotPolicy.CreateDefaultAccessPolicy(1, "owner_1");
            policy.ConfigureVisitPolicy("owner_1", HomesteadVisitMode.WhitelistOnly, 3);
            policy.SetMemberRole("owner_1", "builder_1", HomesteadAccessRole.CoBuilder);
            policy.SetMemberRole("owner_1", "visitor_1", HomesteadAccessRole.Visitor);

            const float radius = 640f;
            float3 northPole = new float3(0f, 1f, 0f);
            float3 far = math.normalize(new float3(10f / radius, 1f, 0f));
            var existing = new List<(float3 Dir, bool IsBuilding)> { (northPole, true) };

            // Visitor rejected by ACL before spatial check
            HomesteadAuthorizedPlacementOutcome visitorAttempt = HomesteadPlacementRules.ValidateAuthorizedPlacement(
                policy, "visitor_1", far, 1f, 0f, radius, isBuilding: true, existing, maxItems: 10);
            Assert.That(visitorAttempt.CanPlace, Is.False);
            Assert.That(visitorAttempt.AccessDecision.Allowed, Is.False);
            Assert.That(visitorAttempt.AccessDecision.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.InsufficientRole));

            // CoBuilder passes ACL and spatial placement
            HomesteadAuthorizedPlacementOutcome builderOk = HomesteadPlacementRules.ValidateAuthorizedPlacement(
                policy, "builder_1", far, 1f, 0f, radius, isBuilding: true, existing, maxItems: 10);
            Assert.That(builderOk.CanPlace, Is.True);
            Assert.That(builderOk.PlacementResult, Is.EqualTo(PlacementValidationResult.Ok));

            // CoBuilder passes ACL but fails spatial underwater check
            HomesteadAuthorizedPlacementOutcome builderUnderwater = HomesteadPlacementRules.ValidateAuthorizedPlacement(
                policy, "builder_1", far, -2f, 0f, radius, isBuilding: true, existing, maxItems: 10);
            Assert.That(builderUnderwater.CanPlace, Is.False);
            Assert.That(builderUnderwater.AccessDecision.Allowed, Is.True);
            Assert.That(builderUnderwater.PlacementResult, Is.EqualTo(PlacementValidationResult.Underwater));
        }
    }
}
