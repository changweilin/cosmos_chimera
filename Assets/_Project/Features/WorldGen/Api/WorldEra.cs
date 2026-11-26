using System;
using Cosmimera.Core.Contracts;

namespace Cosmimera.WorldGen
{
    /// <summary>A planet's era (時代): the 15 culture timelines shared with the forge catalogue, in timeline order.</summary>
    /// <remarks>
    /// REQ: docs/design/characters.md#路人-npc (時代與時代組).
    /// Pre: none. Post: stable values (the order defines the era groups); append only. Side effects: none.
    /// </remarks>
    public enum WorldEra
    {
        /// <summary>遠古神話／原始神代.</summary>
        MythicDawn = 0,

        /// <summary>遠古石器／部落圖騰紀元.</summary>
        StoneTotem = 1,

        /// <summary>青銅神話／古典英雄時代.</summary>
        BronzeHeroic = 2,

        /// <summary>封建王朝／古典帝國盛世.</summary>
        ClassicalEmpire = 3,

        /// <summary>中世紀高奇幻／騎士魔導王國.</summary>
        MedievalHighFantasy = 4,

        /// <summary>大航海大發現／符文星盤開拓.</summary>
        AgeOfSail = 5,

        /// <summary>以太蒸汽／魔導第一次工業革命.</summary>
        AetherSteam = 6,

        /// <summary>柴油重工／符文鋼鐵要塞.</summary>
        DieselIron = 7,

        /// <summary>電氣霓虹／裝飾藝術時代.</summary>
        ElectricNeon = 8,

        /// <summary>晶石賽博／霓虹魔導義體紀元.</summary>
        CrystalCyber = 9,

        /// <summary>太陽龐克／生態科技綠色未來.</summary>
        Solarpunk = 10,

        /// <summary>近未來軌道殖民／近地宙域.</summary>
        NearOrbit = 11,

        /// <summary>太空歌劇／星際魔導帝國.</summary>
        SpaceOpera = 12,

        /// <summary>後啟示末日／廢土殘響重生.</summary>
        PostApocalypse = 13,

        /// <summary>虛空超弦／維度升華神代.</summary>
        VoidAscension = 14,
    }

    /// <summary>Era groups and technology tiers of <see cref="WorldEra"/>.</summary>
    /// <remarks>Pre: none. Post: pure. Side effects: none.</remarks>
    public static class WorldEras
    {
        /// <summary>Number of <see cref="WorldEra"/> values.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int Count = 15;

        /// <summary>Number of era groups (5 consecutive eras each).</summary>
        /// <remarks>Pre: none. Post: constant; Count == GroupCount * 5. Side effects: none.</remarks>
        public const int GroupCount = 3;

        /// <summary>Era group of <paramref name="era"/>: 0 myth to medieval, 1 age of sail to crystal cyber, 2 solarpunk to void.</summary>
        /// <remarks>
        /// REQ: characters.md#路人-npc (時代組：依時間線每 5 個一組).
        /// Pre: era defined. Post: in [0, GroupCount). Side effects: none.
        /// </remarks>
        public static int Group(WorldEra era)
        {
            Contract.Requires(Enum.IsDefined(typeof(WorldEra), era), "era must be defined");
            return (int)era / 5;
        }

        /// <summary>How far the era's technology reaches (see <see cref="PopulaceTemper.TechTier"/>).</summary>
        /// <remarks>
        /// REQ: npc-world-races.md#抽樣 (科技層級).
        /// Pre: era defined. Post: 0 through the age of sail, 1 from aether steam to electric neon, 2 from crystal cyber on
        ///       (a wasteland is what spacefarers left behind). Side effects: none.
        /// </remarks>
        public static int TechTier(WorldEra era)
        {
            Contract.Requires(Enum.IsDefined(typeof(WorldEra), era), "era must be defined");
            return era <= WorldEra.AgeOfSail ? 0 : era <= WorldEra.ElectricNeon ? 1 : 2;
        }
    }
}
