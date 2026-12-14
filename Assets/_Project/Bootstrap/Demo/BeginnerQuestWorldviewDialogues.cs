// ============================================================================
// SM-07 Patch — Complete 3-Protagonist Ring Worldview & Companion Dialogue Provider
// Target: Assets/_Project/Bootstrap/Demo/BeginnerQuestWorldviewDialogues.cs
// Enforces 3-protagonist ring (ye_chengxi -> luo_en -> yumori_sumiha -> ye_chengxi).
// Zero UnityEngine dependencies.
// ============================================================================
using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Supplies full worldview tour, starter choice, friend 1vs1, and 2vs2 boss+rival dialogues
    /// tailored to the active 3-protagonist ring assignment (葉澄汐 / 洛恩 / 雨森澄羽).
    /// </summary>
    /// <remarks>Pre: valid character ids from BeginnerQuestRules.CharacterRing. Post: non-empty dialogue lists. Side effects: none.</remarks>
    public static class BeginnerQuestWorldviewDialogues
    {
        /// <summary>Returns the canonical catchphrase localization key for a protagonist id.</summary>
        /// <remarks>Pre: characterId non-null. Post: stable localization key. Side effects: none.</remarks>
        public static string CatchphraseKey(string characterId) => characterId switch
        {
            "ye_chengxi" => "story.char.ye_chengxi.catchphrase",
            "luo_en" => "story.char.luo_en.catchphrase",
            "yumori_sumiha" => "story.char.yumori_sumiha.catchphrase",
            _ => "story.char.ye_chengxi.catchphrase",
        };

        /// <summary>Builds the full Cradle Moon village tour &amp; Star-Sail worldview dialogue for Stage 2.</summary>
        /// <remarks>Pre: friendId non-null. Post: 3 localized dialogue lines with friend's distinct voice. Side effects: allocates list.</remarks>
        public static List<DialogueLine> BuildWorldviewTourDialogue(string friendId)
        {
            Contract.Requires(!string.IsNullOrEmpty(friendId), "friendId is required");
            string name = BeginnerQuestRules.CharacterDisplayName(friendId);
            string voicePrefix = $"story.bq.tour.{friendId}";

            return friendId switch
            {
                "luo_en" => new List<DialogueLine>
                {
                    new DialogueLine(name, voicePrefix + ".1",
                        "先看清軌跡，再決定怎麼破局。搖籃星是母星的衛星，也是「靜默天幕」少數漏掉的低重力盲區。"),
                    new DialogueLine(name, voicePrefix + ".2",
                        "我們在古觀測站翻出的百年前「星帆同盟」舊星圖顯示，天幕外並非死寂星塵，而是無數活生生的微星與宙獸。"),
                    new DialogueLine(name, voicePrefix + ".3",
                        "出發前先留在聚落廣場吧。前方封存著日、月、星三隻御三家，挑好夥伴後我們立刻實戰 1vs1 校準節奏。"),
                },
                "yumori_sumiha" => new List<DialogueLine>
                {
                    new DialogueLine(name, voicePrefix + ".1",
                        "萬物皆有其節拍，聽見了就能並肩前行。你看黃昏時懸在半空的母星，大人們總說那是宇宙最後的孤島。"),
                    new DialogueLine(name, voicePrefix + ".2",
                        "但從山脊吹來的微風帶著異星花粉與海鹽味——古觀測站的星帆同盟手札，正等著我們降落 #1 潮見宿場 小鎮去驗證。"),
                    new DialogueLine(name, voicePrefix + ".3",
                        "先別急著跨出聚落喔。廣場上日之狐、月之蟒與星之雷象正等著回應你的節拍，選好後我們就來一場 1vs1 切磋！"),
                },
                _ => new List<DialogueLine>
                {
                    new DialogueLine(name, voicePrefix + ".1",
                        "風向對了，就別猶豫！我們在搖籃星古觀測站找到的「星帆同盟」舊星圖，可是揭開靜默天幕真相的鑰匙！"),
                    new DialogueLine(name, voicePrefix + ".2",
                        "母星上的人都相信天幕外全是狂獸與星塵，但只要降落 #1 潮見宿場 小鎮、透過星隙踏進微星，就能把活生生的星海帶回去！"),
                    new DialogueLine(name, voicePrefix + ".3",
                        "出發前先在聚落廣場挑一隻日、月、星御三家夥伴吧！選好我們立刻來場 1vs1 實戰教學！"),
                },
            };
        }

        /// <summary>Builds Stage 6 Boss + Rival 2vs2 intro dialogue reflecting the rival's distinct voice.</summary>
        /// <remarks>Pre: friendId and rivalId non-null. Post: 2 localized dialogue lines. Side effects: allocates list.</remarks>
        public static List<DialogueLine> BuildBossAndRivalIntro(string friendId, string rivalId)
        {
            Contract.Requires(!string.IsNullOrEmpty(friendId) && !string.IsNullOrEmpty(rivalId),
                "friendId and rivalId are required");
            string friend = BeginnerQuestRules.CharacterDisplayName(friendId);
            string rival = BeginnerQuestRules.CharacterDisplayName(rivalId);

            string rivalLine = rivalId switch
            {
                "luo_en" => "先看清軌跡吧——連搖籃星的異變幼年 BOSS 都跨不過去，降落母星只會把大家捲進失控的星潮。",
                "yumori_sumiha" => "若連眼前的紊亂節拍都平息不了，我不能放任你們貿然啟動古星門。就讓我與這隻幼年 BOSS 一起試探你們！",
                _ => "風向不對的時候硬闖只會翻船！在啟動古星門前，先過我跟這隻幼年 BOSS 這關再說！",
            };

            return new List<DialogueLine>
            {
                new DialogueLine(rival, $"story.bq.boss_intro.rival.{rivalId}", rivalLine),
                new DialogueLine(friend, $"story.bq.boss_intro.friend.{friendId}",
                    $"別退縮，我來支援你！這是首次 2vs2 實戰——一起平息幼年 BOSS、讓{rival}看見我們的決心！"),
            };
        }
    }
}
