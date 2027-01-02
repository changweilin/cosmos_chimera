using System;
using System.Collections.Generic;
using Cosmimera.Capture;
using Cosmimera.Codex;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private void BeginCombat()
        {
            _appeared.Clear();
            _team.BeginCombat();
            for (int i = 0; i < _team.Pool.Count; i++)
            {
                int id = _team.Pool[i];
                if (_encounter.Units[id].Combatant.IsFainted && !_team.IsRetired(id))
                {
                    _team.Faint(id);
                    if (_encounter.Units[id].Fielded)
                    {
                        _encounter.Unfield(id);
                    }
                }
            }
            _returnedToPlayer = false;
            UpdateDirectControlState();
            // REQ: lobby-meta.md#孵蛋進度 (Q-M3): each battle (one BeginCombat) advances incubating eggs.
            _outcome.EggProgressPpm += EggProgress.Battles(1, EggHatchConfig, _utilityModifiers.HasEggHatchBoost);
        }

        private void RecordAppearances()
        {
            float3 player = PlayerPosition();
            foreach (KeyValuePair<int, WildInfo> wild in _wild)
            {
                EncounterUnit unit = _encounter.Units[wild.Key];
                if (!wild.Value.Gone && unit.IsActive && !_codexEncountered.Contains(wild.Key) &&
                    math.distancesq(unit.Position, player) <= Encounter.DisengageRadiusM * Encounter.DisengageRadiusM)
                {
                    _outcome.Codex.Record(CodexEvent.Encounter, unit.Def.Id);
                    _codexEncountered.Add(wild.Key);
                }
            }
            if (_team == null || !_team.InCombat)
            {
                return;
            }

            foreach (int id in _team.Active)
            {
                _appeared.Add(id);
            }
        }

        private void Reward(XpSource source, int level, bool elite, HashSet<int> appeared)
        {
            int pool = _progression.SourceXp(source, level, elite);
            if (_utilityModifiers.HasMentorTrain)
            {
                int bonusPct = _utilityModifiers.MentorTrainXpBonusPercentValue > 0
                    ? _utilityModifiers.MentorTrainXpBonusPercentValue
                    : FieldUtilityRules.MentorTrainXpBonusPercent;
                pool = (int)Math.Min(int.MaxValue, (long)pool * (100 + bonusPct) / 100L);
            }
            var recipients = new List<XpRecipient>(_partyUnits.Count);
            for (int i = 0; i < _partyUnits.Count; i++)
            {
                int unit = _partyUnits[i];
                recipients.Add(new XpRecipient(_setup.PartyIds[i], _partyExp[i], _encounter.Units[unit].Combatant.IsFainted,
                    appeared.Contains(unit), -1));
            }

            var subIds = new List<int>();
            if (_setup.Partners != null)
            {
                for (int i = 0; i < _setup.PartyIds.Count; i++)
                {
                    foreach (int sub in _setup.Partners.SubsOf(_setup.PartyIds[i]))
                    {
                        subIds.Add(sub);
                        bool subFainted = _carriedHpBySaveId.TryGetValue(sub, out int subHp) && subHp <= 0;
                        recipients.Add(new XpRecipient(sub, _outcome.PartnerExp[sub], subFainted, false, i));
                    }
                }
            }
            XpSettlement settled = _progression.Settle(pool, recipients);
            for (int i = 0; i < subIds.Count; i++) _outcome.PartnerExp[subIds[i]] += settled.Paid[_partyUnits.Count + i];
            for (int i = 0; i < _partyUnits.Count; i++)
            {
                int before = _progression.LevelOf(_partyExp[i]);
                _partyExp[i] += settled.Paid[i];
                // REQ: level-progression.md#玩家等級 — the player earns what the mains actually gained (after the LV100
                // cap), sidekicks excluded. Long sum: six mains near the cap can pass Int32 before the clamp.
                _playerExp = (int)Math.Min((long)_playerExp + settled.Paid[i], _progression.PlayerMaxExp);
                int after = _progression.LevelOf(_partyExp[i]);
                if (after > before)
                {
                    // Q-C31: the stats change when this battle ends (ApplyLevelUps), not mid-fight.
                    Toast(_copy.Ui("ui.hud.level_up").Replace("{name}", _copy.Name(_encounter.Units[_partyUnits[i]].Def.Id))
                        .Replace("{level}", after.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
            }
        }

        // REQ: Q-C31 (2026-11-09) — growth applies once the battle is over; a creature that fainted stays at its level
        // for this run (it is not revived, D0-R1), but its XP still reaches the save.
        private void ApplyLevelUps()
        {
            if (_team == null || _team.InCombat)
            {
                return;
            }

            for (int i = 0; i < _partyUnits.Count; i++)
            {
                EncounterUnit u = _encounter.Units[_partyUnits[i]];
                int level = _progression.LevelOf(_partyExp[i]);
                if (level > u.Level && !u.Combatant.IsFainted)
                {
                    _encounter.SetLevel(u.Id, level);
                }
            }
        }

        // REQ: level-progression.md#獎勵量 — each genuinely completed step pays once at its region's normal wild level;
        // the chain bonus needs every step earned, so a boss shortcut that skips steps pays neither for them.
        // Q-C31 (2026-11-09): quest XP is split by the same appearance record as the battle event that completed the step.
        private void PayQuest(HashSet<int> appeared)
        {
            bool all = true;
            for (int i = 0; i < _plan.Quest.Count; i++)
            {
                if (!_quest.IsEarned(i))
                {
                    all = false;
                    continue;
                }

                if (!_questPaid[i])
                {
                    _questPaid[i] = true;
                    int tier = _plan.Regions[_plan.Quest[i].Region].Tier;
                    Reward(XpSource.QuestStep, _progression.WildLevel(D0Difficulty, tier, SpawnRole.Normal), false,
                        RecordFor(_plan.Quest[i], appeared));
                }
            }

            if (all && !_chainPaid)
            {
                _chainPaid = true;
                int bossUnit = BossUnit();
                int rewardLevel = bossUnit >= 0 && _wild.TryGetValue(bossUnit, out WildInfo bossInfo)
                    ? bossInfo.Level
                    : _progression.WildLevel(D0Difficulty, _plan.Regions[_plan.BossRegion].Tier, SpawnRole.Boss);
                Reward(XpSource.QuestChain, rewardLevel, false, appeared);
            }
        }

        // SOL P2-12 R3-03: an elite step credited late (Q-E1 pre-credit) belongs to the battle that knocked the elite out,
        // not to whichever event advanced the tracker into it.
        private HashSet<int> RecordFor(RunQuestStep step, HashSet<int> eventRecord)
        {
            if (step.Kind != QuestStepKind.DefeatElite && step.Kind != QuestStepKind.DefeatBoss)
            {
                return eventRecord;
            }

            foreach (WildInfo w in _wild.Values)
            {
                if (w.Spawn == step.TargetSpawn && w.AppearedAtKnockout != null)
                {
                    return w.AppearedAtKnockout;
                }
            }

            return eventRecord;
        }
    }
}
