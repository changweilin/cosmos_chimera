using Cosmimera.Bootstrap.Demo;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using NUnit.Framework;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class HomesteadMultiplayerAclTests
    {
        private static HomesteadPlanet MakeHomestead() =>
            new HomesteadPlanet(1, "Eden", 2026UL, "verdant_planet", PlanetSize.Asteroid, CreatureStage.Adult, Element.Wood, 101);

        [Test]
        public void Homestead_ACL_persists_through_LobbySave_and_enforces_multiplayer_boundaries()
        {
            var policy = new HomesteadAccessPolicy(
                homesteadId: 1,
                ownerPlayerId: "local_owner",
                visitMode: HomesteadVisitMode.WhitelistOnly,
                maxConcurrentVisitors: 3,
                allowCoBuilderDemolish: false,
                allowCoBuilderDemolishOwnerItems: false,
                requireDemolishConfirmationForCoBuilder: true,
                protectCompletedBuildingsFromCoBuilder: true,
                allowCoBuilderHarvest: false,
                allowCoBuilderAssignCreature: false);
            policy.SetMemberRole("local_owner", "peer_2", HomesteadAccessRole.CoBuilder);
            policy.SetMemberRole("local_owner", "peer_3", HomesteadAccessRole.Visitor);
            policy.SetMemberRole("local_owner", "peer_4", HomesteadAccessRole.Blocked);

            HomesteadPlanet h = MakeHomestead();
            h.SetAccessControlJson(HomesteadAccessSaveAdapter.SerializePolicyToJson(policy));

            // Clone preserves ACL JSON.
            HomesteadPlanet cloned = h.Clone();
            Assert.That(cloned.AccessControlJson, Is.EqualTo(h.AccessControlJson));

            // Owner allowed to place & demolish.
            Assert.That(RunSession.EvaluateHomesteadOperation(cloned, "local_owner", HomesteadOperation.Place).Allowed, Is.True);

            // CoBuilder allowed to place, denied demolish (anti-grief) with audit log persisted.
            Assert.That(RunSession.EvaluateHomesteadOperation(cloned, "peer_2", HomesteadOperation.Place).Allowed, Is.True);
            var demolishCtx = new HomesteadDemolishContext(1, "camp_hub", "local_owner", isCompletedBuilding: true, currentTick: 50);
            HomesteadAccessDecision cbDemolish = RunSession.EvaluateHomesteadOperation(cloned, "peer_2", HomesteadOperation.Demolish, demolishCtx);
            Assert.That(cbDemolish.Allowed, Is.False);
            Assert.That(cbDemolish.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.CoBuilderDemolishDisabled));

            // Visitor can interact, cannot place.
            Assert.That(RunSession.EvaluateHomesteadOperation(cloned, "peer_3", HomesteadOperation.Interact).Allowed, Is.True);
            HomesteadAccessDecision vPlace = RunSession.EvaluateHomesteadOperation(cloned, "peer_3", HomesteadOperation.Place);
            Assert.That(vPlace.Allowed, Is.False);
            Assert.That(vPlace.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.InsufficientRole));

            // Blocked peer denied everything.
            HomesteadAccessDecision bInteract = RunSession.EvaluateHomesteadOperation(cloned, "peer_4", HomesteadOperation.Interact);
            Assert.That(bInteract.Allowed, Is.False);
            Assert.That(bInteract.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.PlayerBlocked));

            // Audit log entry was persisted into AccessControlJson.
            HomesteadAccessSaveAdapter.DeserializePolicyOrLegacyDefault(cloned.AccessControlJson, 1, "local_owner", out HomesteadDemolishAuditLog log);
            Assert.That(log.Count, Is.EqualTo(1));
            Assert.That(log.Entries[0].ActorPlayerId, Is.EqualTo("peer_2"));
            Assert.That(log.Entries[0].Allowed, Is.False);
        }

        [Test]
        public void Legacy_homestead_without_ACL_json_defaults_to_OwnerOnly()
        {
            HomesteadPlanet legacy = MakeHomestead();
            Assert.That(legacy.AccessControlJson, Is.Empty);
            Assert.That(RunSession.EvaluateHomesteadOperation(legacy, "local_owner", HomesteadOperation.Place).Allowed, Is.True);
            HomesteadAccessDecision peerDecision = RunSession.EvaluateHomesteadOperation(legacy, "peer_2", HomesteadOperation.Interact);
            Assert.That(peerDecision.Allowed, Is.False);
            Assert.That(peerDecision.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.OwnerOnlyMode));
        }
    }
}
