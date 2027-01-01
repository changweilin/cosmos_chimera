using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Lobby
{
    /// <summary>Thematic category of a field-utility side quest.</summary>
    /// <remarks>REQ: docs/design/field-utility-side-quests.md. Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum SideQuestCategory
    {
        Exploration = 0,
        CombatAndCapture = 1,
        GatheringAndEcology = 2,
        CookingAndProcessing = 3,
        ForgingAndSmelting = 4,
        WeavingAndDyeing = 5,
        WoodworkAndJewelry = 6,
        EnchantingAndArcana = 7,
    }

    /// <summary>Static specification for one of the 60 field-utility side quests.</summary>
    /// <remarks>REQ: docs/design/field-utility-side-quests.md. Pre: constructed via catalog. Post: immutable record. Side effects: none.</remarks>
    public readonly struct SideQuestSpec
    {
        /// <summary>Stable snake_case quest identifier (<c>side_*</c>).</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string Id { get; }

        /// <summary>Unlocked field utility move or trait.</summary>
        /// <remarks>Pre: none. Post: defined FieldUtility. Side effects: none.</remarks>
        public FieldUtility Utility { get; }

        /// <summary>Side quest category.</summary>
        /// <remarks>Pre: none. Post: defined SideQuestCategory. Side effects: none.</remarks>
        public SideQuestCategory Category { get; }

        /// <summary>Chinese display title.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string Title { get; }

        /// <summary>Utility star rating (1 or 2).</summary>
        /// <remarks>Pre: none. Post: 1 or 2. Side effects: none.</remarks>
        public int StarRating { get; }

        /// <summary>True for active field Move (符籙卡片); false for passive field Trait (琉璃珠).</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsMove { get; }

        /// <summary>Aligned element summary (1–3 elements).</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string AlignedElements { get; }

        /// <summary>Quest giver character id (<c>chr_quest_*</c>).</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string GiverCharacterId { get; }

        /// <summary>Quest giver display name.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string GiverName { get; }

        /// <summary>Quest giver origin &amp; background label.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string GiverOrigin { get; }

        /// <summary>Associated companion species line id.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string CreatureLineId { get; }

        /// <summary>Preferred Mother Planet settlement index (0..8) hosting this side quest.</summary>
        /// <remarks>Pre: none. Post: in 0..8. Side effects: none.</remarks>
        public int PreferredSettlementIndex { get; }

        /// <summary>Minimum unlocked planet size required before this side quest becomes active.</summary>
        /// <remarks>Pre: none. Post: defined PlanetSize. Side effects: none.</remarks>
        public PlanetSize RequiredMinSize { get; }

        /// <summary>Concise summary of the side quest objective and utility reward.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string Summary { get; }

        /// <summary>Actionable hint pointing to the settlement hub, NPC giver, aligned elements, and species line.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string Hint { get; }

        /// <summary>Creates a side quest specification.</summary>
        /// <remarks>
        /// Pre: id, title, alignedElements, giverCharacterId, giverName, giverOrigin, creatureLineId, summary, hint non-empty;
        ///      utility != FieldUtility.None; starRating in 1..2; preferredSettlementIndex in 0..8; enums defined.
        /// Post: fields assigned. Side effects: none.
        /// </remarks>
        public SideQuestSpec(
            string id,
            FieldUtility utility,
            SideQuestCategory category,
            string title,
            int starRating,
            bool isMove,
            string alignedElements,
            string giverCharacterId,
            string giverName,
            string giverOrigin,
            string creatureLineId,
            int preferredSettlementIndex,
            PlanetSize requiredMinSize,
            string summary,
            string hint)
        {
            Contract.Requires(!string.IsNullOrEmpty(id), "id must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility) && utility != FieldUtility.None, "utility must be defined non-None");
            Contract.Requires(Enum.IsDefined(typeof(SideQuestCategory), category), "category must be defined");
            Contract.Requires(!string.IsNullOrEmpty(title), "title must be non-empty");
            Contract.Requires(starRating == 1 || starRating == 2, "starRating must be 1 or 2");
            Contract.Requires(!string.IsNullOrEmpty(alignedElements), "alignedElements must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(giverCharacterId), "giverCharacterId must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(giverName), "giverName must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(giverOrigin), "giverOrigin must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(creatureLineId), "creatureLineId must be non-empty");
            Contract.Requires(preferredSettlementIndex >= 0 && preferredSettlementIndex < 9, "preferredSettlementIndex must be in 0..8");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), requiredMinSize), "requiredMinSize must be defined");
            Contract.Requires(!string.IsNullOrEmpty(summary), "summary must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(hint), "hint must be non-empty");

            Id = id;
            Utility = utility;
            Category = category;
            Title = title;
            StarRating = starRating;
            IsMove = isMove;
            AlignedElements = alignedElements;
            GiverCharacterId = giverCharacterId;
            GiverName = giverName;
            GiverOrigin = giverOrigin;
            CreatureLineId = creatureLineId;
            PreferredSettlementIndex = preferredSettlementIndex;
            RequiredMinSize = requiredMinSize;
            Summary = summary;
            Hint = hint;
        }
    }

    /// <summary>Runtime evaluation of one side quest against current progression.</summary>
    /// <remarks>Pre: constructed via <see cref="SideQuestCatalog.BuildStatuses"/>. Post: immutable record. Side effects: none.</remarks>
    public readonly struct SideQuestStatus
    {
        /// <summary>Underlying specification.</summary>
        /// <remarks>Pre: none. Post: valid SideQuestSpec. Side effects: none.</remarks>
        public SideQuestSpec Spec { get; }

        /// <summary>True when prerequisites (tutorial + minimum planet tier) are met.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool Unlocked { get; }

        /// <summary>True when this side quest has been recorded as completed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool Completed { get; }

        /// <summary>Creates a side quest status entry.</summary>
        /// <remarks>Pre: none. Post: fields assigned. Side effects: none.</remarks>
        public SideQuestStatus(SideQuestSpec spec, bool unlocked, bool completed)
        {
            Spec = spec;
            Unlocked = unlocked;
            Completed = completed;
        }
    }

    /// <summary>
    /// Complete registry of all 60 field-utility side quests from <c>docs/design/field-utility-side-quests.md</c>.
    /// </summary>
    /// <remarks>
    /// REQ: docs/design/field-utility-side-quests.md.
    /// Pre: none. Post: immutable 60-entry catalog with 1-to-1 FieldUtility coverage. Side effects: none.
    /// </remarks>
    public static class SideQuestCatalog
    {
        private static readonly SideQuestSpec[] Specs =
        {
            Q("open_obstacle", FieldUtility.OpenObstacle, SideQuestCategory.Exploration, "開山破壁", 2, true,
                "土／金／火", "chr_quest_open_obstacle", "羅克·鐵砧", "晶礦星峽谷／工業", "line_earth_pillarbeast",
                2, PlanetSize.Moon, "破除阻擋道路與地城捷徑的巨岩／封鎖物。"),
            Q("dive", FieldUtility.Dive, SideQuestCategory.Exploration, "深淵潛行", 2, true,
                "水／影", "chr_quest_dive", "莫阿娜·卡伊", "風暴星海岸／商貿", "line_water_whalemaelstrom",
                2, PlanetSize.Moon, "解鎖下潛超過 1 m 的深海移動與深海城市通行。"),
            Q("swim", FieldUtility.Swim, SideQuestCategory.Exploration, "破浪渡礁", 1, true,
                "水／冰", "chr_quest_swim", "汐音·浪矢", "風暴星群島／商貿", "ch_1st_batch_frostblade_penguin",
                1, PlanetSize.Asteroid, "協助隊伍高速橫渡水面、過河與登入離島。"),
            Q("fly", FieldUtility.Fly, SideQuestCategory.Exploration, "乘風登島", 2, true,
                "風／光／火", "chr_quest_fly", "伊卡洛·索爾", "風暴星高地／蒸汽龐克", "ch_1st_batch_wind_bird",
                6, PlanetSize.Planet, "於平流層以下高空飛行滑翔，跨越峽谷、水域與空島。"),
            Q("levitate", FieldUtility.Levitate, SideQuestCategory.Exploration, "星軌浮空", 2, true,
                "風／光／雷", "chr_quest_levitate", "莉拉·星軌", "風暴星高軌道／未來太空", "line_wind_fluteglider",
                6, PlanetSize.Planet, "無視地表沼澤深沙懲罰，並突破平流層前往太空站（1.25 R）。"),
            Q("mount", FieldUtility.Mount, SideQuestCategory.Exploration, "疾馳草原", 1, true,
                "雷／土", "chr_quest_mount", "巴圖·風蹄", "晶礦星草原／農耕", "line_thunder_redburrower",
                0, PlanetSize.Asteroid, "騎乘宙獸高速移動並免疫地貌基礎減速。"),
            Q("quick_escape", FieldUtility.QuickEscape, SideQuestCategory.Exploration, "電光脫身", 1, true,
                "雷／影／風", "chr_quest_quick_escape", "影丸·疾風", "晨昏星密林／商貿", "line_thunder_arclynx",
                2, PlanetSize.Asteroid, "遇見強敵時強制脫離非 BOSS 野生戰鬥並拉開安全距離。"),
            Q("party_stealth", FieldUtility.PartyStealth, SideQuestCategory.Exploration, "無聲潛行", 1, true,
                "影／木／風", "chr_quest_party_stealth", "薇拉·暮紗", "晨昏星古林／商貿", "line_shadow_ironsteed",
                8, PlanetSize.Moon, "開啟隊伍潛行，大幅縮短野生領域偵測距離以利繞背先手。"),

            Q("catch_rate_up", FieldUtility.CatchRateUp, SideQuestCategory.CombatAndCapture, "精準收服", 1, false,
                "金／光／木", "chr_quest_catch_rate_up", "奧利佛·鐘擺", "晶礦星都市／蒸汽龐克", "ch_1st_batch_chrono_beetle",
                0, PlanetSize.Asteroid, "提升投擲收服器皿時的基礎成功率。"),
            Q("steal_item", FieldUtility.StealItem, SideQuestCategory.CombatAndCapture, "暗影探囊", 2, true,
                "影／雷", "chr_quest_steal_item", "菲利克斯·夜鑰", "晨昏星市集／商貿", "line_shadow_magpie",
                2, PlanetSize.Moon, "於戰鬥前後對目標竊取 1 份屬性素材或消耗品。"),
            Q("prevent_escape", FieldUtility.PreventEscape, SideQuestCategory.CombatAndCapture, "霜封退路", 1, false,
                "冰／影", "chr_quest_prevent_escape", "希芙·凍鎖", "冰晶星苔原／工業", "line_ice_frostbeast",
                1, PlanetSize.Asteroid, "延長野生宙獸脫戰距離，避免稀有目標逃逸重置。"),
            Q("scout_potential", FieldUtility.ScoutPotential, SideQuestCategory.CombatAndCapture, "真視洞察", 1, false,
                "光／金／雷", "chr_quest_scout_potential", "納比勒·星盤", "晶礦星觀星台／未來太空", "ch_1st_batch_light_khepri",
                0, PlanetSize.Asteroid, "接近未開戰野生宙獸時預覽弱點抗性、個體潛力與掉落物。"),
            Q("egg_hatch_boost", FieldUtility.EggHatchBoost, SideQuestCategory.CombatAndCapture, "恆溫育雛", 1, false,
                "火／光", "chr_quest_egg_hatch_boost", "梅琳·育雛", "翠綠星牧場／農耕", "line_fire_hearthhen",
                0, PlanetSize.Asteroid, "結算探索時加速孵蛋所內宙獸蛋的孵化進度。"),
            Q("weather_control", FieldUtility.WeatherControl, SideQuestCategory.CombatAndCapture, "呼風喚雨", 2, true,
                "風／水／火", "chr_quest_weather_control", "阿娜伊·雲巫", "風暴星高原／高原觀象", "line_wind_mistwing",
                3, PlanetSize.Moon, "主動切換當前區域天氣至目標天象（共用冷卻 180 秒）。"),
            Q("ice_stride", FieldUtility.IceStride, SideQuestCategory.CombatAndCapture, "冰面踏行", 1, false,
                "冰／水", "chr_quest_ice_stride", "尤里·冰刃", "冰晶星冰湖／商貿", "line_ice_skateray",
                1, PlanetSize.Asteroid, "免疫冰原低摩擦打滑並提升冰面機動控制力。"),
            Q("weather_ward", FieldUtility.WeatherWard, SideQuestCategory.CombatAndCapture, "天象庇護", 1, false,
                "冰／雷／水", "chr_quest_weather_ward", "索菲亞·避雷", "冰晶星海岸燈塔／工業", "line_water_auroraturtle",
                7, PlanetSize.Moon, "減輕極端天氣對隊伍造成的負面視野與行動減益。"),

            Q("cast_net", FieldUtility.CastNet, SideQuestCategory.GatheringAndEcology, "千網豐收", 1, true,
                "水", "chr_quest_cast_net", "馬可·漁網", "風暴星漁港／農耕", "line_water_netpelican",
                1, PlanetSize.Asteroid, "於水域撒網批次撈捕大量平價水產食材。"),
            Q("hunt_ground", FieldUtility.HuntGround, SideQuestCategory.GatheringAndEcology, "原野追獵", 2, true,
                "火／土／影", "chr_quest_hunt_ground", "肯亞·獅心", "熔岩星草原／原始獵手", "ch_1st_batch_solmane_lion",
                2, PlanetSize.Moon, "追獵陸棲野生生物取得地面高回復肉類食材。"),
            Q("hunt_sky", FieldUtility.HuntSky, SideQuestCategory.GatheringAndEcology, "蒼穹獵羽", 2, true,
                "風／雷", "chr_quest_hunt_sky", "亞爾·鷹眼", "風暴星懸崖／商貿", "line_wind_crossbowhawk",
                3, PlanetSize.Moon, "狩獵空域飛禽取得禽肉與蛋類蛋白食材。"),
            Q("set_trap", FieldUtility.SetTrap, SideQuestCategory.GatheringAndEcology, "巧陷採獲", 2, true,
                "土／影", "chr_quest_set_trap", "托比·巧手", "翠綠星林緣／原始設陷", "line_earth_trapspider",
                1, PlanetSize.Moon, "設置動物與昆蟲陷阱，提升定時收成與絲繭羽絨回收。"),
            Q("harvest_crops", FieldUtility.HarvestCrops, SideQuestCategory.GatheringAndEcology, "豐饒農田", 1, true,
                "木／土／水", "chr_quest_harvest_crops", "穗乃果·實", "翠綠星梯田／農耕", "line_wood_crownvine",
                0, PlanetSize.Asteroid, "於聚落農田與野生作物區收割穀物、塊莖與油料作物。"),
            Q("produce_milk", FieldUtility.ProduceMilk, SideQuestCategory.GatheringAndEcology, "晨露鮮乳", 1, false,
                "木／土", "chr_quest_produce_milk", "海蒂·牧鈴", "翠綠星高山牧場／農耕", "line_earth_milkyak",
                0, PlanetSize.Asteroid, "定期產出營養鮮乳，可直接飲用或投入料理加工。"),
            Q("forage_fungi", FieldUtility.ForageFungi, SideQuestCategory.GatheringAndEcology, "幽谷尋菇", 1, false,
                "影／土", "chr_quest_forage_fungi", "默林·菌叟", "晨昏星洞穴／農耕", "line_shadow_shroomtapir",
                2, PlanetSize.Asteroid, "於洞穴、沼澤與幽谷採集菌菇食材。"),
            Q("gather_essence", FieldUtility.GatherEssence, SideQuestCategory.GatheringAndEcology, "晶脈萃靈", 1, false,
                "土／冰／金", "chr_quest_gather_essence", "瑟蕾娜·晶脈", "晶礦星礦脈／工業", "ch_1st_batch_earth_golem",
                2, PlanetSize.Asteroid, "從礦脈與晶洞中額外萃取屬性精粹與結晶素材。"),
            Q("sense_treasure", FieldUtility.SenseTreasure, SideQuestCategory.GatheringAndEcology, "尋寶脈衝", 1, false,
                "金／雷／光", "chr_quest_sense_treasure", "傑克·尋金", "晶礦星遺跡／廢土", "line_metal_radarhound",
                4, PlanetSize.Moon, "釋放探測脈衝感應周圍隱藏寶箱、礦脈與高階掉落點。"),

            Q("campfire_revive", FieldUtility.CampfireRevive, SideQuestCategory.CookingAndProcessing, "營火復甦", 2, true,
                "火／光", "chr_quest_campfire_revive", "諾拉·星火", "熔岩星營地／農耕", "line_fire_baobabhearth",
                1, PlanetSize.Moon, "於營火處復甦昏厥的主力宙獸，延長野外續航。"),
            Q("culinary_prep", FieldUtility.CulinaryPrep, SideQuestCategory.CookingAndProcessing, "精細備料", 1, false,
                "冰／金／木", "chr_quest_culinary_prep", "克萊兒·備膳", "翠綠星小鎮／商貿", "line_metal_citadelbull",
                1, PlanetSize.Asteroid, "解鎖涼拌與研磨加工並提升料理品質產出。"),
            Q("chill_brew", FieldUtility.ChillBrew, SideQuestCategory.CookingAndProcessing, "冰鎮特調", 2, true,
                "冰／水", "chr_quest_chill_brew", "夏露·冰飲", "冰晶星市集／商貿", "ch_1st_batch_ice_snowman",
                1, PlanetSize.Moon, "無須生火即可調製冷湯與冰沙特調，賦予降溫與火抗。"),
            Q("ferment_cure", FieldUtility.FermentCure, SideQuestCategory.CookingAndProcessing, "歲月發酵", 1, false,
                "水／木／影", "chr_quest_ferment_cure", "高田·麴翁", "翠綠星山村／農耕", "line_wood_kegbadger",
                0, PlanetSize.Asteroid, "發酵熟成肉魚與乳品，大幅延長料理 Buff 時效。"),
            Q("smoke_dry", FieldUtility.SmokeDry, SideQuestCategory.CookingAndProcessing, "風乾燻製", 1, false,
                "風／火", "chr_quest_smoke_dry", "比約恩·燻肉", "冰晶星木屋／農耕", "line_wind_smokekestrel",
                3, PlanetSize.Asteroid, "將生鮮風乾燻製為耐放的便攜乾糧與燻果。"),

            Q("craft_smelt_fire", FieldUtility.CraftSmeltFire, SideQuestCategory.ForgingAndSmelting, "烈焰高爐", 1, false,
                "火", "chr_quest_craft_smelt_fire", "伊格納·熾爐", "熔岩星冶煉場／工業", "ch_1st_batch_fire_wisp",
                4, PlanetSize.Moon, "解鎖高爐火系冶煉工藝，協助穩定煉製礦錠。"),
            Q("craft_smelt_metal", FieldUtility.CraftSmeltMetal, SideQuestCategory.ForgingAndSmelting, "精煉壓鑄", 1, true,
                "金", "chr_quest_craft_smelt_metal", "漢斯·壓鑄", "晶礦星精煉廠／工業", "ch_1st_batch_metal_vault",
                4, PlanetSize.Moon, "解鎖精密金屬壓鑄熔煉配方與強化坯料。"),
            Q("craft_smith_metal", FieldUtility.CraftSmithMetal, SideQuestCategory.ForgingAndSmelting, "千錘百鍛", 1, false,
                "金", "chr_quest_craft_smith_metal", "芙蕾雅·銀砧", "晶礦星鐵匠鋪／商貿", "line_metal_anvilram",
                4, PlanetSize.Moon, "解鎖金屬性武器與工具的精密鍛造被動資格。"),
            Q("craft_smith_fire", FieldUtility.CraftSmithFire, SideQuestCategory.ForgingAndSmelting, "炎紋鍛造", 1, true,
                "火／金", "chr_quest_craft_smith_fire", "剛藏·炎鍛", "熔岩星鍛刀坊／農耕", "line_fire_bellowsboar",
                4, PlanetSize.Moon, "解鎖火屬性武器與炎紋鍛造工藝。"),
            Q("craft_smith_earth", FieldUtility.CraftSmithEarth, SideQuestCategory.ForgingAndSmelting, "岩骨重鍛", 1, true,
                "土／金", "chr_quest_craft_smith_earth", "達里奧·岩錘", "晶礦星採石場／工業", "line_earth_slagarmadillo",
                4, PlanetSize.Moon, "解鎖土／金重型武器與重裝錘具鍛造工藝。"),
            Q("repair_weapon", FieldUtility.RepairWeapon, SideQuestCategory.ForgingAndSmelting, "礪鋒整備", 1, true,
                "金／火", "chr_quest_repair_weapon", "鍛冶·鋒", "晶礦星鐵匠街／工業", "line_metal_whethound",
                4, PlanetSize.Moon, "於場外為武器開鋒整備，賦予隊伍與玩家限時攻擊增益（暴擊率 +10%、冷卻 -10%）。"),
            Q("repair_armor", FieldUtility.RepairArmor, SideQuestCategory.ForgingAndSmelting, "盾甲加固", 1, true,
                "金／木／土", "chr_quest_repair_armor", "布蘭卡·補甲", "晶礦星堡壘／商貿", "line_earth_rivetarmadillo",
                4, PlanetSize.Moon, "於場外加固盾牌與防具，賦予隊伍與玩家限時防禦增益（格擋減免 +10%、失衡槽容量 +20%）。"),
            Q("salvage_gear", FieldUtility.SalvageGear, SideQuestCategory.ForgingAndSmelting, "餘料再生", 1, false,
                "金／火／冰", "chr_quest_salvage_gear", "蓋爾·拆解", "晶礦星回收場／廢土", "line_metal_scrapmantis",
                4, PlanetSize.Moon, "拆解舊裝備時提高金屬與元素素材回收比例。"),

            Q("craft_weave_wood", FieldUtility.CraftWeaveWood, SideQuestCategory.WeavingAndDyeing, "蔓藤編織", 1, false,
                "木", "chr_quest_craft_weave_wood", "阿莉婭·麻織", "翠綠星林村／農耕", "line_wood_loomweaver",
                5, PlanetSize.Moon, "解鎖天然植物纖維編織工藝，製作輕便布料。"),
            Q("craft_weave_wind", FieldUtility.CraftWeaveWind, SideQuestCategory.WeavingAndDyeing, "御風紡紗", 1, true,
                "風", "chr_quest_craft_weave_wind", "瑟琳·雲紗", "風暴星風車鎮／商貿", "line_wind_silksparrow",
                5, PlanetSize.Moon, "解鎖風屬性輕盈雲紗紡織工藝。"),
            Q("craft_tailor_wood", FieldUtility.CraftTailorWood, SideQuestCategory.WeavingAndDyeing, "葉脈剪裁", 1, false,
                "木", "chr_quest_craft_tailor_wood", "菲奧娜·葉裁", "翠綠星林園／商貿", "line_wood_tailormantis",
                5, PlanetSize.Moon, "解鎖木屬性森系服飾與輕甲裁縫資格。"),
            Q("craft_tailor_shadow", FieldUtility.CraftTailorShadow, SideQuestCategory.WeavingAndDyeing, "夜幕縫製", 1, true,
                "影", "chr_quest_craft_tailor_shadow", "卡米拉·夜針", "晨昏星夜街／蒸汽龐克", "line_shadow_needlebat",
                5, PlanetSize.Moon, "解鎖影屬性夜裝與隱匿披風裁縫工藝。"),
            Q("craft_dye_wood", FieldUtility.CraftDyeWood, SideQuestCategory.WeavingAndDyeing, "草木染坊", 1, false,
                "木", "chr_quest_craft_dye_wood", "茜草·染月", "翠綠星染坊街／農耕", "line_wood_dyeslug",
                5, PlanetSize.Moon, "解鎖草木天然染料與服飾外觀染色工藝。"),
            Q("craft_dye_water", FieldUtility.CraftDyeWater, SideQuestCategory.WeavingAndDyeing, "水拓流彩", 1, true,
                "水", "chr_quest_craft_dye_water", "達尼·流彩", "風暴星水都／商貿", "line_water_marblingkoi",
                5, PlanetSize.Moon, "解鎖水拓流彩染製工藝，賦予水系外觀紋樣。"),
            Q("craft_dye_light", FieldUtility.CraftDyeLight, SideQuestCategory.WeavingAndDyeing, "星輝金箔染", 1, true,
                "光", "chr_quest_craft_dye_light", "奧羅拉·金箔", "晨昏星神殿區／商貿", "line_light_foilprism",
                5, PlanetSize.Moon, "解鎖聖光金箔染藝，製作高階光輝紋樣服裝。"),

            Q("craft_carpentry_wood", FieldUtility.CraftCarpentryWood, SideQuestCategory.WoodworkAndJewelry, "榫卯木藝", 1, false,
                "木", "chr_quest_craft_carpentry_wood", "良太·榫卯", "翠綠星木工坊／農耕", "ch_1st_batch_wood_puppet",
                0, PlanetSize.Asteroid, "解鎖傳統榫卯木工與木製工具器皿製作資格。"),
            Q("craft_carpentry_earth", FieldUtility.CraftCarpentryEarth, SideQuestCategory.WoodworkAndJewelry, "鐵木重構", 1, true,
                "土／木", "chr_quest_craft_carpentry_earth", "加雷斯·硬木", "晶礦星古木區／工業", "line_earth_petrifiedelk",
                2, PlanetSize.Moon, "解鎖石化硬木與重型結構木工製作工藝。"),
            Q("craft_carpentry_wind", FieldUtility.CraftCarpentryWind, SideQuestCategory.WoodworkAndJewelry, "風笛雕木", 1, true,
                "風／木", "chr_quest_craft_carpentry_wind", "盧卡·風笛", "翠綠星風谷／商貿", "line_wind_lyrebird",
                3, PlanetSize.Moon, "解鎖共鳴木器與風笛樂器雕刻工藝。"),
            Q("craft_jewelcraft_light", FieldUtility.CraftJewelcraftLight, SideQuestCategory.WoodworkAndJewelry, "聚光琢玉", 1, false,
                "光", "chr_quest_craft_jewelcraft_light", "瓦萊麗·鑽切", "晶礦星珠寶街／商貿", "line_light_gempeacock",
                5, PlanetSize.Moon, "解鎖聚光寶石切割與光屬性飾品鑲嵌資格。"),
            Q("craft_jewelcraft_earth", FieldUtility.CraftJewelcraftEarth, SideQuestCategory.WoodworkAndJewelry, "大地鑲嵌", 1, true,
                "土", "chr_quest_craft_jewelcraft_earth", "玉琳·琢翠", "晶礦星玉雕坊／商貿", "line_earth_jadeantelope",
                4, PlanetSize.Moon, "解鎖玉石與大地寶石鑲嵌製作工藝。"),
            Q("craft_jewelcraft_ice", FieldUtility.CraftJewelcraftIce, SideQuestCategory.WoodworkAndJewelry, "永凍冰雕", 1, true,
                "冰", "chr_quest_craft_jewelcraft_ice", "艾爾莎·冰琢", "冰晶星寶石窟／商貿", "line_ice_crystalermine",
                6, PlanetSize.Planet, "解鎖海藍寶與永凍冰晶飾品琢磨工藝。"),

            Q("craft_enchant_light", FieldUtility.CraftEnchantLight, SideQuestCategory.EnchantingAndArcana, "聖光銘刻", 1, false,
                "光", "chr_quest_craft_enchant_light", "賽義德·光銘", "晶礦星神廟書庫／遠古遺跡", "line_light_runecat",
                7, PlanetSize.Planet, "解鎖光屬性裝備符文銘刻附魔資格。"),
            Q("craft_enchant_fire", FieldUtility.CraftEnchantFire, SideQuestCategory.EnchantingAndArcana, "熾焰附魔", 1, true,
                "火", "chr_quest_craft_enchant_fire", "緋村·朱印", "熔岩星神社遺址／商貿", "line_fire_runepanda",
                4, PlanetSize.Moon, "解鎖火屬性武器裝備朱印附魔工藝。"),
            Q("craft_enchant_shadow", FieldUtility.CraftEnchantShadow, SideQuestCategory.EnchantingAndArcana, "幽影密契", 1, true,
                "影", "chr_quest_craft_enchant_shadow", "莫甘娜·墨契", "晨昏星秘儀塔／遠古遺跡", "ch_1st_batch_shadow_eye",
                8, PlanetSize.Planet, "解鎖影屬性裝備密契強化附魔工藝。"),
            Q("camp_beacon", FieldUtility.CampBeacon, SideQuestCategory.Exploration, "遠征烽火", 1, false,
                "雷／火／金", "chr_quest_camp_beacon", "雷歐·烽火", "風暴星邊境哨站／蒸汽龐克", "line_thunder_beaconowl",
                3, PlanetSize.Asteroid, "提升長距離探索與營地通訊信標辨識效果。"),
            Q("merchant_haggle", FieldUtility.MerchantHaggle, SideQuestCategory.Exploration, "商路議價", 1, false,
                "水／風", "chr_quest_merchant_haggle", "賽琳娜·算盤", "風暴星自由港／商貿", "line_water_pearlcrab",
                6, PlanetSize.Moon, "於聚落商人處購裝與交易時享有優惠議價加成。"),
            Q("cliff_climb", FieldUtility.CliffClimb, SideQuestCategory.Exploration, "絕壁攀登", 1, true,
                "土／風／冰", "chr_quest_cliff_climb", "凱伊·岩壁", "風暴星大斷崖／原始攀岩", "line_wind_cliffibex",
                2, PlanetSize.Asteroid, "在取得飛行前即可攀越陡峭斷崖與岩壁捷徑。"),
            Q("vessel_salvage", FieldUtility.VesselSalvage, SideQuestCategory.CombatAndCapture, "器皿餘韻", 1, false,
                "影／雷", "chr_quest_vessel_salvage", "諾克斯·回籠", "晨昏星暗巷／蒸汽龐克", "line_shadow_vesselcrow",
                5, PlanetSize.Moon, "投擲收服器皿失敗時有一定機率保留或回收部分器皿資源。"),
            Q("mentor_train", FieldUtility.MentorTrain, SideQuestCategory.CombatAndCapture, "戰技傳習", 1, false,
                "光／木", "chr_quest_mentor_train", "艾莉絲·教習", "翠綠星學院／現代", "line_light_mentorgriffin",
                1, PlanetSize.Asteroid, "增加探索結束結算時隊伍宙獸獲得的經驗值倍率。"),
            Q("illuminate", FieldUtility.Illuminate, SideQuestCategory.Exploration, "深闇破曉", 1, true,
                "光", "chr_quest_illuminate", "盧米埃·提燈", "晶礦星深坑／蒸汽龐克", "line_light_lanternmoth",
                8, PlanetSize.Moon, "擴大夜晚、洞穴、深海與永夜極地地城的照明可視範圍。"),
        };

        private static readonly Dictionary<string, SideQuestSpec> ById = BuildLookup();

        private static SideQuestSpec Q(
            string utilitySnakeId,
            FieldUtility utility,
            SideQuestCategory category,
            string title,
            int starRating,
            bool isMove,
            string alignedElements,
            string giverCharacterId,
            string giverName,
            string giverOrigin,
            string creatureLineId,
            int preferredSettlementIndex,
            PlanetSize requiredMinSize,
            string summary)
        {
            string kindText = isMove ? "生活主動技（符籙卡片）" : "生活被動技（琉璃珠）";
            int hubNum = preferredSettlementIndex + 1;
            string hint =
                $"委託人：{giverName}（{giverOrigin}）｜駐點建議：{hubNum} 號聚落周邊。" +
                $"\n能力類型：{kindText} · {starRating}★（契合屬性：{alignedElements}）。" +
                $"\n搭配宙獸系列：{creatureLineId}（於主世界／星隙星球收服或孵化對應屬性宙獸並完成角色試煉即可解鎖）。";

            return new SideQuestSpec(
                "side_" + utilitySnakeId,
                utility,
                category,
                title,
                starRating,
                isMove,
                alignedElements,
                giverCharacterId,
                giverName,
                giverOrigin,
                creatureLineId,
                preferredSettlementIndex,
                requiredMinSize,
                summary,
                hint);
        }

        private static Dictionary<string, SideQuestSpec> BuildLookup()
        {
            var map = new Dictionary<string, SideQuestSpec>(Specs.Length, StringComparer.Ordinal);
            for (int i = 0; i < Specs.Length; i++)
            {
                map.Add(Specs[i].Id, Specs[i]);
            }

            return map;
        }

        /// <summary>Ordered read-only list of all 60 field-utility side quests.</summary>
        /// <remarks>Pre: none. Post: length == 60, unique ids and unique FieldUtility values. Side effects: none.</remarks>
        public static IReadOnlyList<SideQuestSpec> All => Specs;

        /// <summary>Looks up a side quest by its stable <c>side_*</c> identifier.</summary>
        /// <remarks>Pre: none. Post: returns true and populates spec iff id exists. Side effects: none.</remarks>
        public static bool TryGet(string id, out SideQuestSpec spec)
        {
            if (string.IsNullOrEmpty(id))
            {
                spec = default;
                return false;
            }

            return ById.TryGetValue(id, out spec);
        }

        /// <summary>Builds evaluated unlock/completion statuses for all 60 side quests.</summary>
        /// <remarks>
        /// Pre: progress != null; maxUnlockedSize defined.
        /// Post: list of 60 SideQuestStatus matching <see cref="All"/> order.
        /// Side effects: allocates returned list.
        /// </remarks>
        public static List<SideQuestStatus> BuildStatuses(StoryProgressSnapshot progress, PlanetSize maxUnlockedSize)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), maxUnlockedSize), "maxUnlockedSize must be defined");

            var list = new List<SideQuestStatus>(Specs.Length);
            for (int i = 0; i < Specs.Length; i++)
            {
                SideQuestSpec spec = Specs[i];
                bool completed = progress.HasCompletedSideQuest(spec.Id);
                bool unlocked = completed || (progress.TutorialDone && (int)maxUnlockedSize >= (int)spec.RequiredMinSize);
                list.Add(new SideQuestStatus(spec, unlocked, completed));
            }

            return list;
        }

        /// <summary>Returns the Chinese display label for <paramref name="category"/>.</summary>
        /// <remarks>Pre: category defined. Post: non-empty string. Side effects: none.</remarks>
        public static string CategoryDisplayName(SideQuestCategory category)
        {
            Contract.Requires(Enum.IsDefined(typeof(SideQuestCategory), category), "category must be defined");
            return category switch
            {
                SideQuestCategory.Exploration => "探索與通行",
                SideQuestCategory.CombatAndCapture => "戰鬥與收服",
                SideQuestCategory.GatheringAndEcology => "採集與生態",
                SideQuestCategory.CookingAndProcessing => "料理與加工",
                SideQuestCategory.ForgingAndSmelting => "鍛造與修繕",
                SideQuestCategory.WeavingAndDyeing => "紡織與染製",
                SideQuestCategory.WoodworkAndJewelry => "木工與珠寶",
                SideQuestCategory.EnchantingAndArcana => "附魔與秘儀",
                _ => category.ToString(),
            };
        }
    }
}
