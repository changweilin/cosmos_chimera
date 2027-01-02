using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Codex;
using Cosmimera.Combat;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Cinemachine;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/beginner-quest.md — in-planet stages 4..6 of the P7-02 beginner quest:
    // Stage 4: Friend 1vs1 + combat tutorial → Stage 5: Friend field tutorial (adventure, 1vs1, capture, heal) →
    // Stage 6: Boss + Rival vs Player + Friend (first 2vs2 tutorial).
    public sealed partial class RunSession
    {
        private const float BqBossTriggerDistM = 18f;

        private BeginnerQuestTracker _bqTracker;
        private int _bqFriendBattleTrainerId = -1;
        private int _bqFriendOpponentUnitId = -1;
        private int _bqBossTrainerId = -1;
        private int _bqBossUnitId = -1;
        private int _bqRivalUnitId = -1;
        private int _bqFriendAllyUnitId = -1;
        private int _bqBossSpawnIndex = -1;
        private CreatureDef _bqBossDef;
        private int _bqBossLevel;
        private float3 _bqBossDirection;
        private WildIndividual _bqBossIndividual;
        private int _bqTutorialVesselsRemaining;
        private bool _bqCaptureSuppliesGranted;
        private bool _bqHealSuppliesGranted;
        private readonly Queue<DialogueLine> _dialogueQueue = new Queue<DialogueLine>();
        private string _dialogueSpeaker = string.Empty;
        private string _dialogueBody = string.Empty;
        private long _dialogueUntilMs;

        private bool HasActiveBeginnerTrainerBattle =>
            _bqFriendBattleTrainerId >= 0 || _bqBossTrainerId >= 0;

        internal BeginnerQuestTracker BeginnerTrackerForTests => _bqTracker;
        internal int BeginnerFriendBattleTrainerIdForTests => _bqFriendBattleTrainerId;
        internal int BeginnerFriendOpponentUnitIdForTests => _bqFriendOpponentUnitId;
        internal int BeginnerBossTrainerIdForTests => _bqBossTrainerId;
        internal int BeginnerFriendAllyUnitIdForTests => _bqFriendAllyUnitId;
        internal int BeginnerBossUnitIdForTests => _bqBossUnitId;
        internal int BeginnerRivalUnitIdForTests => _bqRivalUnitId;
        internal int BeginnerVesselsRemainingForTests => _bqTutorialVesselsRemaining;
        internal int BeginnerHealFoodCountForTests => _foodInventory.CountFood(BeginnerQuestRules.TutorialHealItemId);
        internal int DialogueQueueCountForTests => _dialogueQueue.Count;
        internal bool AdvanceBeginnerDialogueForTests() => TryAdvanceBeginnerDialogue();
        internal void TriggerBeginnerBoss2v2ForTests() => StartBeginnerBossAndRival2v2();
        internal void CompleteThroughCaptureForTests()
        {
            NotifyBeginnerHealUsed();
            NotifyBeginnerAdventureControl();
            NotifyBeginnerWildCaptured();
        }

        private void ConfigureBeginnerQuest()
        {
            if (!_setup.IsBeginnerQuest)
            {
                return;
            }

            _bqTracker = new BeginnerQuestTracker(_setup.InitialBeginnerStage);
        }

        private void ReserveBeginnerBossSpawn(int spawnIndex, CreatureDef def, int level, float3 direction,
            WildIndividual individual)
        {
            _bqBossSpawnIndex = spawnIndex;
            _bqBossDef = def;
            _bqBossLevel = level;
            _bqBossDirection = direction;
            _bqBossIndividual = individual;
        }

        private void StartBeginnerFriendBattle(float3 player)
        {
            CreatureDef opponentDef = _setup.FriendStarter ?? _setup.RivalStarter;
            if (!_setup.IsBeginnerQuest || opponentDef == null)
            {
                return;
            }

            _bqFriendBattleTrainerId = _encounter.RegisterTrainer();
            EncounterUnit friendOpp = _encounter.AddTrainerCreature(opponentDef, null,
                BesidePlayer(player, 2), _progression.StarterLevel, _bqFriendBattleTrainerId, 0);
            _encounter.SetUnitAiProfile(friendOpp.Id, ComputerAiTier.StoryPlayer, ComputerAiPersonality.Tutorial);
            _bqFriendOpponentUnitId = friendOpp.Id;
            CreateView(friendOpp, SpawnRole.Normal);
            _encounter.StartTrainerBattle(_bqFriendBattleTrainerId);
            if (_team != null && !_team.InCombat)
            {
                BeginCombat();
            }
            _vessel = _setup.PlayerStarterVessel;
            _craftedVessel = null;

            List<DialogueLine> intro = BeginnerQuestRules.FriendBattleIntroDialogue(_setup.FriendId ?? string.Empty);
            QueueDialogue(intro);
        }

        // REQ: docs/design/beginner-quest.md#grass-updraft
        // Reserved between scatter cell keys and buildings, outside all crop and prop ranges.
        private const long TutorialGrassId = WorldObjects.BuildingIdBase - 1;
        private long _grassLaunchMs;
        private const float VistaDuration = 2.6f;
        private float _vistaStartTime = -1f;
        private bool TeachingUpdraft => _bqTracker?.Stage == BeginnerQuestStage.FriendFieldTutorial &&
            _bqTracker.FieldStep == BeginnerFieldStep.GrassUpdraft;
        private bool ShowingVista => _vistaStartTime >= 0f;

        private bool TryBeginnerTarget(out float3 direction)
        {
            direction = default;
            if (_bqTracker?.Stage != BeginnerQuestStage.FriendFieldTutorial)
                return false;

            if (TeachingUpdraft && _cradleLandmarks != null)
                direction = _cradleLandmarks.ObservationHill.Direction;
            else if (_bqTracker.FieldStep == BeginnerFieldStep.ReachBossLair && _bqBossDef != null)
                direction = _bqBossDirection;
            return math.lengthsq(direction) > 0.5f;
        }

        private bool IgniteTutorialGrass()
        {
            if (_objectTable == null || !_envMaterials.TryGetSubstance("plant", out Substance plant))
                throw new InvalidOperationException("Cradle tutorial requires the plant fire material.");

            float3 hill = _cradleLandmarks.ObservationHill.Direction;
            int slot = _objectTable.IndexOf(TutorialGrassId);
            if (slot >= 0 && _objectTable.IsBurning(slot))
                return true;

            // The friend can replenish the tinder after a missed ride, including after a burn-out.
            _objectTable.RestoreAuthoritatively(TutorialGrassId);
            if (slot < 0)
                slot = _objectTable.Register(TutorialGrassId, Composition.Of(plant), 200,
                    _rig.Config.ToWorld(hill, _surface.GroundAltitude(hill)));
            _objectTable.Ignite(slot, _nowMs);
            return _objectTable.IsBurning(slot);
        }

        private bool InTutorialThermal(float3 player)
        {
            if (!TeachingUpdraft)
                return false;

            foreach (UpdraftZone zone in _encounter.ActiveUpdrafts)
            {
                if (zone.ObjectId == TutorialGrassId && zone.ExpiresAtMs > _nowMs &&
                    math.distance(_rig.Config.ToDirection(player), zone.CenterDirection) * _rig.Config.Radius <= zone.RadiusM)
                    return true;
            }
            return false;
        }

        private void StepTutorialThermal()
        {
            float3 player = PlayerPosition();
            if (!InTutorialThermal(player))
            {
                _grassLaunchMs = 0;
                return;
            }

            float height = _rig.Config.Altitude(player) - _surface.GroundAltitude(_rig.Config.ToDirection(player));
            if (_grassLaunchMs == 0)
            {
                if (height > 2f)
                    return;

                // Starters do not require a glider to ride this first thermal.
                _rig.Character.Launch(Vector3.zero, 16f);
                _grassLaunchMs = _lastUpdraftLaunchMs = _nowMs;
                return;
            }

            if (height >= 4f && _bqTracker.OnGrassUpdraftRidden())
            {
                int slot = _objectTable.IndexOf(TutorialGrassId);
                if (slot >= 0)
                    _objectTable.Extinguish(slot);
                _vistaStartTime = Time.time;
                CinemachineCore.CameraUpdatedEvent.AddListener(FrameBeginnerVista);
                ShowBeginnerStepToast(_bqTracker.FieldStep);
            }
            else if (_nowMs - _grassLaunchMs > 1500)
                _grassLaunchMs = 0;
        }

        private void FrameBeginnerVista(CinemachineBrain brain)
        {
            if (!isActiveAndEnabled || _ended || _rig == null || brain.OutputCamera != _rig.Camera)
                return;

            float seconds = Time.time - _vistaStartTime;
            Vector3 up = _rig.Config.ToDirection(PlayerPosition());
            Vector3 mother = SkyMoon.MotherDirection(StartAnchorDirection(), new float3(0f, 1f, 0f));
            Vector3 ahead = Vector3.ProjectOnPlane((Vector3)_bqBossDirection, up).normalized;
            Vector3 eye = (Vector3)PlayerPosition() + up * 1.6f;
            if (ahead.sqrMagnitude < 1e-6f)
                ahead = PlanetFrame.FromUp(up).North;
            Quaternion sky = Quaternion.LookRotation(mother, up);
            Quaternion horizon = Quaternion.LookRotation(ahead - up * 0.15f, up);
            float pan = Mathf.SmoothStep(0f, 1f, (seconds - 0.5f) / 1.1f);
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.Min(seconds, VistaDuration - seconds) / 0.35f);
            Transform camera = brain.OutputCamera.transform;
            camera.SetPositionAndRotation(Vector3.Lerp(camera.position, eye, blend),
                Quaternion.Slerp(camera.rotation, Quaternion.Slerp(sky, horizon, pan), blend));
        }

        private void EndBeginnerVista()
        {
            if (!ShowingVista)
                return;
            CinemachineCore.CameraUpdatedEvent.RemoveListener(FrameBeginnerVista);
            _vistaStartTime = -1f;
        }

        private void StepBeginnerQuest()
        {
            StepBeginnerDialogue();
            if (ShowingVista)
            {
                if (Time.time - _vistaStartTime < VistaDuration && !_team.InCombat)
                    return;
                EndBeginnerVista();
            }
            if (!_setup.IsBeginnerQuest || _bqTracker == null)
            {
                return;
            }

            if (_bqTracker.Stage != BeginnerQuestStage.FriendFieldTutorial || _bqBossDef == null)
            {
                return;
            }

            if ((_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle || _bqBossTrainerId >= 0)
            {
                return;
            }

            if (TeachingUpdraft)
            {
                StepTutorialThermal();
                return;
            }
            if (_bqTracker.FieldStep != BeginnerFieldStep.ReachBossLair)
                return;

            float3 here = _rig.Config.ToDirection(PlayerPosition());
            float distM = math.acos(math.clamp(math.dot(here, _bqBossDirection), -1f, 1f)) * _rig.Config.Radius;
            if (_region == _plan.BossRegion || distM <= BqBossTriggerDistM)
            {
                StartBeginnerBossAndRival2v2();
            }
        }

        private void StartBeginnerBossAndRival2v2()
        {
            if (_bqTracker == null || !_bqTracker.OnBossLairReached())
            {
                return;
            }

            float3 player = PlayerPosition();
            // Keep strictly 1 player creature + 1 friend AI ally on the field for the 2vs2 tutorial.
            while (_team.Active.Count > 1)
            {
                int extra = _team.Active[_team.Active.Count - 1];
                if (_team.Recall(extra, _nowMs) == TeamResult.Ok)
                {
                    _encounter.Unfield(extra);
                }
                else
                {
                    break;
                }
            }

            CreatureDef friendDef = _setup.FriendStarter ?? _setup.RivalStarter;
            if (friendDef != null)
            {
                EncounterUnit ally = _encounter.AddCreature(EncounterSide.Player, friendDef, null,
                    BesidePlayer(player, 1), _progression.StarterLevel);
                _encounter.Field(ally.Id, BesidePlayer(player, 1), false, _nowMs);
                _bqFriendAllyUnitId = ally.Id;
                CreateView(ally, SpawnRole.Normal);
            }

            _bqBossTrainerId = _encounter.RegisterTrainer();
            EnemyDeploymentLoadout bossLoadout = BuildEnemyLoadout(
                _bqBossDef, 0xB055UL, CurrentPlanetSize(), ComputerAiTier.BossMythic);
            EncounterUnit boss = _encounter.AddTrialBoss(_bqBossDef, bossLoadout.PartnerMoves, bossLoadout.PartnerTraits,
                _bqBossDirection, _bqBossLevel, _bqBossIndividual, _bqBossTrainerId, false);
            ApplyEnemyLoadout(boss, bossLoadout, isStoryBoss: true);
            _bqBossUnitId = boss.Id;
            CreateView(boss, SpawnRole.Boss);

            CreatureDef rivalDef = _setup.RivalStarter ?? _bqBossDef;
            EnemyDeploymentLoadout rivalLoadout = BuildEnemyLoadout(
                rivalDef, 0xB056UL, CurrentPlanetSize(), ComputerAiTier.StoryPlayer);
            EncounterUnit rival = _encounter.AddTrainerCreature(rivalDef, rivalLoadout.PartnerMoves, rivalLoadout.PartnerTraits,
                BesidePlayer(_bqBossDirection, 2), _progression.StarterLevel, _bqBossTrainerId, 1);
            _encounter.SetUnitAiProfile(rival.Id, ComputerAiTier.StoryPlayer, ComputerAiPersonality.Aggressive);
            ApplyEnemyLoadout(rival, rivalLoadout, isStoryBoss: false);
            _bqRivalUnitId = rival.Id;
            CreateView(rival, SpawnRole.Normal);

            if (!_encounter.StartTrainerBattle(_bqBossTrainerId))
            {
                CleanupBeginner2v2Units();
                _bqBossTrainerId = -1;
                _bqTracker.OnBossAndRivalWipeout();
                return;
            }

            if (_team != null && !_team.InCombat)
            {
                BeginCombat();
            }

            List<DialogueLine> intro = (!string.IsNullOrEmpty(_setup.FriendId) && !string.IsNullOrEmpty(_setup.RivalId))
                ? BeginnerQuestWorldviewDialogues.BuildBossAndRivalIntro(_setup.FriendId, _setup.RivalId)
                : BeginnerQuestRules.BossAndRivalIntroDialogue(_setup.FriendId ?? string.Empty, _setup.RivalId ?? string.Empty);
            QueueDialogue(intro);
        }

        private bool CheckBeginnerQuestEnd()
        {
            if (!_setup.IsBeginnerQuest || _bqTracker == null)
            {
                return false;
            }

            if (_bqFriendBattleTrainerId >= 0)
            {
                TrainerBattleState state = _encounter.TrainerState(_bqFriendBattleTrainerId);
                bool poolAlive = AnyPartyPoolAlive();
                if (state == TrainerBattleState.Defeated || state == TrainerBattleState.Idle || !poolAlive)
                {
                    bool won = state == TrainerBattleState.Defeated;
                    _bqFriendBattleTrainerId = -1;
                    RemoveBeginnerUnit(ref _bqFriendOpponentUnitId);

                    RestoreBeginnerParty();
                    RefillField(PlayerPosition());
                    GrantBeginnerTutorialSupplies();
                    _bqTracker.OnFriendBattleEnded(won);
                    RecordStoryFlagSingle(StoryFlags.Ch00S03SparDone);

                    List<DialogueLine> lines = BeginnerQuestRules.FriendBattleOutcomeDialogue(
                        _setup.FriendId ?? string.Empty, won);
                    ShowFriendBattleOutcome(lines);

                    return true;
                }
            }

            if (_bqBossTrainerId >= 0)
            {
                TrainerBattleState state = _encounter.TrainerState(_bqBossTrainerId);
                bool poolAlive = AnyPartyPoolAlive();
                if (state == TrainerBattleState.Defeated)
                {
                    _bqBossTrainerId = -1;
                    CleanupBeginner2v2Units();
                    CaptureBeginnerBoss();
                    if (_bqBossSpawnIndex >= 0 && _bqBossDef != null)
                    {
                        _quest.OnKnockedOut(_bqBossSpawnIndex, RunPlanner.MainElement(_bqBossDef));
                        PayQuest(new HashSet<int>(_appeared));
                    }

                    _bqTracker.OnBossAndRivalDefeated();
                    RecordStoryFlagSingle(StoryFlags.Ch00S05Ridge2v2Done);
                    RecordStoryFlagSingle(StoryFlags.Ch00S06LandedShiomi);
                    RecordStoryFlagSingle(StoryFlags.SysAsteroid1starUnlocked);
                    List<DialogueLine> victory = BeginnerQuestRules.BossAndRivalVictoryDialogue(
                        _setup.FriendId ?? string.Empty, _setup.RivalId ?? string.Empty);
                    QueueDialogue(victory);

                    End(true, false);
                    return true;
                }

                if (state == TrainerBattleState.Idle || !poolAlive)
                {
                    RecoverBeginnerWipeout();
                    return true;
                }
            }

            return false;
        }

        private bool TryRecoverBeginnerWipeout()
        {
            if (!_setup.IsBeginnerQuest || _bqTracker == null)
            {
                return false;
            }

            // Stage 4 loss continues to Stage 5 instead of ending the run.
            if (_bqFriendBattleTrainerId >= 0)
            {
                _encounter.CancelTrainerBattle(_bqFriendBattleTrainerId, _nowMs);
                _bqFriendBattleTrainerId = -1;
                RemoveBeginnerUnit(ref _bqFriendOpponentUnitId);
                RestoreBeginnerParty();
                RefillField(PlayerPosition());
                GrantBeginnerTutorialSupplies();
                _bqTracker.OnFriendBattleEnded(false);
                List<DialogueLine> lines = BeginnerQuestRules.FriendBattleOutcomeDialogue(
                    _setup.FriendId ?? string.Empty, false);
                ShowFriendBattleOutcome(lines);

                return true;
            }

            RecoverBeginnerWipeout();
            return true;
        }

        private void RecoverBeginnerWipeout()
        {
            EndBeginnerVista();
            if (_bqBossTrainerId >= 0)
            {
                _encounter.CancelTrainerBattle(_bqBossTrainerId, _nowMs);
                _bqBossTrainerId = -1;
                CleanupBeginner2v2Units();
                _bqTracker?.OnBossAndRivalWipeout();
            }

            RestoreBeginnerParty();
            if (_rig != null && _rig.Character != null)
            {
                float3 campDir = StartAnchorDirection();
                Vector3 campWorld = _rig.Config.ToWorld(campDir, _surface.GroundAltitude(campDir) + 0.3f);
                _rig.Character.Teleport(campWorld);
            }

            RefillField(PlayerPosition());
            Toast("全隊倒下，已返回降落營地回復！任務進度與已收服宙獸保留。");
        }

        private void ShowFriendBattleOutcome(List<DialogueLine> lines)
        {
            QueueDialogue(lines, 8000);
        }

        private void GrantBeginnerTutorialSupplies()
        {
            _vessel = _setup.PlayerStarterVessel;
            _craftedVessel = null;
            GrantBeginnerStepSupplies(BeginnerFieldStep.HealItem);
        }

        private void GrantBeginnerResumeSupplies(BeginnerFieldStep step)
        {
            _vessel = _setup.PlayerStarterVessel;
            _craftedVessel = null;
            GrantBeginnerStepSupplies(BeginnerFieldStep.HealItem);
            if (step >= BeginnerFieldStep.CaptureItem)
            {
                GrantBeginnerStepSupplies(BeginnerFieldStep.CaptureItem);
            }
        }

        private void GrantBeginnerStepSupplies(BeginnerFieldStep step)
        {
            if (step == BeginnerFieldStep.CaptureItem && !_bqCaptureSuppliesGranted)
            {
                _bqCaptureSuppliesGranted = true;
                _bqTutorialVesselsRemaining = BeginnerQuestRules.StarterVesselGrantCount;
                var stacks = new List<CraftStack>();
                foreach (string id in BeginnerQuestRules.TutorialCaptureItemIds)
                {
                    stacks.Add(new CraftStack(id, BeginnerQuestRules.StarterVesselGrantCount));
                }

                _craftInventory.TryExchange(Array.Empty<CraftStack>(), stacks);
            }

            if (step == BeginnerFieldStep.HealItem && !_bqHealSuppliesGranted)
            {
                _bqHealSuppliesGranted = true;
                _foodInventory.AddFood(BeginnerQuestRules.TutorialHealItemId, BeginnerQuestRules.TutorialHealGrantCount);
            }
        }

        private void CaptureBeginnerBoss()
        {
            if (_bqBossDef == null)
            {
                return;
            }

            int affixTier = _bqBossDef.IsMythic
                ? CreatureAffixRules.MythicAffixTier
                : CreatureAffixRules.BossTierFor(PlanetSize.Asteroid);
            ulong affixSeed = _setup.Seed ^ 0x424547494E4E4552UL;
            CreatureAffix rolledAffix = CreatureAffixRules.RollForSpecies(_bqBossDef, affixTier, affixSeed);
            _outcome.Captured.Add((_bqBossDef.Id, _vessel, _progression.XpThreshold(_bqBossLevel),
                _bqBossIndividual != null ? _bqBossIndividual.Niche.Id : null,
                _bqBossIndividual != null ? _bqBossIndividual.Habit : Habit.Tolerant, _bqBossIndividual?.Diel,
                _bqBossIndividual?.Look, rolledAffix));
            EncyclopediaCatalog.RecordOwned(_outcome.Codex, _bqBossDef);
            _quest.OnCaptured();
        }

        private void RestoreBeginnerParty()
        {
            foreach (int id in _partyUnits)
            {
                Combatant c = _encounter.Units[id].Combatant;
                if (c.IsFainted)
                {
                    c.ReviveByPercent(100, _nowMs);
                }
                else
                {
                    c.HealByPercent(100, _nowMs);
                }
                _team?.TryClearRetired(id);
            }

            _carriedHpBySaveId.Clear();
            _vitals.Revive(_nowMs);
            _characterAnimDriver?.SetDowned(false);
            _characterAnimDriver?.TriggerGetUp();
        }

        private bool AnyPartyPoolAlive()
        {
            if (_team == null)
            {
                return true;
            }

            foreach (int id in _team.Pool)
            {
                if (!_encounter.Units[id].Combatant.IsFainted)
                {
                    return true;
                }
            }

            return false;
        }

        private void CleanupBeginner2v2Units()
        {
            RemoveBeginnerUnit(ref _bqBossUnitId);
            RemoveBeginnerUnit(ref _bqRivalUnitId);
            RemoveBeginnerUnit(ref _bqFriendAllyUnitId);
        }

        private void RemoveBeginnerUnit(ref int unitId)
        {
            if (unitId < 0)
            {
                return;
            }

            int id = unitId;
            unitId = -1;
            if (_lockedTarget == id)
            {
                _lockedTarget = -1;
            }

            if (_encounter.Units[id].Side == EncounterSide.Wild)
            {
                _encounter.Remove(id);
            }
            else if (_encounter.Units[id].Fielded)
            {
                _encounter.Unfield(id);
            }
            if (_views.TryGetValue(id, out ICreatureView view))
            {
                view.Dispose();
                _views.Remove(id);
                _viewDefs.Remove(id);
                _viewRoles.Remove(id);
            }
        }

        private void NotifyBeginnerAdventureControl()
        {
            if (_bqTracker != null && _bqTracker.OnAdventureControlUsed())
            {
                ShowBeginnerStepToast(_bqTracker.FieldStep);
            }
        }

        private void NotifyBeginnerWildCaptured()
        {
            if (_bqTutorialVesselsRemaining > 0)
            {
                _bqTutorialVesselsRemaining--;
            }

            if (_bqTracker != null && _bqTracker.OnWildCaptured())
            {
                ShowBeginnerStepToast(_bqTracker.FieldStep);
            }
        }

        private void NotifyBeginnerHealUsed()
        {
            if (_bqTracker != null && _bqTracker.OnHealItemUsed())
            {
                ShowBeginnerStepToast(_bqTracker.FieldStep);
            }
        }

        private void ShowDialogue(string speaker, string body, long durationMs = 5500)
        {
            _dialogueSpeaker = speaker ?? string.Empty;
            _dialogueBody = body ?? string.Empty;
            _dialogueUntilMs = _nowMs + durationMs;
            _characterAnimDriver?.SetTalking(true);
            _characterAnimDriver?.TriggerTalkGesture();
            _bqFriendNpcStride?.TriggerAction(NpcAction.TalkGesture);
        }

        private void QueueDialogue(IReadOnlyList<DialogueLine> lines, long durationMs = 6000)
        {
            _dialogueQueue.Clear();
            if (lines == null || lines.Count == 0)
            {
                return;
            }

            DialogueLine first = lines[0];
            ShowDialogue(first.Speaker, ResolveBeginnerDialogue(first), durationMs);
            for (int i = 1; i < lines.Count; i++)
            {
                _dialogueQueue.Enqueue(lines[i]);
            }
        }

        private bool TryAdvanceBeginnerDialogue()
        {
            if (_dialogueQueue.Count == 0)
            {
                return false;
            }

            DialogueLine next = _dialogueQueue.Dequeue();
            ShowDialogue(next.Speaker, ResolveBeginnerDialogue(next), 6000);
            return true;
        }

        private void StepBeginnerDialogue()
        {
            if (_dialogueQueue.Count > 0 && _nowMs >= _dialogueUntilMs)
            {
                TryAdvanceBeginnerDialogue();
            }
        }

        private void ShowBeginnerStepToast(BeginnerFieldStep step)
        {
            GrantBeginnerStepSupplies(step);
            DialogueLine line = BeginnerQuestRules.FieldStepDialogue(_setup.FriendId ?? string.Empty, step);
            ShowDialogue(line.Speaker, ResolveBeginnerDialogue(line));
        }

        private string ResolveBeginnerDialogue(DialogueLine line)
        {
            if (_copy != null && !string.IsNullOrEmpty(line.TextKey))
            {
                string localized = _copy.Ui(line.TextKey);
                if (localized != line.TextKey)
                {
                    return localized;
                }
            }

            return line.FallbackText;
        }

        private sealed class LobbyGatekeeperState
        {
            public int SettlementIndex;
            public LobbyGatekeeper Role;
            public float3 Dir;
            public float3 Facing;
            public float BlockRadiusM;
            public bool PreviewShown;
            public GameObject Root;
            public ResidentStride Stride;
            public readonly List<Object> Owned = new List<Object>();
        }

        private const float GatekeeperPreviewRadiusM = 45f;
        private const float GatekeeperInteractRadiusM = 6f;

        private readonly List<LobbyGatekeeperState> _lobbyGatekeepers = new List<LobbyGatekeeperState>();
        private int _nearestGatekeeperIndex = -1;
        private int _activeGatekeeperSettlementIndex = -1;
        private long _gatekeeperCooldownUntilMs;

        internal IReadOnlyCollection<int> DiscoveredSettlementsForTests => _discoveredSettlements;
        internal int ActiveGatekeeperSettlementForTests => _activeGatekeeperSettlementIndex;

        internal bool TriggerLobbyGatekeeperForTests(int settlementIndex)
        {
            for (int i = 0; i < _lobbyGatekeepers.Count; i++)
            {
                if (_lobbyGatekeepers[i].SettlementIndex == settlementIndex)
                {
                    return StartGatekeeperBattle(_lobbyGatekeepers[i]);
                }
            }

            return false;
        }

        private void ConfigureLobbyGatekeepers(Shader toonShader)
        {
            if (!_setup.IsLobbyPlanet || _layout == null)
            {
                return;
            }

            float radius = _rig.Config.Radius;
            for (int i = 0; i < _layout.Settlements.Count; i++)
            {
                LobbyGatekeeper role = i < LobbyPlanet.SettlementRoster.Count
                    ? LobbyPlanet.GatekeeperForSettlement(i)
                    : LobbyGatekeeper.None;
                if (role == LobbyGatekeeper.None || _discoveredSettlements.Contains(i))
                {
                    continue;
                }

                RunSettlement s = _layout.Settlements[i];
                float blockRadiusM = math.max(24f, LayoutClearance.MinSettlementRadiusM + 8f);
                float3 towardLanding = SphericalTangent(s.Center,
                    _layout.Settlements[0].Center - s.Center * math.dot(_layout.Settlements[0].Center, s.Center),
                    PlanetFrame.FromUp(s.Center).North);
                // REQ: docs/design/lobby-meta.md — Friends welcome inside the town plaza (~5 m); Rivals wait at a visible outpost outside town.
                float offsetM = role == LobbyGatekeeper.Friend ? 5f : blockRadiusM + 2.5f;
                float3 preferred = math.normalize(s.Center * radius + towardLanding * offsetM);
                float3 gateDir = role == LobbyGatekeeper.Friend
                    ? FindClearTrialGround(preferred, s.Center, 3f)
                    : FindClearTrialGround(preferred, s.Center, blockRadiusM + 1.5f);
                var gate = new LobbyGatekeeperState
                {
                    SettlementIndex = i,
                    Role = role,
                    Dir = gateDir,
                    Facing = SphericalTangent(gateDir, -towardLanding, PlanetFrame.FromUp(gateDir).North),
                    BlockRadiusM = blockRadiusM,
                };

                if (toonShader != null)
                {
                    BuildGatekeeperView(gate, toonShader);
                }

                _lobbyGatekeepers.Add(gate);
            }
        }

        private void BuildGatekeeperView(LobbyGatekeeperState gate, Shader toonShader)
        {
            string charId = gate.Role == LobbyGatekeeper.Friend ? _setup.FriendId : _setup.RivalId;
            if (string.IsNullOrEmpty(charId))
            {
                charId = $"story_{gate.Role}";
            }

            StoryCharacterView.Result built = StoryCharacterView.Build(charId,
                $"Gatekeeper_{gate.SettlementIndex + 1}_{gate.Role}", _setup.CharacterModels, toonShader, gate.Owned);
            GameObject root = built.Root;
            ResidentStride stride = built.Stride;
            Color primary = gate.Role == LobbyGatekeeper.Friend
                ? new Color(0.28f, 0.72f, 0.92f)
                : new Color(0.86f, 0.25f, 0.32f);

            GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(halo.GetComponent<Collider>());
            halo.transform.SetParent(root.transform, false);
            halo.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            halo.transform.localScale = new Vector3(1.5f, 0.01f, 1.5f);
            Material haloMat = PlanetLook.CreatureMaterial(toonShader, primary, 0f);
            halo.GetComponent<Renderer>().sharedMaterial = haloMat;

            float3 world = _rig.Config.ToWorld(gate.Dir, _surface.GroundAltitude(gate.Dir) - 0.03f);
            root.transform.SetPositionAndRotation(new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)gate.Facing, (Vector3)gate.Dir));

            gate.Owned.Add(haloMat);
            gate.Stride = stride;
            gate.Root = root;
        }

        private void StepLobbyGatekeepers(float3 player)
        {
            _nearestGatekeeperIndex = -1;
            if (!_setup.IsLobbyPlanet || _layout == null || _lobbyGatekeepers.Count == 0)
            {
                return;
            }

            float3 playerUp = _rig.Config.ToDirection(player);
            float playerAlt = _rig.Config.Altitude(player);
            float radius = _rig.Config.Radius;
            bool canInteract = (_team == null || !_team.InCombat) && !_encounter.HasActiveTrainerBattle &&
                !HasActiveBeginnerTrainerBattle && _activeEncounterTrainerId < 0;
            float bestNpcDist = GatekeeperInteractRadiusM;

            for (int i = 0; i < _lobbyGatekeepers.Count; i++)
            {
                LobbyGatekeeperState gate = _lobbyGatekeepers[i];
                if (_discoveredSettlements.Contains(gate.SettlementIndex))
                {
                    continue;
                }

                RunSettlement s = _layout.Settlements[gate.SettlementIndex];
                if (math.abs(playerAlt - SettlementAltitudeAt(s)) > 25f)
                {
                    continue;
                }

                float npcDistM = math.distance(playerUp, gate.Dir) * radius;
                if (!gate.PreviewShown && npcDistM <= GatekeeperPreviewRadiusM)
                {
                    gate.PreviewShown = true;
                    string who = GatekeeperDisplayName(gate.Role);
                    Toast(gate.Role == LobbyGatekeeper.Friend
                        ? $"第 {gate.SettlementIndex + 1} 號聚落廣場內能看見{who}正朝你招手……先入城打聲招呼吧。"
                        : $"前方聚落外能看見{who}駐守營火前哨……可先整裝再上前應戰。");
                }

                // REQ: docs/design/lobby-meta.md — only Rivals guard outside town gates; Friends welcome inside without blocking entry.
                if (gate.Role == LobbyGatekeeper.Rival)
                {
                    float distM = math.distance(playerUp, s.Center) * radius;
                    if (distM <= gate.BlockRadiusM)
                    {
                        float3 radialOut = SphericalTangent(s.Center, playerUp - s.Center * math.dot(playerUp, s.Center),
                            SphericalTangent(s.Center, gate.Dir, PlanetFrame.FromUp(s.Center).North));
                        float3 pushTarget = math.normalize(s.Center * radius + radialOut * (gate.BlockRadiusM + 3f));
                        float3 safeOutside = FindClearTrialGround(pushTarget, s.Center, gate.BlockRadiusM + 2f);
                        if (_rig != null && _rig.Character != null)
                        {
                            Vector3 worldPos = _rig.Config.ToWorld(safeOutside, _surface.GroundAltitude(safeOutside) + 0.1f);
                            _rig.Character.Teleport(worldPos);
                            UpdateEnvironment(worldPos);
                            playerUp = safeOutside;
                            npcDistM = math.distance(playerUp, gate.Dir) * radius;
                        }

                        if (_nowMs >= _gatekeeperCooldownUntilMs)
                        {
                            _gatekeeperCooldownUntilMs = _nowMs + 3000;
                            ShowDialogue(GatekeeperDisplayName(gate.Role),
                                $"第 {gate.SettlementIndex + 1} 號聚落不是隨便能進的地方。前哨營火就在旁邊，準備好就上前找我應戰吧！");
                        }
                    }
                }

                if (canInteract && npcDistM <= bestNpcDist)
                {
                    bestNpcDist = npcDistM;
                    _nearestGatekeeperIndex = i;
                }
            }
        }

        private bool HasLobbyGatekeeperPrompt() =>
            _nearestGatekeeperIndex >= 0 && _nearestGatekeeperIndex < _lobbyGatekeepers.Count;

        private string LobbyGatekeeperPromptText()
        {
            if (!HasLobbyGatekeeperPrompt())
            {
                return null;
            }

            LobbyGatekeeperState gate = _lobbyGatekeepers[_nearestGatekeeperIndex];
            string who = GatekeeperDisplayName(gate.Role);
            return gate.Role == LobbyGatekeeper.Friend
                ? $"與{who}回復並切磋"
                : $"於前哨營火回復並接受{who}挑戰";
        }

        private bool TryLobbyGatekeeperInteract()
        {
            if (!HasLobbyGatekeeperPrompt() || (_team != null && _team.InCombat) ||
                _encounter.HasActiveTrainerBattle || HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return false;
            }

            LobbyGatekeeperState gate = _lobbyGatekeepers[_nearestGatekeeperIndex];
            if (_discoveredSettlements.Contains(gate.SettlementIndex))
            {
                return false;
            }

            StoryEncounterPlan storyPlan = MainStoryRules.EvaluateSettlementEncounter(
                gate.SettlementIndex, BuildStorySnapshot(), StoryFriendDisplayName(), StoryRivalDisplayName());
            if (storyPlan.Kind != StoryEncounterKind.None)
            {
                OpenStoryEncounterOverlay(storyPlan, () => _gatekeeperCooldownUntilMs = _nowMs + 3000);
                return true;
            }

            return StartGatekeeperBattle(gate);
        }

        private bool StartGatekeeperBattle(LobbyGatekeeperState gate)
        {
            if (_wildPool == null || _wildPool.Count == 0 || _activeEncounterTrainerId >= 0)
            {
                return false;
            }

            // REQ: docs/design/lobby-meta.md — never ambush injured players; heal party before starting Friend spar / Rival challenge.
            RestoreBeginnerParty();
            float3 player = PlayerPosition();
            RefillField(player);
            if (_team.Active.Count == 0)
            {
                return false;
            }

            if (_interactTarget >= 0)
            {
                CloseInteract();
            }

            RunSettlement s = _layout.Settlements[gate.SettlementIndex];
            int level = math.max(10, _progression.WildLevel(D0Difficulty, _plan.Regions[s.Region].Tier, SpawnRole.Boss));
            int teamCount = gate.SettlementIndex >= 4 ? 2 : 1;
            int trainerId = _encounter.RegisterTrainer();
            _activeTrainerUnitIds.Clear();

            CreatureDef primaryDef = gate.Role == LobbyGatekeeper.Friend
                ? (_setup.FriendStarter ?? _wildPool[gate.SettlementIndex % _wildPool.Count])
                : (_setup.RivalStarter ?? _wildPool[(gate.SettlementIndex + 1) % _wildPool.Count]);

            PlanetSize ringSize = gate.SettlementIndex <= 1 ? PlanetSize.Asteroid
                : gate.SettlementIndex <= 3 ? PlanetSize.Moon
                : gate.SettlementIndex <= 6 ? PlanetSize.Planet
                : PlanetSize.Supergiant;
            for (int m = 0; m < teamCount; m++)
            {
                CreatureDef def = m == 0 ? primaryDef : _wildPool[(gate.SettlementIndex * 3 + m) % _wildPool.Count];
                EnemyDeploymentLoadout loadout = BuildEnemyLoadout(
                    def, (ulong)(s.Index * 16 + m + 1), ringSize, ComputerAiTier.StoryPlayer);
                EncounterUnit u = _encounter.AddTrainerCreature(def, loadout.PartnerMoves, loadout.PartnerTraits,
                    BesidePlayer(player, m + 1), level, trainerId, m);
                _encounter.SetUnitAiProfile(u.Id, ComputerAiTier.StoryPlayer,
                    gate.Role == LobbyGatekeeper.Friend ? ComputerAiPersonality.Standard : ComputerAiPersonality.Aggressive);
                ApplyEnemyLoadout(u, loadout, isStoryBoss: false);
                _activeTrainerUnitIds.Add(u.Id);
                CreateView(u, SpawnRole.Normal);
            }

            if (!_encounter.StartTrainerBattle(trainerId))
            {
                CleanupActiveTrainerUnits();
                return false;
            }

            _activeEncounterTrainerId = trainerId;
            _activeGatekeeperSettlementIndex = gate.SettlementIndex;
            if (!_team.InCombat)
            {
                BeginCombat();
            }

            string who = GatekeeperDisplayName(gate.Role);
            Toast(gate.Role == LobbyGatekeeper.Friend
                ? $"第 {gate.SettlementIndex + 1} 號聚落迎賓切磋：{who}已為你全隊回復，全力一戰吧！"
                : $"第 {gate.SettlementIndex + 1} 號聚落前哨考驗：{who}接受了你的挑戰！");
            return true;
        }

        private bool ResolveGatekeeperBattleEnd(bool won)
        {
            if (_activeGatekeeperSettlementIndex < 0)
            {
                return false;
            }

            int settlementIndex = _activeGatekeeperSettlementIndex;
            _activeGatekeeperSettlementIndex = -1;
            LobbyGatekeeper role = settlementIndex < LobbyPlanet.SettlementRoster.Count
                ? LobbyPlanet.GatekeeperForSettlement(settlementIndex)
                : LobbyGatekeeper.None;
            string who = GatekeeperDisplayName(role);

            RestoreBeginnerParty();
            if (won)
            {
                _characterAnimDriver?.TriggerVictory();
                _discoveredSettlements.Add(settlementIndex);
                for (int i = 0; i < _lobbyGatekeepers.Count; i++)
                {
                    if (_lobbyGatekeepers[i].SettlementIndex == settlementIndex)
                    {
                        _lobbyGatekeepers[i].Stride?.SetPoseMode(NpcPoseMode.Defeated);
                        _lobbyGatekeepers[i].Stride?.TriggerAction(NpcAction.Defeat);
                    }
                }
                LobbySave save = _setup.Services?.Save;
                if (save != null && settlementIndex >= 1 && settlementIndex <= 8)
                {
                    LobbySave candidate = save.Clone();
                    candidate.RecordGatekeeperDefeated(settlementIndex);
                    candidate.RecordStoryEvent($"settlement_{settlementIndex + 1}_gatekeeper");
                    _setup.Services.CommitSave(candidate, out _);
                    InvalidateNavigationCache();
                }

                for (int i = 0; i < _lobbyGatekeepers.Count; i++)
                {
                    if (_lobbyGatekeepers[i].SettlementIndex == settlementIndex && _lobbyGatekeepers[i].Root != null)
                    {
                        _lobbyGatekeepers[i].Root.SetActive(false);
                    }
                }

                RefillField(PlayerPosition());
                Toast($"通過第 {settlementIndex + 1} 號聚落{who}的對戰！聚落服務已解鎖並登錄「候鳥歸途」。");
            }
            else
            {
                _characterAnimDriver?.TriggerDefeated();
                for (int i = 0; i < _lobbyGatekeepers.Count; i++)
                {
                    if (_lobbyGatekeepers[i].SettlementIndex == settlementIndex)
                    {
                        _lobbyGatekeepers[i].Stride?.SetPoseMode(NpcPoseMode.Idle);
                        _lobbyGatekeepers[i].Stride?.TriggerAction(NpcAction.Victory);
                    }
                }
                _gatekeeperCooldownUntilMs = _nowMs + 3000;
                if (role == LobbyGatekeeper.Rival)
                {
                    for (int i = 0; i < _lobbyGatekeepers.Count; i++)
                    {
                        if (_lobbyGatekeepers[i].SettlementIndex == settlementIndex)
                        {
                            float3 safeDir = _lobbyGatekeepers[i].Dir;
                            if (_rig != null && _rig.Character != null)
                            {
                                Vector3 worldPos = _rig.Config.ToWorld(safeDir, _surface.GroundAltitude(safeDir) + 0.1f);
                                _rig.Character.Teleport(worldPos);
                                UpdateEnvironment(worldPos);
                            }
                            break;
                        }
                    }
                }

                RefillField(PlayerPosition());
                Toast(role == LobbyGatekeeper.Friend
                    ? $"與{who}的切磋還差一點！先在城內休整，準備好再來找我。"
                    : $"未能通過第 {settlementIndex + 1} 號聚落前哨考驗，已退回{who}的營火整裝。");
            }

            return true;
        }

        private bool TryRecoverLobbyWipeout()
        {
            if (!_setup.IsLobbyPlanet && !IsOverworldCradle)
            {
                return false;
            }

            if (_activeEncounterTrainerId >= 0)
            {
                int trainerId = _activeEncounterTrainerId;
                _activeEncounterTrainerId = -1;
                _activeWanderingTrainerIndex = -1;
                _encounter.CancelTrainerBattle(trainerId, _nowMs);
                CleanupActiveTrainerUnits();
                if (ResolveGatekeeperBattleEnd(false))
                {
                    return true;
                }
            }

            RecoverOverworldAtSafeAnchor();
            return true;
        }

        private void RecoverOverworldAtSafeAnchor()
        {
            if (_trial != null && _trial.Inside)
            {
                ExitInterior();
            }

            if (SingularityDomeInside)
            {
                ExitSingularityDome();
            }

            if (StrongholdInside)
            {
                ExitStronghold();
            }

            if (_setup.IsLobbyPlanet)
            {
                RecoverLobbyAtNearestTown();
                return;
            }

            RestoreBeginnerParty();
            float3 recoveryDir = StartAnchorDirection();
            float recoveryAlt = _surface.GroundAltitude(recoveryDir) + 0.3f;
            if (_rig != null && _rig.Character != null)
            {
                RelocatePlayerAndParty(recoveryDir, recoveryAlt);
            }

            RefillField(PlayerPosition());
            Toast("全隊倒下，已返回降落營地回復。");
        }

        private void RecoverLobbyAtNearestTown()
        {
            RestoreBeginnerParty();
            float3 recoveryDir = StartAnchorDirection();
            float recoveryAlt = _surface.GroundAltitude(recoveryDir) + 0.3f;
            if (_layout != null && _rig != null)
            {
                float3 pDir = _rig.Config.ToDirection(PlayerPosition());
                float bestDot = -2f;
                foreach (int idx in _discoveredSettlements)
                {
                    if (idx < 0 || idx >= _layout.Settlements.Count)
                    {
                        continue;
                    }

                    RunSettlement s = _layout.Settlements[idx];
                    float d = math.dot(pDir, s.Center);
                    if (d > bestDot)
                    {
                        bestDot = d;
                        recoveryDir = s.Center;
                        recoveryAlt = SettlementAltitudeAt(s) + 0.5f;
                    }
                }
            }

            if (_rig != null && _rig.Character != null)
            {
                RelocatePlayerAndParty(recoveryDir, recoveryAlt);
            }

            RefillField(PlayerPosition());
            Toast("全隊倒下，已返回最近已開放的聚落回復。");
        }

        private string GatekeeperDisplayName(LobbyGatekeeper role)
        {
            if (role == LobbyGatekeeper.Friend)
            {
                return string.IsNullOrEmpty(_setup.FriendId)
                    ? "好友"
                    : $"好友「{BeginnerQuestRules.CharacterDisplayName(_setup.FriendId)}」";
            }

            if (role == LobbyGatekeeper.Rival)
            {
                return string.IsNullOrEmpty(_setup.RivalId)
                    ? "宿敵"
                    : $"宿敵「{BeginnerQuestRules.CharacterDisplayName(_setup.RivalId)}」";
            }

            return string.Empty;
        }

        private const float VillageBoundaryRadiusM = 28f;
        private const float VillageInteractRadiusM = 4.5f;

        private sealed class StarterStationVisual
        {
            public CreatureDef Def;
            public float3 Dir;
            public GameObject Root;
            public ICreatureView View;
            public Collider ClickCollider;
            public readonly List<Object> Owned = new List<Object>();
        }

        private float3 _bqVillageCenterDir;
        private float3 _bqFriendNpcDir;
        private GameObject _bqFriendNpcRoot;
        private ResidentStride _bqFriendNpcStride;
        private readonly List<Object> _bqFriendNpcOwned = new List<Object>();
        private readonly List<StarterStationVisual> _bqStarterStations = new List<StarterStationVisual>();
        private int _nearestBeginnerTarget = -1; // 0 = Friend NPC, 1..3 = Starter station index + 1
        private long _bqBoundaryToastCooldownMs;
        private ModelShowcaseStage _starterShowcase;
        private int _starterShowcaseIndex;

        internal int BeginnerStarterStationCountForTests => _bqStarterStations.Count;

        internal bool AdvanceBeginnerVillageTourForTests()
        {
            if (_bqTracker == null || _bqTracker.Stage != BeginnerQuestStage.FriendWorldIntro)
            {
                return false;
            }

            AdvanceFriendVillageTour();
            return true;
        }

        internal bool ConfirmBeginnerStarterForTests(CreatureDef chosen)
        {
            if (_bqTracker == null || _bqTracker.Stage != BeginnerQuestStage.StarterSelect || chosen == null)
            {
                return false;
            }

            ConfirmInWorldStarter(chosen);
            return true;
        }

        internal bool OpenStarterChoiceForTests(CreatureDef initialFocus)
        {
            if (_bqTracker == null || _bqTracker.Stage != BeginnerQuestStage.StarterSelect)
            {
                return false;
            }

            OpenStarterChoiceOverlay(initialFocus);
            return true;
        }

        internal bool StarterStationUsesCreatureViewForTests(int index)
        {
            return index >= 0
                && index < _bqStarterStations.Count
                && _bqStarterStations[index].View != null
                && _bqStarterStations[index].Root != null;
        }

        private void ConfigureBeginnerVillage(Shader toonShader)
        {
            DisposeBeginnerVillage();
            if (!_setup.IsBeginnerQuest || _bqTracker == null ||
                _bqTracker.Stage >= BeginnerQuestStage.FriendBattleTutorial)
            {
                return;
            }

            _bqVillageCenterDir = StartAnchorDirection();
            PlanetFrame frame = PlanetFrame.FromUp(_bqVillageCenterDir);
            _bqFriendNpcDir = math.normalize(_bqVillageCenterDir * _rig.Config.Radius + frame.North * 3.5f);

            if (toonShader != null)
            {
                BuildVillageFriendNpc(toonShader, _bqFriendNpcDir, -frame.North);
            }

            if (_bqTracker.Stage == BeginnerQuestStage.FriendWorldIntro)
            {
                List<DialogueLine> tour = !string.IsNullOrEmpty(_setup.FriendId)
                    ? BeginnerQuestWorldviewDialogues.BuildWorldviewTourDialogue(_setup.FriendId)
                    : BeginnerQuestRules.VillageTourDialogue(string.Empty);
                if (tour.Count > 0)
                {
                    ShowDialogue(tour[0].Speaker, ResolveBeginnerDialogue(tour[0]));
                }
            }
            else if (_bqTracker.Stage == BeginnerQuestStage.StarterSelect)
            {
                SpawnStarterStations(toonShader);
            }
        }

        private void BuildVillageFriendNpc(Shader toonShader, float3 dir, float3 facing)
        {
            string charId = string.IsNullOrEmpty(_setup.FriendId) ? "story_Friend" : _setup.FriendId;
            StoryCharacterView.Result built = StoryCharacterView.Build(charId, "BeginnerVillage_Friend",
                _setup.CharacterModels, toonShader, _bqFriendNpcOwned);
            GameObject root = built.Root;
            ResidentStride stride = built.Stride;
            stride?.SetRole(NpcRole.Leader);

            float3 world = _rig.Config.ToWorld(dir, _surface.GroundAltitude(dir) - 0.03f);
            root.transform.SetPositionAndRotation(new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)facing, (Vector3)dir));

            _bqFriendNpcStride = stride;
            _bqFriendNpcRoot = root;
        }

        private void TickBeginnerNpcAnimations(float dt, Vector3 focusPos)
        {
            if (_serviceOverlayOpen && _starterShowcase != null)
            {
                _starterShowcase.Tick(Time.unscaledDeltaTime);
            }

            if (dt <= 0f)
            {
                return;
            }

            for (int i = 0; i < _bqStarterStations.Count; i++)
            {
                if (_bqStarterStations[i].View is IAnimatedCreatureView starterAnim)
                {
                    starterAnim.SyncMotion(0f, false, false, dt);
                }
            }

            if (_bqFriendNpcStride != null && _bqFriendNpcRoot != null && _bqFriendNpcRoot.activeInHierarchy)
            {
                bool friendTalking = _nowMs < _dialogueUntilMs;
                _bqFriendNpcStride.SetPoseMode(friendTalking ? NpcPoseMode.Talk : NpcPoseMode.Idle);
                if (friendTalking)
                {
                    FaceWorldTarget(_bqFriendNpcRoot.transform, _bqFriendNpcDir, focusPos);
                }
                _bqFriendNpcStride.Tick(0f, dt, true);
            }

            const float MaxDistSq = PopulaceView.DrawDistanceM * PopulaceView.DrawDistanceM;
            for (int i = 0; i < _lobbyGatekeepers.Count; i++)
            {
                LobbyGatekeeperState gate = _lobbyGatekeepers[i];
                if (gate.Stride == null || gate.Root == null || !gate.Root.activeInHierarchy)
                {
                    continue;
                }

                if (_activeGatekeeperSettlementIndex == gate.SettlementIndex)
                {
                    gate.Stride.SetPoseMode(NpcPoseMode.Combat);
                    FaceWorldTarget(gate.Root.transform, gate.Dir, focusPos);
                }
                else if (_serviceOverlayOpen && _nearestGatekeeperIndex == i)
                {
                    gate.Stride.SetPoseMode(NpcPoseMode.Talk);
                    FaceWorldTarget(gate.Root.transform, gate.Dir, focusPos);
                }
                else if (gate.Stride.PoseMode != NpcPoseMode.Defeated)
                {
                    gate.Stride.SetPoseMode(NpcPoseMode.Idle);
                }

                bool near = (gate.Root.transform.position - focusPos).sqrMagnitude < MaxDistSq;
                gate.Stride.Tick(0f, dt, near);
            }
        }

        private static void FaceWorldTarget(Transform root, float3 up, Vector3 targetWorld)
        {
            float3 toTarget = (float3)targetWorld - (float3)root.position;
            float3 tangent = toTarget - up * math.dot(toTarget, up);
            if (math.lengthsq(tangent) > 1e-6f)
            {
                root.rotation = Quaternion.LookRotation((Vector3)math.normalize(tangent), (Vector3)up);
            }
        }

        private void SpawnStarterStations(Shader toonShader)
        {
            if (_bqStarterStations.Count > 0 || _setup.StarterChoices == null || _setup.StarterChoices.Count == 0)
            {
                return;
            }

            PlanetFrame frame = PlanetFrame.FromUp(_bqVillageCenterDir);
            int count = _setup.StarterChoices.Count;
            for (int i = 0; i < count; i++)
            {
                CreatureDef def = _setup.StarterChoices[i];
                float3 dir;
                float pedestalLiftM = 0f;
                if (_cradleLandmarks != null && i < _cradleLandmarks.StarterPedestalDirections.Count)
                {
                    dir = _cradleLandmarks.StarterPedestalDirections[i];
                    pedestalLiftM = CradlePedestalTopHeightM;
                }
                else
                {
                    float angle = (i - (count - 1) * 0.5f) * 0.65f;
                    float3 tangent = frame.East * math.sin(angle) + frame.North * math.cos(angle);
                    dir = math.normalize(_bqVillageCenterDir * _rig.Config.Radius + tangent * 6.5f);
                }
                var station = new StarterStationVisual { Def = def, Dir = dir };

                if (_viewFactory != null)
                {
                    PlanetFrame sf = PlanetFrame.FromUp(dir);
                    float3 world = _rig.Config.ToWorld(dir, _surface.GroundAltitude(dir) + pedestalLiftM);
                    var root = new GameObject($"StarterStation_{def.Id}");
                    root.transform.SetPositionAndRotation(new Vector3(world.x, world.y, world.z),
                        Quaternion.LookRotation((Vector3)(-sf.North), (Vector3)dir));

                    ICreatureView view = _viewFactory.Create(new CreatureViewRequest(def, ally: true, SpawnRole.Normal, 0.55f));
                    view.Root.SetParent(root.transform, false);
                    view.Root.localPosition = Vector3.zero;
                    view.Root.localRotation = Quaternion.identity;
                    if (view is IAnimatedCreatureView anim)
                    {
                        anim.SyncMotion(0f, false, false, 0f);
                    }
                    station.View = view;

                    if (toonShader != null)
                    {
                        Color c = StarterStationColor(def.LineId);
                        Material mat = PlanetLook.CreatureMaterial(toonShader, c, 0.02f);
                        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        Object.Destroy(ring.GetComponent<Collider>());
                        ring.name = "StarterRing";
                        ring.transform.SetParent(root.transform, false);
                        ring.transform.localPosition = new Vector3(0f, 0.015f, 0f);
                        ring.transform.localScale = new Vector3(1.15f, 0.015f, 1.15f);
                        ring.GetComponent<Renderer>().sharedMaterial = mat;
                        station.Owned.Add(mat);
                    }

                    var hitSphere = root.AddComponent<SphereCollider>();
                    hitSphere.isTrigger = true;
                    hitSphere.center = new Vector3(0f, 0.55f, 0f);
                    hitSphere.radius = 0.85f;
                    station.ClickCollider = hitSphere;
                    station.Root = root;
                }

                _bqStarterStations.Add(station);
            }
        }

        private static Color StarterStationColor(string lineId) => lineId switch
        {
            "starter_sun" or "starter_sun_line" => new Color(0.95f, 0.58f, 0.18f),
            "starter_moon" or "starter_moon_line" => new Color(0.45f, 0.62f, 0.96f),
            "starter_star" or "starter_star_line" => new Color(0.96f, 0.88f, 0.28f),
            _ => Color.white,
        };

        private void StepBeginnerVillage(float3 player)
        {
            _nearestBeginnerTarget = -1;
            if (!_setup.IsBeginnerQuest || _bqTracker == null || !_bqTracker.IsVillageBoundaryLocked)
            {
                return;
            }

            float3 playerDir = _rig.Config.ToDirection(player);
            float radius = _rig.Config.Radius;
            float distFromVillage = math.distance(playerDir, _bqVillageCenterDir) * radius;

            if (distFromVillage > VillageBoundaryRadiusM)
            {
                float3 radial = playerDir - _bqVillageCenterDir * math.dot(playerDir, _bqVillageCenterDir);
                float3 tangent = math.lengthsq(radial) > 1e-8f
                    ? math.normalize(radial)
                    : PlanetFrame.FromUp(_bqVillageCenterDir).North;
                float3 clampedDir = math.normalize(_bqVillageCenterDir * radius + tangent * (VillageBoundaryRadiusM - 2.5f));
                if (_rig != null && _rig.Character != null)
                {
                    Vector3 worldPos = _rig.Config.ToWorld(clampedDir, _surface.GroundAltitude(clampedDir) + 0.1f);
                    _rig.Character.Teleport(worldPos);
                    UpdateEnvironment(worldPos);
                    playerDir = clampedDir;
                }

                if (_nowMs >= _bqBoundaryToastCooldownMs)
                {
                    _bqBoundaryToastCooldownMs = _nowMs + 2500;
                    string friend = BeginnerQuestRules.CharacterDisplayName(_setup.FriendId ?? string.Empty);
                    ShowDialogue(friend, "聚落外還有野生宙獸出沒！先留在聚落聽我介紹並挑好御三家再出發吧！");
                }
            }

            if (_bqTracker.Stage == BeginnerQuestStage.FriendWorldIntro)
            {
                float d = math.distance(playerDir, _bqFriendNpcDir) * radius;
                if (d <= VillageInteractRadiusM)
                {
                    _nearestBeginnerTarget = 0;
                }
            }
            else if (_bqTracker.Stage == BeginnerQuestStage.StarterSelect)
            {
                float best = VillageInteractRadiusM;
                for (int i = 0; i < _bqStarterStations.Count; i++)
                {
                    float d = math.distance(playerDir, _bqStarterStations[i].Dir) * radius;
                    if (d <= best)
                    {
                        best = d;
                        _nearestBeginnerTarget = i + 1;
                    }
                }
            }
        }

        private bool HasBeginnerVillagePrompt() => _nearestBeginnerTarget >= 0;

        private string BeginnerVillagePromptText()
        {
            if (_nearestBeginnerTarget == 0)
            {
                string friend = BeginnerQuestRules.CharacterDisplayName(_setup.FriendId ?? string.Empty);
                return $"與好友「{friend}」對話";
            }

            int idx = _nearestBeginnerTarget - 1;
            if (idx >= 0 && idx < _bqStarterStations.Count)
            {
                return $"查看御三家「{_copy.Name(_bqStarterStations[idx].Def.Id)}」";
            }

            return null;
        }

        private bool TryBeginnerVillageInteract()
        {
            if (!_setup.IsBeginnerQuest || _bqTracker == null || !_bqTracker.IsVillageBoundaryLocked)
            {
                return false;
            }

            if (_bqTracker.Stage == BeginnerQuestStage.FriendWorldIntro && _nearestBeginnerTarget == 0)
            {
                AdvanceFriendVillageTour();
                return true;
            }

            if (_bqTracker.Stage == BeginnerQuestStage.StarterSelect && _nearestBeginnerTarget >= 1)
            {
                int idx = _nearestBeginnerTarget - 1;
                if (idx >= 0 && idx < _bqStarterStations.Count)
                {
                    OpenStarterChoiceOverlay(_bqStarterStations[idx].Def);
                    return true;
                }
            }

            return false;
        }

        private void AdvanceFriendVillageTour()
        {
            List<DialogueLine> tour = !string.IsNullOrEmpty(_setup.FriendId)
                ? BeginnerQuestWorldviewDialogues.BuildWorldviewTourDialogue(_setup.FriendId)
                : BeginnerQuestRules.VillageTourDialogue(string.Empty);
            if (!_bqTracker.AdvanceVillageTour(tour.Count))
            {
                return;
            }

            if (_bqTracker.Stage == BeginnerQuestStage.FriendWorldIntro && _bqTracker.VillageTourStep < tour.Count)
            {
                DialogueLine line = tour[_bqTracker.VillageTourStep];
                ShowDialogue(line.Speaker, ResolveBeginnerDialogue(line));
            }
            else if (_bqTracker.Stage == BeginnerQuestStage.StarterSelect)
            {
                RecordStoryFlagSingle(StoryFlags.Ch00S01Awakened);
                SpawnStarterStations(_toonShader);
                string friend = BeginnerQuestRules.CharacterDisplayName(_setup.FriendId ?? string.Empty);
                ShowDialogue(friend, "好了，這三隻就是這次的新手御三家！走近看看並挑選你喜歡的夥伴吧！");
            }
        }

        private bool TryClickBeginnerStarterInWorld()
        {
            if (_setup == null || !_setup.IsBeginnerQuest || _bqTracker == null ||
                _bqTracker.Stage != BeginnerQuestStage.StarterSelect || _bqStarterStations.Count == 0 ||
                _serviceOverlayOpen || _rig == null || _rig.Camera == null)
            {
                return false;
            }

            if (UnityEngine.InputSystem.Mouse.current == null ||
                !UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame)
            {
                return false;
            }

            if (_hud != null && _hud.IsPointerOverInteractiveButton)
            {
                return false;
            }

            Ray ray = _rig.Camera.ScreenPointToRay(UnityEngine.InputSystem.Mouse.current.position.ReadValue());
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _bqStarterStations.Count; i++)
            {
                Collider col = _bqStarterStations[i].ClickCollider;
                if (col != null && col.Raycast(ray, out RaycastHit hit, 45f) && hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    best = i;
                }
            }

            if (best >= 0)
            {
                OpenStarterChoiceOverlay(_bqStarterStations[best].Def);
                return true;
            }

            return false;
        }

        private void EnsureStarterShowcase(IReadOnlyList<CreatureDef> choices, int initialIndex)
        {
            if (_starterShowcase == null)
            {
                _starterShowcase = new ModelShowcaseStage(_toonShader, _sceneryShader, _setup.CreatureModels);
                _starterShowcase.SetupStarters(choices);
            }
            _starterShowcaseIndex = Mathf.Clamp(initialIndex, 0, Math.Max(0, choices.Count - 1));
            _starterShowcase.SelectIndex(_starterShowcaseIndex);
        }

        private void DisposeStarterShowcase()
        {
            _starterShowcase?.Dispose();
            _starterShowcase = null;
        }

        private void OpenStarterChoiceOverlay(CreatureDef initialFocus)
        {
            IReadOnlyList<CreatureDef> choices = _setup.StarterChoices;
            if (choices == null || choices.Count == 0)
            {
                if (initialFocus == null) return;
                choices = new[] { initialFocus };
            }

            int initialIdx = 0;
            if (initialFocus != null)
            {
                for (int i = 0; i < choices.Count; i++)
                {
                    if (choices[i] == initialFocus || choices[i].Id == initialFocus.Id)
                    {
                        initialIdx = i;
                        break;
                    }
                }
            }

            EnsureStarterShowcase(choices, initialIdx);
            RenderStarterChoiceOverlay(choices);
        }

        private void RenderStarterChoiceOverlay(IReadOnlyList<CreatureDef> choices)
        {
            OpenServiceOverlay();
            _starterShowcaseIndex = Mathf.Clamp(_starterShowcaseIndex, 0, choices.Count - 1);
            CreatureDef selected = choices[_starterShowcaseIndex];

            var slots = new GameOverlayView.ShowcaseSlotLabel[choices.Count];
            for (int i = 0; i < choices.Count; i++)
            {
                CreatureDef c = choices[i];
                string el = c.Mastery.Count > 0 ? _copy.Element(c.Mastery[0].Element.ToString()) : string.Empty;
                slots[i] = new GameOverlayView.ShowcaseSlotLabel(_copy.Name(c.Id), $"{el} · LV{_progression.StarterLevel}");
            }

            string name = _copy.Name(selected.Id);
            string elemText = selected.Mastery.Count > 0 ? _copy.Element(selected.Mastery[0].Element.ToString()) : string.Empty;
            string moveName = selected.SignatureMove != null ? _copy.Name(selected.SignatureMove.Id) : string.Empty;
            string friendId = _setup.FriendId ?? string.Empty;
            string rivalId = _setup.RivalId ?? string.Empty;
            string friendName = BeginnerQuestRules.CharacterDisplayName(friendId);
            string rivalName = BeginnerQuestRules.CharacterDisplayName(rivalId);

            (string rivalLine, string friendLine) = BeginnerQuestRules.AssignStarterLines(selected.LineId);
            string friendStarterName = FindStarterChoiceName(choices, friendLine);
            string rivalStarterName = FindStarterChoiceName(choices, rivalLine);
            Texture2D friendPortrait = !string.IsNullOrEmpty(friendId) ? Thumbnails().GetCharacter(friendId) : null;

            string body =
                $"你正在查看【{name}】（{elemText} · LV{_progression.StarterLevel} · 招牌招式：{moveName}）。\n" +
                $"如果你選擇「{name}」，我會帶走「{friendStarterName}」並立刻與你展開 1vs1 對戰教學；" +
                $"而宿敵「{rivalName}」則會帶走剋制你的「{rivalStarterName}」。決定好就是牠了嗎？";

            _serviceOverlay.Show("選擇你的初始夥伴", "點擊上方 3D 御三家模型或名牌查看各隻夥伴，決定後立即展開 1vs1 對戰！");
            _serviceOverlay.AddShowcaseStage(
                _starterShowcase,
                slots,
                _starterShowcaseIndex,
                hit =>
                {
                    _starterShowcaseIndex = Mathf.Clamp(hit, 0, choices.Count - 1);
                    RenderStarterChoiceOverlay(choices);
                },
                $"好友「{friendName}」",
                body,
                friendPortrait,
                ($"決定就是「{name}」！", () =>
                {
                    CloseServiceOverlay();
                    ConfirmInWorldStarter(selected);
                }, true, true),
                ("先回聚落再看看", CloseServiceOverlay, true, false));

            _serviceOverlay.AddFooterButton("先回聚落再看看", CloseServiceOverlay, false);
        }

        private string FindStarterChoiceName(IReadOnlyList<CreatureDef> choices, string lineId)
        {
            for (int i = 0; i < choices.Count; i++)
            {
                if (choices[i].LineId == lineId) return _copy.Name(choices[i].Id);
            }
            return lineId;
        }

        private void ConfirmInWorldStarter(CreatureDef chosen)
        {
            if (_bqTracker == null || _bqTracker.Stage != BeginnerQuestStage.StarterSelect)
            {
                return;
            }

            CreatureDef friendStarter = null;
            CreatureDef rivalStarter = null;
            int starterId = 1;

            if (_setup.Services != null)
            {
                string charId = !string.IsNullOrEmpty(_setup.PlayerCharacterId)
                    ? _setup.PlayerCharacterId
                    : BeginnerQuestRules.CharacterRing[0];
                _setup.Services.RecordStarterChoice(charId, chosen, out friendStarter, out rivalStarter, out starterId);
            }
            else if (_setup.StarterChoices != null)
            {
                (string rivalLine, string friendLine) = BeginnerQuestRules.AssignStarterLines(chosen.LineId);
                for (int i = 0; i < _setup.StarterChoices.Count; i++)
                {
                    CreatureDef candidate = _setup.StarterChoices[i];
                    if (candidate.LineId == rivalLine) rivalStarter = candidate;
                    else if (candidate.LineId == friendLine) friendStarter = candidate;
                }
            }

            friendStarter ??= chosen;
            rivalStarter ??= chosen;

            int starterExp = _progression.XpThreshold(_progression.StarterLevel);
            _setup.Party = new List<CreatureDef> { chosen };
            _setup.PartyIds = new List<int> { starterId };
            _setup.PartyExp = new List<int> { starterExp };
            _partyExp = new[] { starterExp };
            _setup.FriendStarter = friendStarter;
            _setup.RivalStarter = rivalStarter;

            EncounterUnit unit = AddEquippedPartyCreature(0);
            _partyUnits.Add(unit.Id);
            _carriedRoster?.TryInclude(starterId);
            CreateView(unit, SpawnRole.Normal);

            var roster = new List<int> { unit.Id };
            _team = new TeamState(roster, _balance.SwitchCooldownMs);
            _team.SetPool(roster);
            _encounter.SetPlayerHpPool(_team.Pool);

            if (chosen.FieldUtility != FieldUtility.None) _utilities.Add(chosen.FieldUtility);
            foreach (ElementValue mastery in chosen.Mastery) _partyElements.Add(mastery.Element);
            SyncEnabledUtilitiesWithRoster();
            ApplyUtilities();

            DisposeBeginnerVillage();
            _bqTracker.OnStarterChosen();
            RecordStoryFlagSingle(StoryFlags.Ch00S02StarterPicked);
            SummonOpening();
        }

        private void DisposeBeginnerVillage()
        {
            if (_bqFriendNpcRoot != null)
            {
                Destroy(_bqFriendNpcRoot);
                _bqFriendNpcRoot = null;
            }
            _bqFriendNpcStride = null;
            for (int i = 0; i < _bqFriendNpcOwned.Count; i++)
            {
                if (_bqFriendNpcOwned[i] != null) Destroy(_bqFriendNpcOwned[i]);
            }
            _bqFriendNpcOwned.Clear();

            for (int i = 0; i < _bqStarterStations.Count; i++)
            {
                StarterStationVisual s = _bqStarterStations[i];
                s.View?.Dispose();
                if (s.Root != null) Destroy(s.Root);
                for (int o = 0; o < s.Owned.Count; o++)
                {
                    if (s.Owned[o] != null) Destroy(s.Owned[o]);
                }
            }
            _bqStarterStations.Clear();
            DisposeStarterShowcase();
            _nearestBeginnerTarget = -1;
        }

        private void DisposeLobbyGatekeepers()
        {
            for (int i = 0; i < _lobbyGatekeepers.Count; i++)
            {
                LobbyGatekeeperState gate = _lobbyGatekeepers[i];
                if (gate.Root != null)
                {
                    Destroy(gate.Root);
                }

                for (int o = 0; o < gate.Owned.Count; o++)
                {
                    if (gate.Owned[o] != null)
                    {
                        Destroy(gate.Owned[o]);
                    }
                }
            }

            _lobbyGatekeepers.Clear();
            _nearestGatekeeperIndex = -1;
        }
    }
}
