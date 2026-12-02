using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;

namespace Cosmimera.Save
{
    /// <summary>One user-defined OS-style directory node inside <see cref="CreatureBoxDirectory"/>.</summary>
    /// <remarks>
    /// Pre: constructed via <see cref="CreatureBoxDirectory"/> or validated restore; Id &gt;= 1, ParentId &gt;= 0, valid Name.
    /// Post: immutable value representing one folder node.
    /// Side effects: none.
    /// </remarks>
    public readonly struct BoxFolder
    {
        /// <summary>Reserved folder id representing the root directory (<c>/</c>).</summary>
        /// <remarks>Pre: none. Post: constant 0. Side effects: none.</remarks>
        public const int RootId = 0;

        /// <summary>Maximum trimmed folder name length in UTF-16 code units.</summary>
        /// <remarks>Pre: none. Post: constant 24. Side effects: none.</remarks>
        public const int MaxNameLength = 24;

        /// <summary>Maximum number of custom folders allowed in one save.</summary>
        /// <remarks>Pre: none. Post: constant 64. Side effects: none.</remarks>
        public const int MaxFolders = 64;

        /// <summary>Maximum nested folder depth below root (root = 0, top-level = 1..5).</summary>
        /// <remarks>Pre: none. Post: constant 5. Side effects: none.</remarks>
        public const int MaxDepth = 5;

        /// <summary>Creates a validated folder node.</summary>
        /// <remarks>
        /// Pre: id &gt;= 1; parentId &gt;= 0 and parentId != id; <see cref="IsValidName"/>(name) is true.
        /// Post: properties match arguments with trimmed Name.
        /// Side effects: none.
        /// </remarks>
        public BoxFolder(int id, int parentId, string name)
        {
            Contract.Requires(id >= 1, "folder id must be >= 1");
            Contract.Requires(parentId >= 0 && parentId != id, "folder parentId must be >= 0 and != id");
            Contract.Requires(IsValidName(name), "folder name is invalid");
            Id = id;
            ParentId = parentId;
            Name = name.Trim();
        }

        /// <summary>Unique positive folder identifier.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1 unless default. Side effects: none.</remarks>
        public int Id { get; }

        /// <summary>Parent folder id, or <see cref="RootId"/> (0) for top-level folders.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ParentId { get; }

        /// <summary>Trimmed display name of the folder.</summary>
        /// <remarks>Pre: none. Post: 1..MaxNameLength characters without slashes or control chars. Side effects: none.</remarks>
        public string Name { get; }

        /// <summary>Validates whether <paramref name="name"/> is a legal folder name.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: true iff non-whitespace, trimmed length in 1..MaxNameLength, and contains no '/', '\', or control characters.
        /// Side effects: none.
        /// </remarks>
        public static bool IsValidName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            string trimmed = name.Trim();
            if (trimmed.Length == 0 || trimmed.Length > MaxNameLength)
            {
                return false;
            }

            for (int i = 0; i < trimmed.Length; i++)
            {
                char ch = trimmed[i];
                if (ch == '/' || ch == '\\' || char.IsControl(ch))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Hierarchical OS-directory structure organizing owned creatures into nested folders while keeping every
    /// creature assigned to at most one folder (or root <see cref="BoxFolder.RootId"/>).
    /// </summary>
    /// <remarks>
    /// Pre: single-threaded mutation (main thread).
    /// Post: folder tree is always acyclic, depth &lt;= <see cref="BoxFolder.MaxDepth"/>, count &lt;= <see cref="BoxFolder.MaxFolders"/>,
    ///       and creature assignments never reference missing folders.
    /// Side effects: mutating methods update internal folder list and creature-folder map.
    /// </remarks>
    public sealed class CreatureBoxDirectory
    {
        private readonly List<BoxFolder> _folders = new List<BoxFolder>();
        private readonly Dictionary<int, int> _creatureFolders = new Dictionary<int, int>();
        private int _nextFolderId = 1;

        /// <summary>Next positive folder identifier to be assigned on creation.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1 and strictly greater than every existing folder id. Side effects: none.</remarks>
        public int NextFolderId => _nextFolderId;

        /// <summary>Deterministic sorted snapshot of all custom folders (ParentId asc, Name OrdinalIgnoreCase, Id asc).</summary>
        /// <remarks>Pre: none. Post: immutable copy of current folders. Side effects: allocates returned list.</remarks>
        public IReadOnlyList<BoxFolder> Folders
        {
            get
            {
                var list = new List<BoxFolder>(_folders);
                list.Sort(CompareFolders);
                return list;
            }
        }

        /// <summary>True when a custom folder with <paramref name="folderId"/> exists (<see cref="BoxFolder.RootId"/> returns false).</summary>
        /// <remarks>Pre: none. Post: boolean existence state. Side effects: none.</remarks>
        public bool HasFolder(int folderId)
        {
            if (folderId <= BoxFolder.RootId)
            {
                return false;
            }

            return IndexOfFolder(folderId) >= 0;
        }

        /// <summary>Looks up a custom folder by <paramref name="folderId"/>.</summary>
        /// <remarks>Pre: none. Post: returns true with folder iff HasFolder(folderId). Side effects: none.</remarks>
        public bool TryGetFolder(int folderId, out BoxFolder folder)
        {
            int idx = IndexOfFolder(folderId);
            if (idx >= 0)
            {
                folder = _folders[idx];
                return true;
            }

            folder = default;
            return false;
        }

        /// <summary>Direct child folders of <paramref name="parentId"/> sorted by Name (OrdinalIgnoreCase) then Id.</summary>
        /// <remarks>
        /// Pre: parentId == RootId or HasFolder(parentId).
        /// Post: deterministic sorted list of direct child folders.
        /// Side effects: allocates returned list.
        /// </remarks>
        public IReadOnlyList<BoxFolder> ChildrenOf(int parentId)
        {
            Contract.Requires(parentId == BoxFolder.RootId || HasFolder(parentId), "parentId must be root or an existing folder");
            var list = new List<BoxFolder>();
            for (int i = 0; i < _folders.Count; i++)
            {
                if (_folders[i].ParentId == parentId)
                {
                    list.Add(_folders[i]);
                }
            }

            list.Sort((a, b) =>
            {
                int cmp = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                return cmp != 0 ? cmp : a.Id.CompareTo(b.Id);
            });
            return list;
        }

        /// <summary>Nesting depth of <paramref name="folderId"/> (0 for root, 1..MaxDepth for existing folders).</summary>
        /// <remarks>
        /// Pre: folderId == RootId or HasFolder(folderId).
        /// Post: 0..BoxFolder.MaxDepth.
        /// Side effects: none.
        /// </remarks>
        public int DepthOf(int folderId)
        {
            Contract.Requires(folderId == BoxFolder.RootId || HasFolder(folderId), "folderId must be root or an existing folder");
            int depth = 0;
            int cursor = folderId;
            while (cursor != BoxFolder.RootId)
            {
                depth++;
                cursor = _folders[IndexOfFolder(cursor)].ParentId;
            }

            return depth;
        }

        /// <summary>Breadcrumb chain from top-level folder down to <paramref name="folderId"/> (empty for root).</summary>
        /// <remarks>
        /// Pre: folderId == RootId or HasFolder(folderId).
        /// Post: ordered ancestor chain ending at folderId.
        /// Side effects: allocates returned list.
        /// </remarks>
        public IReadOnlyList<BoxFolder> PathTo(int folderId)
        {
            Contract.Requires(folderId == BoxFolder.RootId || HasFolder(folderId), "folderId must be root or an existing folder");
            if (folderId == BoxFolder.RootId)
            {
                return Array.Empty<BoxFolder>();
            }

            var chain = new List<BoxFolder>();
            int cursor = folderId;
            while (cursor != BoxFolder.RootId)
            {
                BoxFolder f = _folders[IndexOfFolder(cursor)];
                chain.Add(f);
                cursor = f.ParentId;
            }

            chain.Reverse();
            return chain;
        }

        /// <summary>Formats a human-readable OS path for <paramref name="folderId"/>.</summary>
        /// <remarks>
        /// Pre: folderId == RootId or HasFolder(folderId); rootLabel non-null.
        /// Post: rootLabel when folderId == RootId, otherwise "/A/B" style path.
        /// Side effects: allocates string.
        /// </remarks>
        public string FormatPath(int folderId, string rootLabel = "/")
        {
            Contract.Requires(folderId == BoxFolder.RootId || HasFolder(folderId), "folderId must be root or an existing folder");
            Contract.Requires(rootLabel != null, "rootLabel must be non-null");
            if (folderId == BoxFolder.RootId)
            {
                return rootLabel;
            }

            IReadOnlyList<BoxFolder> chain = PathTo(folderId);
            var names = new string[chain.Count];
            for (int i = 0; i < chain.Count; i++)
            {
                names[i] = chain[i].Name;
            }

            return "/" + string.Join("/", names);
        }

        /// <summary>Folder id containing <paramref name="creatureInstanceId"/>, or <see cref="BoxFolder.RootId"/> (0) if in root.</summary>
        /// <remarks>Pre: creatureInstanceId &gt;= 1. Post: 0 or an existing folder id. Side effects: none.</remarks>
        public int FolderOf(int creatureInstanceId)
        {
            Contract.Requires(creatureInstanceId >= 1, "creatureInstanceId must be >= 1");
            return _creatureFolders.TryGetValue(creatureInstanceId, out int folderId) ? folderId : BoxFolder.RootId;
        }

        /// <summary>True when <paramref name="creatureInstanceId"/> resides in <paramref name="folderId"/> (optionally via subfolders).</summary>
        /// <remarks>
        /// Pre: creatureInstanceId &gt;= 1; folderId == RootId or HasFolder(folderId).
        /// Post: boolean membership result.
        /// Side effects: none.
        /// </remarks>
        public bool IsInFolder(int creatureInstanceId, int folderId, bool includeSubfolders)
        {
            Contract.Requires(creatureInstanceId >= 1, "creatureInstanceId must be >= 1");
            Contract.Requires(folderId == BoxFolder.RootId || HasFolder(folderId), "folderId must be root or an existing folder");
            int assigned = FolderOf(creatureInstanceId);
            if (assigned == folderId)
            {
                return true;
            }

            if (!includeSubfolders)
            {
                return false;
            }

            if (folderId == BoxFolder.RootId)
            {
                return true;
            }

            int cursor = assigned;
            while (cursor != BoxFolder.RootId)
            {
                if (cursor == folderId)
                {
                    return true;
                }

                int idx = IndexOfFolder(cursor);
                if (idx < 0)
                {
                    break;
                }

                cursor = _folders[idx].ParentId;
            }

            return false;
        }

        /// <summary>Counts owned creatures inside <paramref name="folderId"/> (direct only or recursive).</summary>
        /// <remarks>
        /// Pre: owned != null; folderId == RootId or HasFolder(folderId).
        /// Post: count in 0..owned.Count.
        /// Side effects: none.
        /// </remarks>
        public int CountInFolder(int folderId, IReadOnlyList<OwnedCreature> owned, bool includeSubfolders)
        {
            Contract.Requires(owned != null, "owned must be non-null");
            Contract.Requires(folderId == BoxFolder.RootId || HasFolder(folderId), "folderId must be root or an existing folder");
            int count = 0;
            for (int i = 0; i < owned.Count; i++)
            {
                if (IsInFolder(owned[i].InstanceId, folderId, includeSubfolders))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Deterministic snapshot of non-root creature-folder assignments sorted by instanceId ascending.</summary>
        /// <remarks>Pre: none. Post: sorted list of (instanceId, folderId) with folderId &gt;= 1. Side effects: allocates returned list.</remarks>
        public IReadOnlyList<KeyValuePair<int, int>> AssignmentsSnapshot()
        {
            if (_creatureFolders.Count == 0)
            {
                return Array.Empty<KeyValuePair<int, int>>();
            }

            var list = new List<KeyValuePair<int, int>>(_creatureFolders);
            list.Sort((a, b) => a.Key.CompareTo(b.Key));
            return list;
        }

        /// <summary>Attempts to create a new folder under <paramref name="parentId"/>.</summary>
        /// <remarks>
        /// Pre: none (invalid parent, invalid name, capacity/depth limit, or duplicate sibling name returns false cleanly).
        /// Post: returns true and sets <paramref name="created"/> iff folder was added and NextFolderId incremented;
        ///       returns false leaving directory unchanged.
        /// Side effects: mutates folder list and NextFolderId on true.
        /// </remarks>
        public bool TryCreateFolder(int parentId, string name, out BoxFolder created)
        {
            created = default;
            if (parentId != BoxFolder.RootId && !HasFolder(parentId))
            {
                return false;
            }

            if (!BoxFolder.IsValidName(name))
            {
                return false;
            }

            if (_folders.Count >= BoxFolder.MaxFolders || _nextFolderId >= int.MaxValue)
            {
                return false;
            }

            if (DepthOf(parentId) >= BoxFolder.MaxDepth)
            {
                return false;
            }

            string trimmed = name.Trim();
            if (HasSiblingWithName(parentId, trimmed, excludeFolderId: 0))
            {
                return false;
            }

            created = new BoxFolder(_nextFolderId, parentId, trimmed);
            _nextFolderId++;
            _folders.Add(created);
            return true;
        }

        /// <summary>Attempts to rename <paramref name="folderId"/> to <paramref name="newName"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff folder existed, name was valid, and no sibling shared the trimmed name.
        /// Side effects: mutates folder entry on true.
        /// </remarks>
        public bool TryRenameFolder(int folderId, string newName)
        {
            int idx = IndexOfFolder(folderId);
            if (idx < 0 || !BoxFolder.IsValidName(newName))
            {
                return false;
            }

            BoxFolder current = _folders[idx];
            string trimmed = newName.Trim();
            if (HasSiblingWithName(current.ParentId, trimmed, excludeFolderId: folderId))
            {
                return false;
            }

            _folders[idx] = new BoxFolder(current.Id, current.ParentId, trimmed);
            return true;
        }

        /// <summary>Attempts to move <paramref name="folderId"/> under <paramref name="newParentId"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff folder and target parent exist (or root), move is acyclic, subtree depth &lt;= MaxDepth,
        ///       and no sibling name collision occurs at newParentId.
        /// Side effects: mutates folder's ParentId on true.
        /// </remarks>
        public bool TryMoveFolder(int folderId, int newParentId)
        {
            int idx = IndexOfFolder(folderId);
            if (idx < 0)
            {
                return false;
            }

            if (newParentId != BoxFolder.RootId && !HasFolder(newParentId))
            {
                return false;
            }

            if (folderId == newParentId || IsAncestorOf(folderId, newParentId))
            {
                return false;
            }

            BoxFolder current = _folders[idx];
            if (current.ParentId == newParentId)
            {
                return true;
            }

            int targetDepth = DepthOf(newParentId);
            int subtreeHeight = SubtreeHeight(folderId);
            if (targetDepth + subtreeHeight > BoxFolder.MaxDepth)
            {
                return false;
            }

            if (HasSiblingWithName(newParentId, current.Name, excludeFolderId: folderId))
            {
                return false;
            }

            _folders[idx] = new BoxFolder(current.Id, newParentId, current.Name);
            return true;
        }

        /// <summary>
        /// Deletes <paramref name="folderId"/> while safely reparenting its direct child folders and creatures to its parent
        /// so no creature is ever deleted.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff folder existed; all creatures in folderId are assigned to its ParentId (or root 0);
        ///       direct child folders are reparented to its ParentId (renamed uniquely if a sibling collision occurs).
        /// Side effects: mutates folders and creature assignments on true.
        /// </remarks>
        public bool TryDeleteFolder(int folderId)
        {
            int idx = IndexOfFolder(folderId);
            if (idx < 0)
            {
                return false;
            }

            int parentId = _folders[idx].ParentId;
            _folders.RemoveAt(idx);

            for (int i = 0; i < _folders.Count; i++)
            {
                if (_folders[i].ParentId != folderId)
                {
                    continue;
                }

                BoxFolder child = _folders[i];
                string resolvedName = ResolveUniqueSiblingName(parentId, child.Name, child.Id);
                _folders[i] = new BoxFolder(child.Id, parentId, resolvedName);
            }

            var toUpdate = new List<int>();
            foreach (KeyValuePair<int, int> kv in _creatureFolders)
            {
                if (kv.Value == folderId)
                {
                    toUpdate.Add(kv.Key);
                }
            }

            for (int i = 0; i < toUpdate.Count; i++)
            {
                if (parentId == BoxFolder.RootId)
                {
                    _creatureFolders.Remove(toUpdate[i]);
                }
                else
                {
                    _creatureFolders[toUpdate[i]] = parentId;
                }
            }

            return true;
        }

        /// <summary>Assigns <paramref name="creatureInstanceId"/> to <paramref name="targetFolderId"/> (0 = root).</summary>
        /// <remarks>
        /// Pre: creatureInstanceId &gt;= 1.
        /// Post: returns true and updates FolderOf(creatureInstanceId) iff targetFolderId is root or an existing folder.
        /// Side effects: mutates creature-folder map on true.
        /// </remarks>
        public bool TryMoveCreature(int creatureInstanceId, int targetFolderId)
        {
            Contract.Requires(creatureInstanceId >= 1, "creatureInstanceId must be >= 1");
            if (targetFolderId != BoxFolder.RootId && !HasFolder(targetFolderId))
            {
                return false;
            }

            if (targetFolderId == BoxFolder.RootId)
            {
                _creatureFolders.Remove(creatureInstanceId);
            }
            else
            {
                _creatureFolders[creatureInstanceId] = targetFolderId;
            }

            return true;
        }

        /// <summary>Moves all valid creature ids in <paramref name="creatureInstanceIds"/> into <paramref name="targetFolderId"/>.</summary>
        /// <remarks>
        /// Pre: creatureInstanceIds != null; targetFolderId == RootId or HasFolder(targetFolderId).
        /// Post: returns number of valid ids (&gt;= 1) processed; all moved to targetFolderId.
        /// Side effects: mutates creature-folder map.
        /// </remarks>
        public int MoveCreatures(IReadOnlyList<int> creatureInstanceIds, int targetFolderId)
        {
            Contract.Requires(creatureInstanceIds != null, "creatureInstanceIds must be non-null");
            Contract.Requires(targetFolderId == BoxFolder.RootId || HasFolder(targetFolderId),
                "targetFolderId must be root or an existing folder");

            int moved = 0;
            for (int i = 0; i < creatureInstanceIds.Count; i++)
            {
                int id = creatureInstanceIds[i];
                if (id < 1)
                {
                    continue;
                }

                TryMoveCreature(id, targetFolderId);
                moved++;
            }

            return moved;
        }

        /// <summary>Removes folder assignments for creature instance ids not present in <paramref name="validInstanceIds"/>.</summary>
        /// <remarks>
        /// Pre: validInstanceIds != null.
        /// Post: every key remaining in AssignmentsSnapshot() is in validInstanceIds.
        /// Side effects: mutates creature-folder map.
        /// </remarks>
        public void PruneMissingCreatures(IReadOnlyCollection<int> validInstanceIds)
        {
            Contract.Requires(validInstanceIds != null, "validInstanceIds must be non-null");
            if (_creatureFolders.Count == 0)
            {
                return;
            }

            var validSet = validInstanceIds as HashSet<int> ?? new HashSet<int>(validInstanceIds);
            var stale = new List<int>();
            foreach (int id in _creatureFolders.Keys)
            {
                if (!validSet.Contains(id))
                {
                    stale.Add(id);
                }
            }

            for (int i = 0; i < stale.Count; i++)
            {
                _creatureFolders.Remove(stale[i]);
            }
        }

        /// <summary>Replaces directory contents from validated persisted data.</summary>
        /// <remarks>
        /// Pre: nextFolderId &gt;= 1; folders != null; assignments != null; folder graph is acyclic, depth &lt;= MaxDepth,
        ///      count &lt;= MaxFolders, unique ids, unique sibling names per parent, nextFolderId &gt; max folder id, and all
        ///      assignments point to existing folders with creature id &gt;= 1.
        /// Post: internal state matches arguments; invalid input throws ContractException leaving state unchanged.
        /// Side effects: replaces folder list and assignment map.
        /// </remarks>
        public void Restore(int nextFolderId, IReadOnlyList<BoxFolder> folders, IReadOnlyList<KeyValuePair<int, int>> assignments)
        {
            Contract.Requires(nextFolderId >= 1, "nextFolderId must be >= 1");
            Contract.Requires(folders != null, "folders must be non-null");
            Contract.Requires(assignments != null, "assignments must be non-null");
            Contract.Requires(folders.Count <= BoxFolder.MaxFolders, "folder count exceeds MaxFolders");

            var idMap = new Dictionary<int, BoxFolder>(folders.Count);
            int maxId = 0;
            for (int i = 0; i < folders.Count; i++)
            {
                BoxFolder f = folders[i];
                Contract.Requires(f.Id >= 1 && BoxFolder.IsValidName(f.Name), "invalid folder entry");
                Contract.Requires(!idMap.ContainsKey(f.Id), "duplicate folder id");
                idMap.Add(f.Id, f);
                if (f.Id > maxId)
                {
                    maxId = f.Id;
                }
            }

            Contract.Requires(nextFolderId > maxId, "nextFolderId must exceed all folder ids");

            var siblingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < folders.Count; i++)
            {
                BoxFolder f = folders[i];
                Contract.Requires(f.ParentId == BoxFolder.RootId || idMap.ContainsKey(f.ParentId),
                    "folder parent does not exist");
                Contract.Requires(siblingNames.Add(f.ParentId + ":" + f.Name), "duplicate sibling folder name");

                int depth = 0;
                int cursor = f.Id;
                var visited = new HashSet<int>();
                while (cursor != BoxFolder.RootId)
                {
                    Contract.Requires(visited.Add(cursor), "folder hierarchy contains a cycle");
                    depth++;
                    Contract.Requires(depth <= BoxFolder.MaxDepth, "folder depth exceeds MaxDepth");
                    cursor = idMap[cursor].ParentId;
                }
            }

            var nextMap = new Dictionary<int, int>(assignments.Count);
            for (int i = 0; i < assignments.Count; i++)
            {
                KeyValuePair<int, int> pair = assignments[i];
                Contract.Requires(pair.Key >= 1, "creature instance id must be >= 1");
                Contract.Requires(pair.Value == BoxFolder.RootId || idMap.ContainsKey(pair.Value),
                    "assignment refers to missing folder");
                Contract.Requires(!nextMap.ContainsKey(pair.Key), "duplicate creature assignment");
                if (pair.Value > BoxFolder.RootId)
                {
                    nextMap.Add(pair.Key, pair.Value);
                }
            }

            _folders.Clear();
            _folders.AddRange(folders);
            _creatureFolders.Clear();
            foreach (KeyValuePair<int, int> kv in nextMap)
            {
                _creatureFolders[kv.Key] = kv.Value;
            }

            _nextFolderId = nextFolderId;
        }

        /// <summary>Creates an independent deep copy of this directory.</summary>
        /// <remarks>Pre: none. Post: returned instance equals this one and shares no mutable collections. Side effects: allocates.</remarks>
        public CreatureBoxDirectory Clone()
        {
            var copy = new CreatureBoxDirectory();
            copy.Restore(_nextFolderId, _folders, AssignmentsSnapshot());
            return copy;
        }

        private int IndexOfFolder(int folderId)
        {
            for (int i = 0; i < _folders.Count; i++)
            {
                if (_folders[i].Id == folderId)
                {
                    return i;
                }
            }

            return -1;
        }

        private bool HasSiblingWithName(int parentId, string name, int excludeFolderId)
        {
            for (int i = 0; i < _folders.Count; i++)
            {
                BoxFolder f = _folders[i];
                if (f.Id != excludeFolderId &&
                    f.ParentId == parentId &&
                    string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private string ResolveUniqueSiblingName(int parentId, string baseName, int excludeFolderId)
        {
            if (!HasSiblingWithName(parentId, baseName, excludeFolderId))
            {
                return baseName;
            }

            for (int n = 2; n <= 999; n++)
            {
                string suffix = $" ({n})";
                int maxPrefix = Math.Max(1, BoxFolder.MaxNameLength - suffix.Length);
                string prefix = baseName.Length > maxPrefix ? baseName.Substring(0, maxPrefix).TrimEnd() : baseName;
                string candidate = prefix + suffix;
                if (!HasSiblingWithName(parentId, candidate, excludeFolderId))
                {
                    return candidate;
                }
            }

            return baseName;
        }

        private bool IsAncestorOf(int candidateAncestorId, int nodeId)
        {
            int cursor = nodeId;
            while (cursor != BoxFolder.RootId)
            {
                if (cursor == candidateAncestorId)
                {
                    return true;
                }

                int idx = IndexOfFolder(cursor);
                if (idx < 0)
                {
                    break;
                }

                cursor = _folders[idx].ParentId;
            }

            return false;
        }

        private int SubtreeHeight(int folderId)
        {
            int maxChildHeight = 0;
            for (int i = 0; i < _folders.Count; i++)
            {
                if (_folders[i].ParentId == folderId)
                {
                    int h = SubtreeHeight(_folders[i].Id);
                    if (h > maxChildHeight)
                    {
                        maxChildHeight = h;
                    }
                }
            }

            return 1 + maxChildHeight;
        }

        private static int CompareFolders(BoxFolder a, BoxFolder b)
        {
            int cmp = a.ParentId.CompareTo(b.ParentId);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return cmp != 0 ? cmp : a.Id.CompareTo(b.Id);
        }
    }
}
