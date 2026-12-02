using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;

namespace Cosmimera.Save
{
    /// <summary>Virtual OS smart-folder categories in the Creature Box sidebar.</summary>
    public enum BoxSmartFolder
    {
        /// <summary>Browse user folder hierarchy starting at <see cref="CreatureBoxFilter.FolderId"/>.</summary>
        None = 0,
        /// <summary>All owned creatures regardless of folder.</summary>
        All = 1,
        /// <summary>Creatures currently in the active 1..6 main party.</summary>
        Party = 2,
        /// <summary>Creatures currently assigned as sub-partners.</summary>
        Partners = 3,
        /// <summary>Creatures carrying an innate affix.</summary>
        Affixed = 4,
        /// <summary>Creatures stored in root (<see cref="BoxFolder.RootId"/>).</summary>
        Uncategorized = 5,
    }

    /// <summary>Party/partner role filter for Creature Box queries.</summary>
    public enum BoxRoleFilter
    {
        All = 0,
        InParty = 1,
        AssignedSub = 2,
        BoxedOnly = 3,
    }

    /// <summary>Affix presence filter for Creature Box queries.</summary>
    public enum BoxAffixFilter
    {
        All = 0,
        WithAffix = 1,
        WithoutAffix = 2,
    }

    /// <summary>Sort criteria supported by the Creature Box directory view.</summary>
    public enum BoxSortKey
    {
        AcquisitionOrder = 0,
        Name = 1,
        Level = 2,
        Stage = 3,
        StatTotal = 4,
        PrimaryElement = 5,
        Vessel = 6,
        PartyStatus = 7,
        AffixTier = 8,
    }

    /// <summary>Lightweight species metadata passed into <see cref="CreatureBoxQuery.BuildItems"/>.</summary>
    /// <remarks>
    /// Pre: constructed with valid stage, primary element, and non-negative statTotal; null strings normalize to empty.
    /// Post: immutable metadata struct usable without Unity ScriptableObject assets in unit tests.
    /// Side effects: none.
    /// </remarks>
    public readonly struct CreatureBoxSpeciesMeta
    {
        /// <summary>Creates species metadata for Creature Box indexing and search.</summary>
        /// <remarks>Pre: statTotal &gt;= 0. Post: fields initialized. Side effects: none.</remarks>
        public CreatureBoxSpeciesMeta(
            string displayName,
            string lineId,
            CreatureStage stage,
            Element primaryElement,
            uint elementMask,
            long statTotal,
            string searchTags = "")
        {
            Contract.Requires(statTotal >= 0, "statTotal must be >= 0");
            DisplayName = displayName ?? string.Empty;
            LineId = lineId ?? string.Empty;
            Stage = stage;
            PrimaryElement = primaryElement;
            ElementMask = elementMask | (1u << (int)primaryElement);
            StatTotal = statTotal;
            SearchTags = searchTags ?? string.Empty;
        }

        /// <summary>Localized display name for this species form.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string DisplayName { get; }

        /// <summary>Evolution line identifier.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string LineId { get; }

        /// <summary>Evolution stage of this species form.</summary>
        /// <remarks>Pre: none. Post: defined CreatureStage. Side effects: none.</remarks>
        public CreatureStage Stage { get; }

        /// <summary>Primary mastery element of this species form.</summary>
        /// <remarks>Pre: none. Post: defined Element. Side effects: none.</remarks>
        public Element PrimaryElement { get; }

        /// <summary>Bitmask of all mastery elements (<c>1u &lt;&lt; (int)element</c>).</summary>
        /// <remarks>Pre: none. Post: bitmask covering PrimaryElement and secondary masteries. Side effects: none.</remarks>
        public uint ElementMask { get; }

        /// <summary>Sum of base stats (used for StatTotal sorting).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long StatTotal { get; }

        /// <summary>Extra localized searchable tags (element names, signature move, passive trait, field utility).</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string SearchTags { get; }
    }

    /// <summary>Enriched immutable view record for one owned creature in the Creature Box.</summary>
    /// <remarks>Pre: constructed by <see cref="CreatureBoxQuery.BuildItems"/>. Post: immutable snapshot fields. Side effects: none.</remarks>
    public readonly struct CreatureBoxItem
    {
        internal CreatureBoxItem(
            OwnedCreature creature,
            int folderId,
            string folderPath,
            int partySlot,
            int assignedMainId,
            int level,
            CreatureStage stage,
            Element primaryElement,
            uint elementMask,
            long statTotal,
            string displayName,
            string lineId,
            string searchBlob)
        {
            Creature = creature;
            FolderId = folderId;
            FolderPath = folderPath ?? "/";
            PartySlot = partySlot;
            AssignedMainId = assignedMainId;
            Level = level;
            Stage = stage;
            PrimaryElement = primaryElement;
            ElementMask = elementMask;
            StatTotal = statTotal;
            DisplayName = displayName ?? creature.SpeciesId;
            LineId = lineId ?? string.Empty;
            SearchBlob = searchBlob ?? string.Empty;
        }

        /// <summary>Underlying owned creature record.</summary>
        /// <remarks>Pre: none. Post: valid OwnedCreature. Side effects: none.</remarks>
        public OwnedCreature Creature { get; }

        /// <summary>Assigned folder id (0 = root).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int FolderId { get; }

        /// <summary>Human-readable directory path of <see cref="FolderId"/>.</summary>
        /// <remarks>Pre: none. Post: non-null path string. Side effects: none.</remarks>
        public string FolderPath { get; }

        /// <summary>Zero-based party index (0..5) or -1 if not in party.</summary>
        /// <remarks>Pre: none. Post: -1..5. Side effects: none.</remarks>
        public int PartySlot { get; }

        /// <summary>Main creature InstanceId if assigned as sub-partner, or 0 otherwise.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int AssignedMainId { get; }

        /// <summary>Computed level from XP.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int Level { get; }

        /// <summary>Evolution stage of the creature's current form.</summary>
        /// <remarks>Pre: none. Post: defined CreatureStage. Side effects: none.</remarks>
        public CreatureStage Stage { get; }

        /// <summary>Primary mastery element.</summary>
        /// <remarks>Pre: none. Post: defined Element. Side effects: none.</remarks>
        public Element PrimaryElement { get; }

        /// <summary>Bitmask of all mastery elements possessed by this creature.</summary>
        /// <remarks>Pre: none. Post: bitmask. Side effects: none.</remarks>
        public uint ElementMask { get; }

        /// <summary>Base stat total.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long StatTotal { get; }

        /// <summary>Display name (localized when resolver supplies it, otherwise SpeciesId).</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string DisplayName { get; }

        /// <summary>Species identifier shortcut.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string SpeciesId => Creature.SpeciesId;

        /// <summary>Evolution line identifier.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string LineId { get; }

        /// <summary>Combined searchable text blob for keyword matching.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string SearchBlob { get; }

        /// <summary>True if this creature has mastery in <paramref name="element"/>.</summary>
        /// <remarks>Pre: none. Post: true iff bit for element is set. Side effects: none.</remarks>
        public bool HasElement(Element element) => (ElementMask & (1u << (int)element)) != 0;
    }

    /// <summary>Query parameters controlling directory scope, filtering, keyword search, and sorting.</summary>
    /// <remarks>Pre: none. Post: immutable filter specification. Side effects: none.</remarks>
    public readonly struct CreatureBoxFilter
    {
        /// <summary>Creates a Creature Box filter specification.</summary>
        /// <remarks>Pre: folderId &gt;= 0. Post: fields equal arguments. Side effects: none.</remarks>
        public CreatureBoxFilter(
            BoxSmartFolder smartFolder = BoxSmartFolder.All,
            int folderId = BoxFolder.RootId,
            bool includeSubfolders = false,
            bool searchEntireBox = true,
            Element? element = null,
            CreatureStage? stage = null,
            VesselKind? vessel = null,
            BoxRoleFilter role = BoxRoleFilter.All,
            BoxAffixFilter affix = BoxAffixFilter.All,
            string keyword = "",
            BoxSortKey sortBy = BoxSortKey.AcquisitionOrder,
            bool descending = false)
        {
            Contract.Requires(folderId >= 0, "folderId must be >= 0");
            SmartFolder = smartFolder;
            FolderId = folderId;
            IncludeSubfolders = includeSubfolders;
            SearchEntireBox = searchEntireBox;
            Element = element;
            Stage = stage;
            Vessel = vessel;
            Role = role;
            Affix = affix;
            Keyword = keyword ?? string.Empty;
            SortBy = sortBy;
            Descending = descending;
        }

        /// <summary>Smart folder mode, or <see cref="BoxSmartFolder.None"/> to browse <see cref="FolderId"/>.</summary>
        /// <remarks>Pre: none. Post: defined BoxSmartFolder. Side effects: none.</remarks>
        public BoxSmartFolder SmartFolder { get; }

        /// <summary>Target folder id when <see cref="SmartFolder"/> is <see cref="BoxSmartFolder.None"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int FolderId { get; }

        /// <summary>When browsing a folder, whether to include descendants recursively.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool IncludeSubfolders { get; }

        /// <summary>When true and <see cref="HasActiveCriteria"/> is true, expands folder scope to the entire box.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool SearchEntireBox { get; }

        /// <summary>Optional mastery element filter.</summary>
        /// <remarks>Pre: none. Post: null or Element. Side effects: none.</remarks>
        public Element? Element { get; }

        /// <summary>Optional evolution stage filter.</summary>
        /// <remarks>Pre: none. Post: null or CreatureStage. Side effects: none.</remarks>
        public CreatureStage? Stage { get; }

        /// <summary>Optional functional vessel category filter.</summary>
        /// <remarks>Pre: none. Post: null or VesselKind. Side effects: none.</remarks>
        public VesselKind? Vessel { get; }

        /// <summary>Party/partner role filter.</summary>
        /// <remarks>Pre: none. Post: defined BoxRoleFilter. Side effects: none.</remarks>
        public BoxRoleFilter Role { get; }

        /// <summary>Affix presence filter.</summary>
        /// <remarks>Pre: none. Post: defined BoxAffixFilter. Side effects: none.</remarks>
        public BoxAffixFilter Affix { get; }

        /// <summary>Whitespace-delimited multi-token search keyword.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string Keyword { get; }

        /// <summary>Primary sort key.</summary>
        /// <remarks>Pre: none. Post: defined BoxSortKey. Side effects: none.</remarks>
        public BoxSortKey SortBy { get; }

        /// <summary>Sort direction (false = ascending, true = descending).</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool Descending { get; }

        /// <summary>True when a keyword or any attribute filter is active.</summary>
        /// <remarks>Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool HasActiveCriteria =>
            !string.IsNullOrWhiteSpace(Keyword) ||
            Element.HasValue ||
            Stage.HasValue ||
            Vessel.HasValue ||
            Role != BoxRoleFilter.All ||
            Affix != BoxAffixFilter.All;
    }

    /// <summary>Pure deterministic indexing, filtering, keyword search, and sorting engine for the Creature Box.</summary>
    /// <remarks>Pre: valid LobbySave and Progression. Post: deterministic results with InstanceId tie-breaking. Side effects: allocates returned lists.</remarks>
    public static class CreatureBoxQuery
    {
        private static readonly char[] TokenSeparators = { ' ', '\t', '\r', '\n', '　' };

        /// <summary>Builds enriched <see cref="CreatureBoxItem"/> records for every owned creature in <paramref name="save"/>.</summary>
        /// <remarks>
        /// Pre: save != null; progression != null; speciesMetaResolver and vesselLabelResolver may be null.
        /// Post: returned list has length == save.Owned.Count in acquisition order.
        /// Side effects: allocates returned list.
        /// </remarks>
        public static List<CreatureBoxItem> BuildItems(
            LobbySave save,
            Progression progression,
            Func<string, CreatureBoxSpeciesMeta> speciesMetaResolver,
            string rootLabel = "/",
            Func<VesselKind, string> vesselLabelResolver = null)
        {
            Contract.Requires(save != null, "save is required");
            Contract.Requires(progression != null, "progression is required");

            var partySlots = new Dictionary<int, int>(save.Party.Count);
            for (int i = 0; i < save.Party.Count; i++)
            {
                partySlots[save.Party[i]] = i;
            }

            var assignedMains = new Dictionary<int, int>(save.Partners.Count);
            for (int i = 0; i < save.Partners.Count; i++)
            {
                assignedMains[save.Partners[i].SubInstanceId] = save.Partners[i].MainInstanceId;
            }

            var items = new List<CreatureBoxItem>(save.Owned.Count);
            for (int i = 0; i < save.Owned.Count; i++)
            {
                OwnedCreature o = save.Owned[i];
                int rawFolderId = save.CreatureBox.FolderOf(o.InstanceId);
                int folderId = save.CreatureBox.HasFolder(rawFolderId) ? rawFolderId : BoxFolder.RootId;
                string folderPath = save.CreatureBox.FormatPath(folderId, rootLabel ?? "/");

                CreatureBoxSpeciesMeta meta = speciesMetaResolver != null
                    ? speciesMetaResolver(o.SpeciesId)
                    : new CreatureBoxSpeciesMeta(o.SpeciesId, string.Empty, CreatureStage.Juvenile, Element.Metal, 1u, 0);

                string displayName = string.IsNullOrEmpty(meta.DisplayName) ? o.SpeciesId : meta.DisplayName;
                int partySlot = partySlots.TryGetValue(o.InstanceId, out int slot) ? slot : -1;
                int mainId = assignedMains.TryGetValue(o.InstanceId, out int mId) ? mId : 0;
                int level = progression.LevelOf(o.Exp);

                string vesselLabel = vesselLabelResolver != null ? vesselLabelResolver(o.Vessel) : string.Empty;
                string affixTag = o.HasAffix ? "affix " + o.Affix.Category + " t" + o.Affix.Tier : string.Empty;
                string searchBlob = string.Join(" ",
                    displayName,
                    o.SpeciesId,
                    meta.LineId,
                    "#" + o.InstanceId,
                    "lv" + level,
                    meta.Stage.ToString(),
                    meta.PrimaryElement.ToString(),
                    o.Vessel.ToString(),
                    vesselLabel ?? string.Empty,
                    o.Habit.ToString(),
                    o.NicheId ?? string.Empty,
                    folderPath,
                    affixTag,
                    meta.SearchTags);

                items.Add(new CreatureBoxItem(
                    o,
                    folderId,
                    folderPath,
                    partySlot,
                    mainId,
                    level,
                    meta.Stage,
                    meta.PrimaryElement,
                    meta.ElementMask,
                    meta.StatTotal,
                    displayName,
                    meta.LineId,
                    searchBlob));
            }

            return items;
        }

        /// <summary>Filters and sorts <paramref name="allItems"/> according to <paramref name="filter"/>.</summary>
        /// <remarks>
        /// Pre: allItems != null; directory != null.
        /// Post: returned list contains only matching items sorted deterministically (ties broken by InstanceId ascending).
        /// Side effects: allocates returned list.
        /// </remarks>
        public static List<CreatureBoxItem> Execute(
            IReadOnlyList<CreatureBoxItem> allItems,
            CreatureBoxDirectory directory,
            in CreatureBoxFilter filter)
        {
            Contract.Requires(allItems != null, "allItems is required");
            Contract.Requires(directory != null, "directory is required");

            bool bypassFolderScope = filter.SearchEntireBox && filter.HasActiveCriteria && filter.SmartFolder == BoxSmartFolder.None;
            bool validFolder = filter.FolderId == BoxFolder.RootId || directory.HasFolder(filter.FolderId);
            int targetFolder = validFolder ? filter.FolderId : BoxFolder.RootId;

            string[] tokens = SplitTokens(filter.Keyword);
            var result = new List<CreatureBoxItem>(allItems.Count);

            for (int i = 0; i < allItems.Count; i++)
            {
                CreatureBoxItem item = allItems[i];
                if (!MatchesFolderOrSmart(item, directory, filter.SmartFolder, targetFolder, filter.IncludeSubfolders, bypassFolderScope))
                {
                    continue;
                }

                if (filter.Element.HasValue && !item.HasElement(filter.Element.Value))
                {
                    continue;
                }

                if (filter.Stage.HasValue && item.Stage != filter.Stage.Value)
                {
                    continue;
                }

                if (filter.Vessel.HasValue && item.Creature.Vessel != filter.Vessel.Value)
                {
                    continue;
                }

                if (!MatchesRole(item, filter.Role))
                {
                    continue;
                }

                if (filter.Affix == BoxAffixFilter.WithAffix && !item.Creature.HasAffix)
                {
                    continue;
                }

                if (filter.Affix == BoxAffixFilter.WithoutAffix && item.Creature.HasAffix)
                {
                    continue;
                }

                if (!MatchesTokens(item.SearchBlob, tokens))
                {
                    continue;
                }

                result.Add(item);
            }

            BoxSortKey sortKey = filter.SortBy;
            bool desc = filter.Descending;
            result.Sort((a, b) => CompareItems(a, b, sortKey, desc));
            return result;
        }

        /// <summary>Matches whitespace-split tokens in <paramref name="keyword"/> against <paramref name="searchBlob"/>.</summary>
        /// <remarks>Pre: none. Post: true when keyword is empty or every token is a case-insensitive substring of searchBlob. Side effects: allocates token array when keyword is non-empty.</remarks>
        public static bool MatchesKeyword(string searchBlob, string keyword)
        {
            return MatchesTokens(searchBlob ?? string.Empty, SplitTokens(keyword));
        }

        private static bool MatchesFolderOrSmart(
            in CreatureBoxItem item,
            CreatureBoxDirectory directory,
            BoxSmartFolder smart,
            int folderId,
            bool includeSubfolders,
            bool bypassFolderScope)
        {
            switch (smart)
            {
                case BoxSmartFolder.All:
                    return true;
                case BoxSmartFolder.Party:
                    return item.PartySlot >= 0;
                case BoxSmartFolder.Partners:
                    return item.AssignedMainId > 0;
                case BoxSmartFolder.Affixed:
                    return item.Creature.HasAffix;
                case BoxSmartFolder.Uncategorized:
                    return item.FolderId == BoxFolder.RootId;
                default:
                    if (bypassFolderScope)
                    {
                        return true;
                    }

                    return directory.IsInFolder(item.Creature.InstanceId, folderId, includeSubfolders);
            }
        }

        private static bool MatchesRole(in CreatureBoxItem item, BoxRoleFilter role) => role switch
        {
            BoxRoleFilter.InParty => item.PartySlot >= 0,
            BoxRoleFilter.AssignedSub => item.AssignedMainId > 0,
            BoxRoleFilter.BoxedOnly => item.PartySlot < 0 && item.AssignedMainId == 0,
            _ => true,
        };

        private static string[] SplitTokens(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
            {
                return Array.Empty<string>();
            }

            return keyword.Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries);
        }

        private static bool MatchesTokens(string searchBlob, string[] tokens)
        {
            for (int i = 0; i < tokens.Length; i++)
            {
                if (searchBlob.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return false;
                }
            }

            return true;
        }

        private static int CompareItems(in CreatureBoxItem a, in CreatureBoxItem b, BoxSortKey sortKey, bool descending)
        {
            int cmp = sortKey switch
            {
                BoxSortKey.Name => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase),
                BoxSortKey.Level => a.Level.CompareTo(b.Level),
                BoxSortKey.Stage => ((int)a.Stage).CompareTo((int)b.Stage),
                BoxSortKey.StatTotal => a.StatTotal.CompareTo(b.StatTotal),
                BoxSortKey.PrimaryElement => ((int)a.PrimaryElement).CompareTo((int)b.PrimaryElement),
                BoxSortKey.Vessel => ((int)a.Creature.Vessel).CompareTo((int)b.Creature.Vessel),
                BoxSortKey.PartyStatus => RoleRank(a).CompareTo(RoleRank(b)),
                BoxSortKey.AffixTier => AffixTier(a).CompareTo(AffixTier(b)),
                _ => a.Creature.InstanceId.CompareTo(b.Creature.InstanceId),
            };

            if (cmp != 0)
            {
                return descending ? -cmp : cmp;
            }

            if (sortKey != BoxSortKey.AcquisitionOrder)
            {
                int expCmp = b.Level.CompareTo(a.Level);
                if (expCmp != 0)
                {
                    return expCmp;
                }
            }

            return a.Creature.InstanceId.CompareTo(b.Creature.InstanceId);
        }

        private static int RoleRank(in CreatureBoxItem item)
        {
            if (item.PartySlot >= 0)
            {
                return item.PartySlot;
            }

            if (item.AssignedMainId > 0)
            {
                return 100 + item.AssignedMainId;
            }

            return 10000;
        }

        private static int AffixTier(in CreatureBoxItem item) =>
            item.Creature.HasAffix ? item.Creature.Affix.Tier : 0;
    }
}
