using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Cosmimera.Core.Contracts;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>One delivered part base shape: a slot variant of one (function, era) kit, shared or of one four-planet region.</summary>
    /// <remarks>Pre: written by ObjectKitTableBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public sealed class ObjectKitPart
    {
        [SerializeField] private ObjectFunction _function;
        [SerializeField] private ArchEra _era;
        [SerializeField] private int _slot;
        [SerializeField] private int _variant;
        [SerializeField] private Matrix4x4 _toObject = Matrix4x4.identity;
        [SerializeField] private string[] _materials = Array.Empty<string>();

        // A flag rather than a sentinel region: parts serialized before Q-A38 deserialize with false, i.e. shared.
        [SerializeField] private bool _regional;
        [SerializeField] private ArchRegion _region;

        // Q-A43: the slot's one broken base shape; parts serialized before it deserialize as intact.
        [SerializeField] private bool _damaged;

        // Q-A45: geometry lives in the set's blob (ObjectKitTable.SetResource), not in a Unity Mesh, so the build carries
        // no kit meshes (no GPU copies, no tangents) and only the sets a planet reads are ever decompressed.
        [SerializeField] private int _offset;
        [SerializeField] private int _vertexCount;
        [SerializeField] private bool _hasNormals;
        [SerializeField] private ObjectKitColours _colours;
        [SerializeField] private int[] _indexCounts = Array.Empty<int>();

        [NonSerialized] internal ObjectKitTable Owner;

        internal ObjectKitPart(ObjectFunction function, ArchEra era, ArchRegion? region, int slot, int variant,
            Matrix4x4 toObject, string[] materials, bool damaged, int offset, int vertexCount, bool hasNormals,
            ObjectKitColours colours, int[] indexCounts)
        {
            _offset = offset;
            _vertexCount = vertexCount;
            _hasNormals = hasNormals;
            _colours = colours;
            _indexCounts = indexCounts;
            _damaged = damaged;
            _function = function;
            _era = era;
            _regional = region.HasValue;
            _region = region.GetValueOrDefault();
            _slot = slot;
            _variant = variant;
            _toObject = toObject;
            _materials = materials;
        }

        /// <summary>Function slot of the kit.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public ObjectFunction Function => _function;

        /// <summary>Era whose functional equivalent the kit models (the spec's FormEra).</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public ArchEra Era => _era;

        /// <summary>Four-planet region whose own form this is, or null for the shared form.</summary>
        /// <remarks>REQ: everyday-objects.md#四星球形體. Pre: none. Post: null or ≥ ArchRegion.Ocean. Side effects: none.</remarks>
        public ArchRegion? Region => _regional ? _region : (ArchRegion?)null;

        /// <summary>Part slot index, in ObjectLookSpec.PartVariants order.</summary>
        /// <remarks>Pre: none. Post: in [0, ObjectCatalog.SlotCount(family)). Side effects: none.</remarks>
        public int Slot => _slot;

        /// <summary>Base-shape index within the slot.</summary>
        /// <remarks>Pre: none. Post: in [0, ObjectLooks.VariantsPerSlot). Side effects: none.</remarks>
        public int Variant => _variant;

        /// <summary>Vertex count of the base shape (FBX node space, as the importer produced it).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int VertexCount => _vertexCount;

        /// <summary>Submesh count (one per forge material).</summary>
        /// <remarks>Pre: none. Post: == Materials.Count. Side effects: none.</remarks>
        public int SubmeshCount => _indexCounts.Length;

        /// <summary>Triangle-index count of one submesh.</summary>
        /// <remarks>Pre: 0 &lt;= submesh &lt; SubmeshCount. Post: multiple of 3. Side effects: none.</remarks>
        public int IndexCount(int submesh)
        {
            Contract.Requires(submesh >= 0 && submesh < _indexCounts.Length, "submesh in range");
            return _indexCounts[submesh];
        }

        /// <summary>Replaces <paramref name="into"/> with the vertex positions, equal to Mesh.GetVertices on the imported FBX.</summary>
        /// <remarks>
        /// Pre: into non-null; part obtained from a table lookup; main thread. Post: into.Count == VertexCount.
        /// Side effects: may load and decompress this part's set on first use.
        /// </remarks>
        public void GetVertices(List<Vector3> into)
        {
            Contract.Requires(into != null, "into required");
            into.Clear();
            ReadOnlySpan<Vector3> src = MemoryMarshal.Cast<byte, Vector3>(Blob().AsSpan(_offset, _vertexCount * 12));
            for (int i = 0; i < src.Length; i++) into.Add(src[i]);
        }

        /// <summary>Replaces <paramref name="into"/> with the vertex normals, or empties it when the mesh had none.</summary>
        /// <remarks>Pre: as GetVertices. Post: into.Count is VertexCount or 0. Side effects: may load this part's set.</remarks>
        public void GetNormals(List<Vector3> into)
        {
            Contract.Requires(into != null, "into required");
            into.Clear();
            if (!_hasNormals) return;
            ReadOnlySpan<Vector3> src = MemoryMarshal.Cast<byte, Vector3>(Blob().AsSpan(NormalOffset, _vertexCount * 12));
            for (int i = 0; i < src.Length; i++) into.Add(src[i]);
        }

        /// <summary>Replaces <paramref name="into"/> with the forge colour masks, or empties it when the mesh had none.</summary>
        /// <remarks>
        /// Pre: as GetVertices. Post: into.Count is VertexCount or 0; values equal Mesh.GetColors on the imported FBX
        /// (bytes are only stored when every channel round-trips exactly through the Color32 → Color conversion).
        /// Side effects: may load this part's set.
        /// </remarks>
        public void GetColors(List<Color> into)
        {
            Contract.Requires(into != null, "into required");
            into.Clear();
            if (_colours == ObjectKitColours.Bytes)
            {
                ReadOnlySpan<Color32> src = MemoryMarshal.Cast<byte, Color32>(Blob().AsSpan(ColourOffset, _vertexCount * 4));
                for (int i = 0; i < src.Length; i++) into.Add(src[i]);
            }
            else if (_colours == ObjectKitColours.Floats)
            {
                ReadOnlySpan<Color> src = MemoryMarshal.Cast<byte, Color>(Blob().AsSpan(ColourOffset, _vertexCount * 16));
                for (int i = 0; i < src.Length; i++) into.Add(src[i]);
            }
        }

        /// <summary>Replaces <paramref name="into"/> with one submesh's triangle indices.</summary>
        /// <remarks>
        /// Pre: into non-null; 0 &lt;= submesh &lt; SubmeshCount. Post: into.Count == IndexCount(submesh); every index &lt; VertexCount.
        /// Side effects: may load this part's set.
        /// </remarks>
        public void GetTriangles(List<int> into, int submesh)
        {
            Contract.Requires(into != null, "into required");
            Contract.Requires(submesh >= 0 && submesh < _indexCounts.Length, "submesh in range");
            into.Clear();
            int at = IndexOffset;
            for (int s = 0; s < submesh; s++) at += Align4(_indexCounts[s] * IndexSize(_vertexCount));
            byte[] blob = Blob();
            if (IndexSize(_vertexCount) == 2)
            {
                ReadOnlySpan<ushort> src = MemoryMarshal.Cast<byte, ushort>(blob.AsSpan(at, _indexCounts[submesh] * 2));
                for (int i = 0; i < src.Length; i++) into.Add(src[i]);
            }
            else
            {
                ReadOnlySpan<int> src = MemoryMarshal.Cast<byte, int>(blob.AsSpan(at, _indexCounts[submesh] * 4));
                for (int i = 0; i < src.Length; i++) into.Add(src[i]);
            }
        }

        // One part in its set blob (little-endian, every block 4-byte aligned): positions float3[n] · normals float3[n]
        // (if any) · colours Color32[n] or Color[n] (if any) · per submesh indices (ushort when n <= 65536, else int),
        // each padded to 4 bytes. ObjectKitTableBuilder.WritePart writes exactly this.
        internal static int IndexSize(int vertexCount) => vertexCount <= 65536 ? 2 : 4;

        internal static int ColourBytes(ObjectKitColours colours, int vertexCount) =>
            colours == ObjectKitColours.Bytes ? vertexCount * 4 : colours == ObjectKitColours.Floats ? vertexCount * 16 : 0;

        internal static int Align4(int n) => (n + 3) & ~3;

        private int NormalOffset => _offset + _vertexCount * 12;
        private int ColourOffset => NormalOffset + (_hasNormals ? _vertexCount * 12 : 0);
        private int IndexOffset => ColourOffset + ColourBytes(_colours, _vertexCount);

        internal int Set => ObjectKitTable.SetOf(Region);

        private byte[] Blob()
        {
            Contract.Requires(Owner != null, "parts must come from a table lookup");
            return Owner.SetBlob(Set);
        }

        /// <summary>FBX node space → kit object space (Unity axes: +Y up, grip or ground point at the origin).</summary>
        /// <remarks>Pre: none. Post: affine. Side effects: none.</remarks>
        public Matrix4x4 ToObject => _toObject;

        /// <summary>Forge material name per submesh, without the "m_" prefix (wood, brass, glow_cyan…).</summary>
        /// <remarks>Pre: none. Post: Count == SubmeshCount. Side effects: none.</remarks>
        public IReadOnlyList<string> Materials => _materials;

        /// <summary>Whether this is the slot's broken base shape (forge <c>&lt;slot&gt;_dmg</c>, Q-A43).</summary>
        /// <remarks>Pre: none. Post: Variant == 0 when true. Side effects: none.</remarks>
        public bool Damaged => _damaged;
    }

    /// <summary>How a kit part stores its colour masks (Q-A45).</summary>
    /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
    public enum ObjectKitColours : byte
    {
        None,

        /// <summary>Color32: every channel round-trips exactly through the Color32 → Color conversion.</summary>
        Bytes,
        Floats,
    }

    /// <summary>Index of the forge part kits under Assets/_Project/Art/Objects, so the runtime can assemble without the FBX importer.</summary>
    /// <remarks>
    /// REQ: docs/decisions/ADR-0016-forge-procedural-part-kits.md (決定 3). Generated by ObjectKitTableBuilder from
    /// object-kit.json; never hand-edited.
    /// Pre: none. Post: lookups are read-only. Side effects: builds a lookup dictionary on first query.
    /// </remarks>
    public sealed class ObjectKitTable : ScriptableObject
    {
        /// <summary>Resources name of the generated table.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const string ResourceName = "ObjectKitTable";

        /// <summary>Resources folder of the per-set geometry blobs (Q-A45).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const string SetFolder = "ObjectKit";

        /// <summary>Number of geometry sets: the shared forms plus the four-planet regions Ocean…Metropolis.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int SetCount = 1 + ArchRegion.Metropolis - ArchRegion.Ocean + 1;

        private static ObjectKitTable _shared;
        private static bool _sharedLoaded;

        [SerializeField] private List<ObjectKitPart> _parts = new List<ObjectKitPart>();
        [SerializeField] private int[] _setLengths = new int[SetCount];

        [NonSerialized] private byte[][] _blobs;

        private Dictionary<long, ObjectKitPart> _index;

        /// <summary>The generated table, or null when the forge kits have not been delivered.</summary>
        /// <remarks>
        /// Loaded from Resources rather than injected: the static builders that need it (NpcMeshes) are reached from
        /// six composition paths (populace, trainers, beginner quest, trials, main-world NPCs, editor captures).
        /// Pre: main thread. Post: the same instance on every call. Side effects: loads the asset on first call.
        /// </remarks>
        public static ObjectKitTable Shared
        {
            get
            {
                if (!_sharedLoaded)
                {
                    _shared = Resources.Load<ObjectKitTable>(ResourceName);
                    _sharedLoaded = true;
                }

                return _shared;
            }
        }

        /// <summary>Every delivered part.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<ObjectKitPart> Parts => _parts;

        /// <summary>Whether every slot of (function, era) has all its variants.</summary>
        /// <remarks>Pre: function and era defined. Post: true ⇒ TryGet succeeds for every slot and variant. Side effects: may build the index.</remarks>
        public bool Has(ObjectFunction function, ArchEra era) => Has(function, era, null);

        /// <summary>Whether every slot of (function, era) has all its variants in <paramref name="region"/>'s own form.</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#四星球形體. Pre: function and era defined. Post: region null ⇔ Has(function, era);
        /// true ⇒ TryGet(function, era, region, …) succeeds for every slot and variant. Side effects: may build the index.
        /// </remarks>
        public bool Has(ObjectFunction function, ArchEra era, ArchRegion? region)
        {
            int slots = ObjectCatalog.SlotCount(ObjectCatalog.Get(function).Family);
            for (int s = 0; s < slots; s++)
            {
                for (int v = 0; v < ObjectLooks.VariantsPerSlot; v++)
                {
                    if (!TryGet(function, era, region, s, v, out _)) return false;
                }
            }

            return true;
        }

        /// <summary>Whether <paramref name="function"/> is delivered for every era.</summary>
        /// <remarks>
        /// Every era, not just the viewer's: an Import or Relic draws its form from another era's kit.
        /// Pre: function defined. Post: true ⇒ Has(function, era) for every ArchEra. Side effects: may build the index.
        /// </remarks>
        /// <summary>Whether every slot of a delivery also has its broken base shape (Q-A43).</summary>
        /// <remarks>
        /// Pre: function, era (and region when given) defined. Post: true iff TryGetDamaged succeeds for every slot.
        /// Side effects: builds the lookup index on first use.
        /// </remarks>
        public bool HasDamaged(ObjectFunction function, ArchEra era, ArchRegion? region)
        {
            int slots = ObjectCatalog.SlotCount(ObjectCatalog.Get(function).Family);
            for (int s = 0; s < slots; s++)
            {
                if (!TryGetDamaged(function, era, region, s, out _)) return false;
            }

            return true;
        }

        /// <summary>Looks up a slot's broken base shape (Q-A43).</summary>
        /// <remarks>
        /// Pre: era (and region when given) defined; slot &gt;= 0. Post: true iff the kit delivered <c>&lt;slot&gt;_dmg</c>
        ///      for that (function, era, region); part.Damaged is then true. Side effects: builds the lookup index on first use.
        /// </remarks>
        public bool TryGetDamaged(ObjectFunction function, ArchEra era, ArchRegion? region, int slot, out ObjectKitPart part)
        {
            Contract.Requires(!region.HasValue || Enum.IsDefined(typeof(ArchRegion), region.Value), "region must be defined");
            Contract.Requires(Enum.IsDefined(typeof(ArchEra), era), "era must be defined");
            Contract.Requires(slot >= 0, "slot >= 0");
            return Index().TryGetValue(Key(function, era, region, slot, DamagedKey), out part);
        }

        public bool HasEveryEra(ObjectFunction function)
        {
            foreach (ArchEra era in Enum.GetValues(typeof(ArchEra)))
            {
                if (!Has(function, era)) return false;
            }

            return true;
        }

        /// <summary>Finds one part base shape.</summary>
        /// <remarks>
        /// Pre: era defined; slot ≥ 0; variant in [0, ObjectLooks.VariantsPerSlot).
        /// Post: true ⇒ part non-null with readable geometry. Side effects: builds the index on first call.
        /// </remarks>
        public bool TryGet(ObjectFunction function, ArchEra era, int slot, int variant, out ObjectKitPart part) =>
            TryGet(function, era, null, slot, variant, out part);

        /// <summary>Finds one part base shape of the shared form (region null) or of a four-planet region's own form.</summary>
        /// <remarks>
        /// Pre: era defined; region null or defined; slot ≥ 0; variant in [0, ObjectLooks.VariantsPerSlot).
        /// Post: true ⇒ part non-null with readable geometry and part.Region == region. Side effects: builds the index on first call.
        /// </remarks>
        public bool TryGet(ObjectFunction function, ArchEra era, ArchRegion? region, int slot, int variant, out ObjectKitPart part)
        {
            Contract.Requires(!region.HasValue || Enum.IsDefined(typeof(ArchRegion), region.Value), "region must be defined");
            Contract.Requires(Enum.IsDefined(typeof(ArchEra), era), "era must be defined");
            Contract.Requires(slot >= 0 && variant >= 0 && variant < ObjectLooks.VariantsPerSlot, "slot >= 0, variant in range");
            return Index().TryGetValue(Key(function, era, region, slot, variant), out part);
        }

        // Broken parts share the key space with a variant index no kit uses (variants stay below 64 in Key).
        private const int DamagedKey = 63;

        /// <summary>Geometry set of a part's region: 0 for the shared forms, 1… for Ocean…Metropolis.</summary>
        /// <remarks>Pre: region null or in [Ocean, Metropolis]. Post: in [0, SetCount). Side effects: none.</remarks>
        public static int SetOf(ArchRegion? region)
        {
            if (!region.HasValue) return 0;
            Contract.Requires(region.Value >= ArchRegion.Ocean && region.Value <= ArchRegion.Metropolis, "kit regions are Ocean…Metropolis");
            return region.Value - ArchRegion.Ocean + 1;
        }

        /// <summary>Resources path of one set's deflated blob ("ObjectKit/shared", "ObjectKit/Ocean"…).</summary>
        /// <remarks>Pre: 0 &lt;= set &lt; SetCount. Post: non-empty. Side effects: none.</remarks>
        public static string SetResource(int set)
        {
            Contract.Requires(set >= 0 && set < SetCount, "set in range");
            return SetFolder + "/" + (set == 0 ? "shared" : (ArchRegion.Ocean + (set - 1)).ToString());
        }

        /// <summary>Drops the decompressed geometry of every regional set but <paramref name="keep"/>'s.</summary>
        /// <remarks>
        /// REQ: Q-A45 — one planet only reads the shared forms and its own region; call on planet change.
        /// Pre: keep null or any defined region; main thread. Post: dropped sets reload on their next read.
        /// Side effects: releases managed memory.
        /// </remarks>
        public void ReleaseSetsExcept(ArchRegion? keep)
        {
            if (_blobs == null) return;
            int kept = keep.HasValue && keep.Value >= ArchRegion.Ocean && keep.Value <= ArchRegion.Metropolis ? SetOf(keep) : 0;
            for (int set = 1; set < SetCount; set++)
            {
                if (set != kept) _blobs[set] = null;
            }
        }

        internal byte[] SetBlob(int set)
        {
            _blobs ??= new byte[SetCount][];
            if (_blobs[set] != null) return _blobs[set];
            var asset = Resources.Load<TextAsset>(SetResource(set));
            if (asset == null) throw new InvalidOperationException($"missing Resources/{SetResource(set)}: rebuild the object kit table");
            var blob = new byte[_setLengths[set]];
            using (var raw = new MemoryStream(asset.bytes, false))
            using (var inflate = new DeflateStream(raw, CompressionMode.Decompress))
            {
                int read = 0;
                while (read < blob.Length)
                {
                    int n = inflate.Read(blob, read, blob.Length - read);
                    if (n <= 0) throw new InvalidDataException($"{SetResource(set)} is shorter than the table expects");
                    read += n;
                }
            }

            // The deflated copy is only read once; unloading it leaves one copy of the set in memory.
            Resources.UnloadAsset(asset);
            _blobs[set] = blob;
            return blob;
        }

        private Dictionary<long, ObjectKitPart> Index()
        {
            if (_index != null) return _index;
            _index = new Dictionary<long, ObjectKitPart>(_parts.Count);
            foreach (ObjectKitPart p in _parts)
            {
                if (p == null) continue;
                p.Owner = this;
                _index[Key(p.Function, p.Era, p.Region, p.Slot, p.Damaged ? DamagedKey : p.Variant)] = p;
            }

            return _index;
        }

#if UNITY_EDITOR
        internal void Replace(List<ObjectKitPart> parts, int[] setLengths)
        {
            _parts = parts;
            _setLengths = setLengths;
            _index = null;
            _blobs = null;
        }
#endif

        private static long Key(ObjectFunction function, ArchEra era, ArchRegion? region, int slot, int variant) =>
            ((((long)function * 16 + (long)era) * 16 + (region.HasValue ? (long)region.Value + 1 : 0)) * 64 + slot) * 64 + variant;
    }
}
