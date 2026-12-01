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
        [SerializeField] private int _chunk;
        [SerializeField] private int _vertexCount;
        [SerializeField] private bool _hasNormals;
        [SerializeField] private ObjectKitColours _colours;
        [SerializeField] private int[] _indexCounts = Array.Empty<int>();

        [NonSerialized] internal ObjectKitTable Owner;

        internal ObjectKitPart(ObjectFunction function, ArchEra era, ArchRegion? region, int slot, int variant,
            Matrix4x4 toObject, string[] materials, bool damaged, int offset, int vertexCount, bool hasNormals,
            ObjectKitColours colours, int[] indexCounts, int chunk = 0)
        {
            _offset = offset;
            _chunk = chunk;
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
            return Owner.Chunk(Set, _chunk);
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

        // One set's part index (little-endian, deflated as IndexResource): int magic · strings (material names) ·
        // float4x4 column-major matrices, deduplicated by bit pattern · chunks: i32 packed offset, i32 packed length,
        // i32 raw length · parts: u16 function, u8 era, u8 slot, u8 variant, u8 flags (1 damaged, 2 normals), u8 colours,
        // u16 matrix, u8 n + u16[n] materials, u16 chunk, i32 offset in the chunk, i32 vertices, u8 n + i32[n] index
        // counts. The region is the set's (ObjectKitTable.SetOf).
        private const int IndexMagic = 0x324B4F49; // "IOK2"

        internal static List<ObjectKitPart> ReadIndex(byte[] bytes, int set) => ReadIndex(bytes, set, out _);

        internal static List<ObjectKitPart> ReadIndex(byte[] bytes, int set, out ObjectKitChunk[] chunks)
        {
            ArchRegion? region = set == 0 ? (ArchRegion?)null : ArchRegion.Ocean + (set - 1);
            using (var reader = new BinaryReader(new MemoryStream(bytes, false)))
            {
                if (reader.ReadInt32() != IndexMagic) throw new InvalidDataException($"object kit index {set}: bad magic, rebuild the table");
                var strings = new string[reader.ReadInt32()];
                for (int i = 0; i < strings.Length; i++) strings[i] = reader.ReadString();
                var matrices = new Matrix4x4[reader.ReadInt32()];
                for (int i = 0; i < matrices.Length; i++)
                {
                    var m = new Matrix4x4();
                    for (int e = 0; e < 16; e++) m[e] = reader.ReadSingle();
                    matrices[i] = m;
                }

                chunks = new ObjectKitChunk[reader.ReadInt32()];
                for (int i = 0; i < chunks.Length; i++)
                    chunks[i] = new ObjectKitChunk(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());

                var parts = new List<ObjectKitPart>(reader.ReadInt32());
                for (int count = parts.Capacity, k = 0; k < count; k++)
                {
                    var function = (ObjectFunction)reader.ReadUInt16();
                    var era = (ArchEra)reader.ReadByte();
                    int slot = reader.ReadByte();
                    int variant = reader.ReadByte();
                    int flags = reader.ReadByte();
                    var colours = (ObjectKitColours)reader.ReadByte();
                    Matrix4x4 toObject = matrices[reader.ReadUInt16()];
                    var materials = new string[reader.ReadByte()];
                    for (int i = 0; i < materials.Length; i++) materials[i] = strings[reader.ReadUInt16()];
                    int chunk = reader.ReadUInt16();
                    int offset = reader.ReadInt32();
                    int vertexCount = reader.ReadInt32();
                    var counts = new int[reader.ReadByte()];
                    for (int i = 0; i < counts.Length; i++) counts[i] = reader.ReadInt32();
                    parts.Add(new ObjectKitPart(function, era, region, slot, variant, toObject, materials, (flags & 1) != 0,
                        offset, vertexCount, (flags & 2) != 0, colours, counts, chunk));
                }

                return parts;
            }
        }

#if UNITY_EDITOR
        internal static byte[] WriteIndex(List<ObjectKitPart> parts) => WriteIndex(parts, Array.Empty<ObjectKitChunk>());

        internal static byte[] WriteIndex(List<ObjectKitPart> parts, IReadOnlyList<ObjectKitChunk> chunks)
        {
            var strings = new List<string>();
            var stringIds = new Dictionary<string, int>(StringComparer.Ordinal);
            var matrices = new List<Matrix4x4>();
            var matrixIds = new Dictionary<string, int>(StringComparer.Ordinal);
            var matrixOf = new int[parts.Count];
            for (int k = 0; k < parts.Count; k++)
            {
                foreach (string m in parts[k]._materials)
                {
                    if (stringIds.ContainsKey(m)) continue;
                    stringIds[m] = strings.Count;
                    strings.Add(m);
                }

                // By bit pattern, so -0 and 0 stay distinct and every part keeps its exact matrix.
                var key = new System.Text.StringBuilder(16 * 9);
                for (int e = 0; e < 16; e++) key.Append(BitConverter.SingleToInt32Bits(parts[k]._toObject[e])).Append(',');
                string id = key.ToString();
                if (!matrixIds.TryGetValue(id, out int index))
                {
                    index = matrixIds[id] = matrices.Count;
                    matrices.Add(parts[k]._toObject);
                }

                matrixOf[k] = index;
            }

            using (var memory = new MemoryStream())
            {
                using (var writer = new BinaryWriter(memory, System.Text.Encoding.UTF8, true))
                {
                    writer.Write(IndexMagic);
                    writer.Write(strings.Count);
                    foreach (string m in strings) writer.Write(m);
                    writer.Write(matrices.Count);
                    foreach (Matrix4x4 m in matrices)
                    {
                        for (int e = 0; e < 16; e++) writer.Write(m[e]);
                    }

                    writer.Write(chunks.Count);
                    foreach (ObjectKitChunk c in chunks)
                    {
                        writer.Write(c.PackedOffset);
                        writer.Write(c.PackedLength);
                        writer.Write(c.RawLength);
                    }

                    writer.Write(parts.Count);
                    for (int k = 0; k < parts.Count; k++)
                    {
                        ObjectKitPart p = parts[k];
                        writer.Write(checked((ushort)p._function));
                        writer.Write(checked((byte)p._era));
                        writer.Write(checked((byte)p._slot));
                        writer.Write(checked((byte)p._variant));
                        writer.Write((byte)((p._damaged ? 1 : 0) | (p._hasNormals ? 2 : 0)));
                        writer.Write((byte)p._colours);
                        writer.Write(checked((ushort)matrixOf[k]));
                        writer.Write(checked((byte)p._materials.Length));
                        foreach (string m in p._materials) writer.Write(checked((ushort)stringIds[m]));
                        writer.Write(checked((ushort)p._chunk));
                        writer.Write(p._offset);
                        writer.Write(p._vertexCount);
                        writer.Write(checked((byte)p._indexCounts.Length));
                        foreach (int c in p._indexCounts) writer.Write(c);
                    }
                }

                return memory.ToArray();
            }
        }
#endif
    }

    /// <summary>One independently deflated run of a set file: the parts of one (function, era) delivery.</summary>
    /// <remarks>Pre: written by ObjectKitTableBuilder. Post: immutable. Side effects: none.</remarks>
    internal readonly struct ObjectKitChunk
    {
        public readonly int PackedOffset;
        public readonly int PackedLength;
        public readonly int RawLength;

        public ObjectKitChunk(int packedOffset, int packedLength, int rawLength)
        {
            PackedOffset = packedOffset;
            PackedLength = packedLength;
            RawLength = rawLength;
        }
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

        // Part records live in one deflated index per set (IndexResource), not in this asset: 126 000 serialized parts made
        // a ~60 MB YAML asset that Resources.Load deserialized whole, while a planet reads only the shared set and its own.
        [SerializeField] private int[] _indexLengths = new int[SetCount];

        // A set file is one deflate stream per (function, era) chunk. The packed file stays loaded as native TextAsset
        // data; only chunks a planet actually assembles are inflated, into a capped managed cache. Holding whole inflated
        // sets kept ~58 MB of managed heap per set for the run, and the Mono heap does not shrink.
        private const int ChunkCacheBytes = 16 << 20;

        [NonSerialized] private TextAsset[] _packed;
        [NonSerialized] private ObjectKitChunk[][] _chunks;
        [NonSerialized] private Dictionary<long, byte[]> _inflated;
        [NonSerialized] private int _inflatedBytes;
        [NonSerialized] private List<ObjectKitPart>[] _setParts;
        [NonSerialized] private List<ObjectKitPart> _all;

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
        /// <remarks>Pre: main thread. Post: non-null. Side effects: loads every set's index on first call.</remarks>
        public IReadOnlyList<ObjectKitPart> Parts
        {
            get
            {
                if (_all != null) return _all;
                var all = new List<ObjectKitPart>();
                for (int set = 0; set < SetCount; set++) all.AddRange(EnsureIndexed(set));
                _all = all;
                return _all;
            }
        }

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
            return Lookup(region).TryGetValue(Key(function, era, region, slot, DamagedKey), out part);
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
            return Lookup(region).TryGetValue(Key(function, era, region, slot, variant), out part);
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
            if (_packed == null) return;
            int kept = keep.HasValue && keep.Value >= ArchRegion.Ocean && keep.Value <= ArchRegion.Metropolis ? SetOf(keep) : 0;
            for (int set = 1; set < SetCount; set++)
            {
                if (set == kept || _packed[set] == null) continue;
                Resources.UnloadAsset(_packed[set]);
                _packed[set] = null;
            }

            // Cached chunks are small and re-inflate on demand; dropping them all is simpler than tracking their sets.
            _inflated?.Clear();
            _inflatedBytes = 0;
        }

        /// <summary>Resources path of one set's deflated part index ("ObjectKit/shared_index"…).</summary>
        /// <remarks>Pre: 0 &lt;= set &lt; SetCount. Post: non-empty. Side effects: none.</remarks>
        public static string IndexResource(int set) => SetResource(set) + "_index";

        internal byte[] Chunk(int set, int chunk)
        {
            _inflated ??= new Dictionary<long, byte[]>();
            long key = (long)set << 32 | (uint)chunk;
            if (_inflated.TryGetValue(key, out byte[] cached)) return cached;

            EnsureIndexed(set);
            ObjectKitChunk span = _chunks[set][chunk];
            _packed ??= new TextAsset[SetCount];
            if (_packed[set] == null)
            {
                _packed[set] = Resources.Load<TextAsset>(SetResource(set));
                if (_packed[set] == null) throw new InvalidOperationException($"missing Resources/{SetResource(set)}: rebuild the object kit table");
            }

            // GetData views the native bytes; only this chunk's packed slice is copied to the managed heap.
            byte[] packed = _packed[set].GetData<byte>().GetSubArray(span.PackedOffset, span.PackedLength).ToArray();
            byte[] raw = Inflate(packed, span.RawLength, SetResource(set));
            if (_inflatedBytes + raw.Length > ChunkCacheBytes)
            {
                // Dumb eviction: a planet's working set is a few hundred ~70 KB chunks, so a full clear is rare.
                _inflated.Clear();
                _inflatedBytes = 0;
            }

            _inflated[key] = raw;
            _inflatedBytes += raw.Length;
            return raw;
        }

        private static byte[] Inflate(byte[] packed, int length, string resource)
        {
            var bytes = new byte[length];
            using (var source = new MemoryStream(packed, false))
            using (var inflate = new DeflateStream(source, CompressionMode.Decompress))
            {
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = inflate.Read(bytes, read, bytes.Length - read);
                    if (n <= 0) throw new InvalidDataException($"{resource} is shorter than the table expects");
                    read += n;
                }
            }

            return bytes;
        }

        private static byte[] InflateResource(string resource, int length)
        {
            var asset = Resources.Load<TextAsset>(resource);
            if (asset == null) throw new InvalidOperationException($"missing Resources/{resource}: rebuild the object kit table");
            byte[] bytes = Inflate(asset.bytes, length, resource);
            Resources.UnloadAsset(asset);
            return bytes;
        }

        // Regions without their own kit forms (Verdant…) have no set: nothing to find, as when every part was in one list.
        private Dictionary<long, ObjectKitPart> Lookup(ArchRegion? region)
        {
            _index ??= new Dictionary<long, ObjectKitPart>();
            if (region.HasValue && (region.Value < ArchRegion.Ocean || region.Value > ArchRegion.Metropolis)) return _index;
            EnsureIndexed(SetOf(region));
            return _index;
        }

        private List<ObjectKitPart> EnsureIndexed(int set)
        {
            _index ??= new Dictionary<long, ObjectKitPart>();
            _setParts ??= new List<ObjectKitPart>[SetCount];
            _chunks ??= new ObjectKitChunk[SetCount][];
            if (_setParts[set] != null) return _setParts[set];
            ObjectKitChunk[] chunks = Array.Empty<ObjectKitChunk>();
            List<ObjectKitPart> parts = _indexLengths[set] == 0 ? new List<ObjectKitPart>()
                : ObjectKitPart.ReadIndex(InflateResource(IndexResource(set), _indexLengths[set]), set, out chunks);
            _chunks[set] = chunks;
            foreach (ObjectKitPart p in parts)
            {
                p.Owner = this;
                _index[Key(p.Function, p.Era, p.Region, p.Slot, p.Damaged ? DamagedKey : p.Variant)] = p;
            }

            _setParts[set] = parts;
            return parts;
        }

#if UNITY_EDITOR
        internal void Replace(int[] indexLengths)
        {
            _indexLengths = indexLengths;
            _index = null;
            _setParts = null;
            _all = null;
            _packed = null;
            _chunks = null;
            _inflated = null;
            _inflatedBytes = 0;
        }
#endif

        private static long Key(ObjectFunction function, ArchEra era, ArchRegion? region, int slot, int variant) =>
            ((((long)function * 16 + (long)era) * 16 + (region.HasValue ? (long)region.Value + 1 : 0)) * 64 + slot) * 64 + variant;
    }
}
