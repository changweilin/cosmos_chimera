using System;
using System.Collections.Generic;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Settlement resident interaction (trade / heal / banter / wayfinding via <see cref="NpcDialogueSelector"/>)
    /// and road/camp NPC wiring (P3-18).
    /// </summary>
    public sealed partial class RunSession
    {
        private const float ResidentInteractRadiusM = 3.2f;

        private RunRoadCampNpcs _roadCampNpcs;
        private RoadCampNpcView _roadCampNpcView;
        private readonly List<string> _recentResidentDialogueIds = new List<string>(8);
        private int _residentDialogueTurn;

        // Deterministic conditional banter corpus resolved through NpcDialogueSelector (P3-18).
        private static readonly NpcDialogueEntry[] ResidentBanterCorpus =
        {
            new NpcDialogueEntry("res_merchant_day", "resident", "今天貨源充足，需要補給裝備或出清素材隨時找我。", professionId: "merchant", timeOfDay: "day"),
            new NpcDialogueEntry("res_merchant_night", "resident", "入夜後外頭的夜行宙獸會變多，出城前多帶點回復道具吧。", professionId: "merchant", timeOfDay: "night"),
            new NpcDialogueEntry("res_healer_any", "resident", "你的宙獸看起來有點疲憊了？交給我來照料吧。", professionId: "healer"),
            new NpcDialogueEntry("res_cleric_any", "resident", "願星光庇佑你的旅途，疲累時隨時回來休息。", professionId: "cleric"),
            new NpcDialogueEntry("res_guard_any", "resident", "城牆外最近不太平靜，我來為你標示前方的聚落方向吧。", professionId: "guard"),
            new NpcDialogueEntry("res_leader_any", "resident", "歡迎來到我們的聚落，這顆星球還有不少未知區域等你探索。", professionId: "leader"),
            new NpcDialogueEntry("res_scholar_any", "resident", "這顆星球的氣候與地貌息息相關，多留意天氣變化對宙獸的影響。", professionId: "scholar"),
            new NpcDialogueEntry("res_artisan_any", "resident", "好材料才能鍛造好裝備，採集到的礦石和珠寶別忘了善加利用。", professionId: "artisan"),
            new NpcDialogueEntry("res_farmer_any", "resident", "今年的收成看季節臉色，農田裡有時能發現罕見的食材。", professionId: "farmer"),
            new NpcDialogueEntry("res_fisher_any", "resident", "海風變強時浪頭就會打上岸，水系宙獸在雨天特別有精神。", professionId: "fisher"),
            new NpcDialogueEntry("res_miner_any", "resident", "高山與峽谷裡藏著不少礦脈，土或金屬性招式一擊就能採下原礦。", professionId: "miner"),
            new NpcDialogueEntry("res_rain_any", "resident", "這場雨下得真大，水屬性宙獸應該會非常活躍吧。", weatherId: "rain"),
            new NpcDialogueEntry("res_blizzard_any", "resident", "大雪紛飛，路面會積雪打滑，記得做好防寒準備。", weatherId: "blizzard"),
            new NpcDialogueEntry("res_night_any", "resident", "夜幕降臨了，影屬性的氣息變濃，走路可得看清前方。", timeOfDay: "night"),
            new NpcDialogueEntry("res_generic_1", "resident", "旅人你好！今天也是適合與宙獸一同冒險的好日子。"),
            new NpcDialogueEntry("res_generic_2", "resident", "聽說遠方的奇觀地標藏著強大的試煉，你有去挑戰過嗎？"),
            new NpcDialogueEntry("res_generic_3", "resident", "不同地貌孕育出截然不同的生態，多觀察牠們的習性會有收穫。"),
            new NpcDialogueEntry("road_traveler_1", "road", "沿著這條大路往前走就能抵達下一座聚落，一路順風！"),
            new NpcDialogueEntry("road_traveler_2", "road", "我在各地往返行商，路上偶爾會遇見野外營地可以歇腳。"),
            new NpcDialogueEntry("camp_traveler_1", "camp", "烤烤火歇口氣吧，野外露營雖然簡陋但總比淋雨強。"),
            new NpcDialogueEntry("camp_traveler_2", "camp", "我們在營地備了些補給與草藥，需要交易或治療儘管說。"),
        };

        internal int RoadCampNpcCountForTests => _roadCampNpcs?.Npcs.Count ?? 0;

        private void ConfigureRoadCampNpcs(in PlanetConfig config, Func<float3, bool> isStandable,
            Func<float3, float> groundAltitude, Shader toonShader, Shader sceneryShader)
        {
            if (_setup.IsBeginnerQuest || _plan == null || _layout == null)
            {
                return;
            }

            _roadCampNpcs = RoadCampNpcPlanner.Generate(config, _plan, _layout, _populace, isStandable);
            if (_roadCampNpcs.Npcs.Count == 0 || toonShader == null)
            {
                return;
            }

            var root = new GameObject("RoadCampNpcs");
            root.transform.SetParent(transform, false);
            _roadCampNpcView = root.AddComponent<RoadCampNpcView>();
            _roadCampNpcView.Configure(config, _roadCampNpcs, groundAltitude, toonShader, sceneryShader,
                _setup.PlanetType.Id, _setup.Seed, () => PlayerPosition());
        }

        private void StepRoadCampNpcs(float dt)
        {
            if (_roadCampNpcView == null || TrialInside || TunnelInside)
            {
                return;
            }

            _roadCampNpcView.Sync(_nowMs, dt);
        }

        private bool TryResidentOrRoadCampInteract()
        {
            if (TrialInside || TunnelInside || (_team != null && _team.InCombat) ||
                _encounter.HasActiveTrainerBattle || HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return false;
            }

            Vector3 playerPos = (Vector3)PlayerPosition();

            // 1. Check settlement residents first.
            if (_populaceView != null && _populace != null)
            {
                int resIdx = _populaceView.NearestResidentIndex(playerPos, ResidentInteractRadiusM);
                if (resIdx >= 0 && resIdx < _populace.Residents.Count && !_populace.IsFleeing(resIdx, _nowMs))
                {
                    InteractWithSettlementResident(resIdx, playerPos);
                    return true;
                }
            }

            // 2. Check road travelers and wilderness camp NPCs.
            if (_roadCampNpcView != null && _roadCampNpcs != null)
            {
                int rcIdx = _roadCampNpcView.NearestNpcIndex(playerPos, ResidentInteractRadiusM);
                if (rcIdx >= 0 && rcIdx < _roadCampNpcs.Npcs.Count && !_roadCampNpcs.IsFleeing(rcIdx, _nowMs))
                {
                    InteractWithRoadCampNpc(rcIdx, playerPos);
                    return true;
                }
            }

            return false;
        }

        private void InteractWithSettlementResident(int residentIndex, Vector3 playerPos)
        {
            RunResident r = _populace.Residents[residentIndex];
            _populaceView.TriggerResidentAction(residentIndex, NpcAction.TalkGesture, 1.5f);
            FaceResidentToward(residentIndex, playerPos);

            if (r.Role == NpcRole.Merchant)
            {
                var placement = new SettlementNpcPlacement(
                    r.Settlement, SettlementNpcRole.Merchant, r.Direction, r.Facing, "merchant");
                _npcFeedback = SelectNpcBanter("resident", r.Race, r.Role, r.Seed);
                OpenMainWorldNpcOverlay(placement);
                return;
            }

            if (r.Role == NpcRole.Healer || r.Role == NpcRole.Cleric)
            {
                var placement = new SettlementNpcPlacement(
                    r.Settlement, SettlementNpcRole.Healer, r.Direction, r.Facing, "healer");
                _npcFeedback = SelectNpcBanter("resident", r.Race, r.Role, r.Seed);
                OpenMainWorldNpcOverlay(placement);
                return;
            }

            string line = SelectNpcBanter("resident", r.Race, r.Role, r.Seed);
            if (r.Role == NpcRole.Guard || r.Role == NpcRole.Leader)
            {
                string wayfind = TryRevealNearestUndiscoveredSettlement(r.Settlement);
                if (!string.IsNullOrEmpty(wayfind))
                {
                    line = line + " " + wayfind;
                }
            }

            Toast($"{RoleLabel(r.Role)}：{line}");
        }

        private void InteractWithRoadCampNpc(int npcIndex, Vector3 playerPos)
        {
            RoadCampNpc npc = _roadCampNpcs.Npcs[npcIndex];
            _roadCampNpcView.TriggerTalk(npcIndex, playerPos);

            string group = npc.Kind == RoadCampNpcKind.RoadTraveler ? "road" : "camp";
            if (npc.Kind == RoadCampNpcKind.CampMerchant)
            {
                var placement = new SettlementNpcPlacement(
                    0, SettlementNpcRole.Merchant, npc.HomeDirection, npc.Facing, "merchant");
                _npcFeedback = SelectNpcBanter(group, npc.Race, npc.Role, npc.Seed);
                OpenMainWorldNpcOverlay(placement);
                return;
            }

            if (npc.Kind == RoadCampNpcKind.CampHealer)
            {
                var placement = new SettlementNpcPlacement(
                    0, SettlementNpcRole.Healer, npc.HomeDirection, npc.Facing, "healer");
                _npcFeedback = SelectNpcBanter(group, npc.Race, npc.Role, npc.Seed);
                OpenMainWorldNpcOverlay(placement);
                return;
            }

            string line = SelectNpcBanter(group, npc.Race, npc.Role, npc.Seed);
            if (npc.Kind == RoadCampNpcKind.RoadTraveler)
            {
                string wayfind = TryRevealNearestUndiscoveredSettlement(-1);
                if (!string.IsNullOrEmpty(wayfind))
                {
                    line = line + " " + wayfind;
                }
            }

            Toast($"{RoleLabel(npc.Role)}：{line}");
        }

        private string SelectNpcBanter(string npcGroup, NpcRace race, NpcRole role, ulong npcSeed)
        {
            float3 dir = _rig != null ? _rig.Config.ToDirection(PlayerPosition()) : new float3(0f, 1f, 0f);
            string phase = _weather != null ? _weather.PhaseAt(dir, _nowMs).ToString().ToLowerInvariant() : "day";
            string weatherId = _playerWeather.Kind.ToString().ToLowerInvariant();
            var ctx = new NpcDialogueContext(
                npcGroup: npcGroup,
                raceId: race.ToString().ToLowerInvariant(),
                professionId: role.ToString().ToLowerInvariant(),
                timeOfDay: phase,
                weatherId: weatherId,
                storyPhase: "early",
                affinityTier: 0);
            _residentDialogueTurn++;
            return NpcDialogueSelector.SelectTextKey(
                ResidentBanterCorpus, ctx, unchecked((uint)npcSeed), _residentDialogueTurn, _recentResidentDialogueIds);
        }

        private void FaceResidentToward(int residentIndex, Vector3 targetWorldPos)
        {
            if (_populaceView == null || residentIndex < 0 || residentIndex >= _populaceView.Residents.Count) return;
            GameObject root = _populaceView.Residents[residentIndex];
            if (root == null) return;
            float3 up = _rig.Config.ToDirection((float3)root.transform.position);
            float3 toPlayer = (float3)targetWorldPos - (float3)root.transform.position;
            float3 tangent = toPlayer - up * math.dot(toPlayer, up);
            if (math.lengthsq(tangent) > 1e-6f)
            {
                root.transform.rotation = Quaternion.LookRotation((Vector3)math.normalize(tangent), (Vector3)up);
            }
        }

        private string TryRevealNearestUndiscoveredSettlement(int currentSettlement)
        {
            if (_layout == null || _layout.Settlements.Count == 0 || _rig == null)
            {
                return null;
            }

            float3 playerDir = _rig.Config.ToDirection(PlayerPosition());
            float radius = _rig.Config.Radius;
            int bestIdx = -1;
            float bestArc = float.MaxValue;
            for (int i = 0; i < _layout.Settlements.Count; i++)
            {
                if (i == currentSettlement) continue;
                RunSettlement s = _layout.Settlements[i];
                if (s.Kind == SettlementKind.Ruins || s.Kind == SettlementKind.Lair) continue;
                if (_discoveredSettlements.Contains(i)) continue;
                float arc = math.acos(math.clamp(math.dot(playerDir, s.Center), -1f, 1f)) * radius;
                if (arc < bestArc)
                {
                    bestArc = arc;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                return null;
            }

            _discoveredSettlements.Add(bestIdx);
            return $"（已標記前方約 {Mathf.RoundToInt(bestArc)} m 處的聚落）";
        }

        private static string RoleLabel(NpcRole role) => role switch
        {
            NpcRole.Merchant => "商人",
            NpcRole.Healer => "治療師",
            NpcRole.Cleric => "祭司",
            NpcRole.Guard => "守衛",
            NpcRole.Leader => "聚落領袖",
            NpcRole.Scholar => "學者",
            NpcRole.Artisan => "工匠",
            NpcRole.Farmer => "農夫",
            NpcRole.Fisher => "漁夫",
            NpcRole.Miner => "礦工",
            NpcRole.Forager => "旅人",
            NpcRole.Laborer => "搬運工",
            NpcRole.Performer => "藝人",
            _ => "居民",
        };
    }
}
