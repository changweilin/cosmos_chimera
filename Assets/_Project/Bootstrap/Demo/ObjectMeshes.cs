using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Assembles one everyday object from the forge part kits: one base shape per slot, merged into a single mesh with
    /// the look's palette, wear, damage and glow baked into vertex colours for the shared ToonScenery materials.
    /// </summary>
    /// <remarks>
    /// REQ: docs/design/everyday-objects.md#美術路線 (step 3), ADR-0016 決定 3. Geometry comes from the kit of the
    /// spec's FormEra (the mechanism must read as what it is), in the Parts region's own form where delivered (#四星球形體); materials are swapped to the Parts era's craft for a
    /// Retrofit, so a wood-framed "game console" keeps the console silhouette.
    /// Every object shares the same two materials (<see cref="CreateMaterials"/>), so the SRP batcher draws them in one
    /// batch even though each mesh is unique.
    /// Pre: main thread (creates Meshes). Post: same spec and kit → identical mesh. Side effects: allocates Meshes.
    /// </remarks>
    public static class ObjectMeshes
    {
        /// <summary>Submesh of the opaque body (material 0 of <see cref="CreateMaterials"/>).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int BodySubmesh = 0;

        /// <summary>Submesh of screens, cores, flames and runes (material 1 of <see cref="CreateMaterials"/>).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int GlowSubmesh = 1;

        /// <summary>ToonScenery _Glow of the glow material; per-object strength is baked into the vertex colour.</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float GlowMaterialStrength = 1.4f;

        // A dark lamp or screen still reads as glass, not as a hole.
        private const float UnlitGlow = 0.18f;

        private static readonly Color Rust = new Color(0.46f, 0.25f, 0.14f);

        private static readonly string[] Roles = { "body", "fit", "grip", "accent", "metal" };

        // REQ: forge tools/object-kit/kit_lib.py STYLE — the era craft each material role resolves to. Must match the
        // forge table: a Retrofit maps a material back to its role in the form era and forward to the look era.
        private static readonly Dictionary<ArchEra, string[]> Craft = new Dictionary<ArchEra, string[]>
        {
            { ArchEra.Primal, new[] { "wood", "rope", "hide", "bone", "stone" } },
            { ArchEra.Agrarian, new[] { "wood", "iron", "leather", "iron", "iron" } },
            { ArchEra.Mercantile, new[] { "wood_dark", "brass", "leather", "brass", "iron" } },
            { ArchEra.Industrial, new[] { "steel", "steel", "rubber", "paint", "steel" } },
            { ArchEra.Steampunk, new[] { "brass", "copper", "leather", "brass", "brass" } },
            { ArchEra.Future, new[] { "shell", "shell_dark", "rubber", "paint", "shell_dark" } },
            { ArchEra.Wasteland, new[] { "rust", "iron", "cloth", "paint", "rust" } },
            { ArchEra.Ancient, new[] { "stone", "stone_dark", "stone", "gold", "stone" } },
        };

        // REQ: forge tools/object-kit/kit_lib.py REGION_STYLE — the four newer planets' own craft per era (Q-A38), used
        // for kits of their own form so a Retrofit swaps bamboo for rattan rather than leaving it untouched.
        private static readonly Dictionary<ArchRegion, Dictionary<ArchEra, string[]>> RegionCraft =
            new Dictionary<ArchRegion, Dictionary<ArchEra, string[]>>
        {
            {
                ArchRegion.Ocean, new Dictionary<ArchEra, string[]>
                {
                    { ArchEra.Primal, new[] { "bamboo", "rattan", "rattan", "bone", "stone" } },
                    { ArchEra.Agrarian, new[] { "teak", "rattan", "rattan", "iron", "iron" } },
                    { ArchEra.Mercantile, new[] { "lacquer", "brass", "rattan", "gold", "iron" } },
                    { ArchEra.Industrial, new[] { "steel", "paint", "rattan", "paint", "steel" } },
                    { ArchEra.Ancient, new[] { "stone", "stone_dark", "stone", "bone", "stone" } },
                    { ArchEra.Steampunk, new[] { "brass", "copper", "rattan", "brass", "brass" } },
                    { ArchEra.Future, new[] { "glass", "shell", "rubber", "shell", "shell_dark" } },
                    { ArchEra.Wasteland, new[] { "paint", "rope", "cloth", "paint", "rust" } },
                }
            },
            {
                ArchRegion.Gale, new Dictionary<ArchEra, string[]>
                {
                    { ArchEra.Primal, new[] { "gourd", "hide", "hide", "bone", "stone" } },
                    { ArchEra.Agrarian, new[] { "wood", "leather", "leather", "paint", "iron" } },
                    { ArchEra.Mercantile, new[] { "wood_dark", "brass", "leather", "brass", "iron" } },
                    { ArchEra.Industrial, new[] { "steel", "paint", "leather", "paint", "steel" } },
                    { ArchEra.Ancient, new[] { "clay", "stone_dark", "stone", "gold", "stone" } },
                    { ArchEra.Steampunk, new[] { "brass", "leather", "leather", "brass", "brass" } },
                    { ArchEra.Future, new[] { "clay", "shell", "cloth", "shell", "clay" } },
                    { ArchEra.Wasteland, new[] { "rust", "rubber", "cloth", "paint", "rust" } },
                }
            },
            {
                ArchRegion.Radiant, new Dictionary<ArchEra, string[]>
                {
                    { ArchEra.Primal, new[] { "clay", "rope", "cloth", "paint", "stone" } },
                    { ArchEra.Agrarian, new[] { "wood", "copper", "cloth", "copper", "copper" } },
                    { ArchEra.Mercantile, new[] { "wood_dark", "brass", "cloth", "enamel", "iron" } },
                    { ArchEra.Industrial, new[] { "iron", "paint", "leather", "sandstone", "steel" } },
                    { ArchEra.Ancient, new[] { "sandstone", "marble", "sandstone", "gold", "stone" } },
                    { ArchEra.Steampunk, new[] { "brass", "brass", "leather", "marble", "brass" } },
                    { ArchEra.Future, new[] { "shell", "gold", "shell", "gold", "shell_dark" } },
                    { ArchEra.Wasteland, new[] { "tarp", "iron", "cloth", "tarp", "iron" } },
                }
            },
            {
                ArchRegion.Metropolis, new Dictionary<ArchEra, string[]>
                {
                    { ArchEra.Primal, new[] { "iron", "stone_dark", "hide", "iron", "iron" } },
                    { ArchEra.Agrarian, new[] { "wood", "iron", "leather", "iron", "iron" } },
                    { ArchEra.Mercantile, new[] { "leather", "brass", "leather", "gold", "iron" } },
                    { ArchEra.Industrial, new[] { "chrome", "paint", "rubber", "chrome", "chrome" } },
                    { ArchEra.Ancient, new[] { "stone_dark", "chrome", "stone", "gold", "stone" } },
                    { ArchEra.Steampunk, new[] { "brass", "copper", "leather", "brass", "brass" } },
                    { ArchEra.Future, new[] { "shell_dark", "chrome", "rubber", "chrome", "chrome" } },
                    { ArchEra.Wasteland, new[] { "rust", "shell_dark", "cloth", "paint", "rust" } },
                }
            },
        };

        // REQ: forge kit_lib.py PALETTE — neutral swatches; region colour is mixed in by Tint.
        private static readonly Dictionary<string, Color> Swatch = new Dictionary<string, Color>
        {
            { "wood", Hex(0x8a5a34) }, { "wood_dark", Hex(0x5e3b24) }, { "bark", Hex(0x6b4a2e) }, { "bone", Hex(0xe6dcc2) },
            { "hide", Hex(0xc9a27a) }, { "rope", Hex(0xb89a62) }, { "leather", Hex(0x7a4a2a) }, { "cloth", Hex(0x8fae6a) },
            { "iron", Hex(0x5d6166) }, { "steel", Hex(0x9aa1a8) }, { "rust", Hex(0x94512c) }, { "brass", Hex(0xc99b3c) },
            { "copper", Hex(0xb8673a) }, { "paint", Hex(0x4f8a4a) }, { "rubber", Hex(0x2e2f31) }, { "shell", Hex(0xe9ece6) },
            { "shell_dark", Hex(0x56636a) }, { "glass", Hex(0xa9d6dc) }, { "stone", Hex(0xa39d8e) }, { "stone_dark", Hex(0x6f6a60) },
            { "ceramic", Hex(0xc88a5a) }, { "glaze", Hex(0x4e8c7a) }, { "gold", Hex(0xe0b84a) }, { "feather", Hex(0xd8d4cc) },
            { "glow_amber", Hex(0xffb347) }, { "glow_cyan", Hex(0x5ff3ff) }, { "glow_rune", Hex(0x4fffd0) }, { "glow_dim", Hex(0xffd27a) },
            { "bamboo", Hex(0xc9b46a) }, { "rattan", Hex(0xb08a4e) }, { "teak", Hex(0x9a6a3c) }, { "lacquer", Hex(0x8e2a22) },
            { "gourd", Hex(0xc99a52) }, { "clay", Hex(0xa8603a) }, { "sandstone", Hex(0xc4774f) }, { "marble", Hex(0xece6da) },
            { "chrome", Hex(0xc9d2da) }, { "enamel", Hex(0x2f7fa8) }, { "tarp", Hex(0xd0683a) }, { "glow_green", Hex(0x7dff9a) },
        };

        private static readonly HashSet<string> Metals = new HashSet<string> { "iron", "steel", "brass", "copper", "rust", "gold", "chrome" };

        /// <summary>The two shared materials every assembled object is drawn with: [body, glow].</summary>
        /// <remarks>
        /// Pre: scenery is Cosmimera/ToonScenery. Post: two new materials, GPU instancing on; index matches
        /// <see cref="BodySubmesh"/> and <see cref="GlowSubmesh"/>. Side effects: allocates Materials.
        /// </remarks>
        public static Material[] CreateMaterials(Shader scenery)
        {
            Contract.Requires(scenery != null, "shader required");
            Material body = PlanetLook.SceneryMaterial(scenery, Color.white, Color.white, 0f, 0f, 0f, 0f);
            Material glow = PlanetLook.SceneryMaterial(scenery, Color.white, Color.white, 0f, 0f, 0f, GlowMaterialStrength);
            body.name = "ObjectBody";
            glow.name = "ObjectGlow";
            body.enableInstancing = true;
            glow.enableInstancing = true;
            return new[] { body, glow };
        }

        /// <summary>Material a kit part is drawn in once the look era's craft replaces the form era's.</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#時代錯置 (仿製: 當地工藝). Pre: material non-null; eras defined.
        /// Post: formEra == lookEra or a glow / role-less material → unchanged; otherwise the look era's material for the
        /// first role the form era resolves to that material. Side effects: none.
        /// </remarks>
        public static string KitMaterial(string material, ArchEra formEra, ArchEra lookEra) =>
            KitMaterial(material, formEra, lookEra, null);

        /// <summary>As <see cref="KitMaterial(string, ArchEra, ArchEra)"/>, for a kit of <paramref name="kitRegion"/>'s own form.</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#四星球形體. Pre: material non-null; eras defined; kitRegion null or a region with its own
        /// craft (≥ Ocean). Post: kitRegion null ⇔ the shared craft table; otherwise roles resolve through that region's
        /// craft in both eras. Side effects: none.
        /// </remarks>
        public static string KitMaterial(string material, ArchEra formEra, ArchEra lookEra, ArchRegion? kitRegion)
        {
            Contract.Requires(material != null, "material required");
            Contract.Requires(Enum.IsDefined(typeof(ArchEra), formEra) && Enum.IsDefined(typeof(ArchEra), lookEra), "eras must be defined");
            Contract.Requires(!kitRegion.HasValue || RegionCraft.ContainsKey(kitRegion.Value), "kit region must have its own craft");
            if (formEra == lookEra || IsGlow(material)) return material;
            string[] from = CraftOf(formEra, kitRegion);
            for (int r = 0; r < Roles.Length; r++)
            {
                if (from[r] == material) return CraftOf(lookEra, kitRegion)[r];
            }

            return material;
        }

        /// <summary>Which form <paramref name="spec"/>'s geometry is taken from: its Parts region's own, or the shared one.</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#四星球形體 (幾何的地區＝形制地區). Pre: spec and kit non-null.
        /// Post: the Parts region when it is a newer planet's own tradition (≥ LookRegionCount) and the kit holds that
        /// region's (Function, FormEra) delivery; otherwise null (shared). Side effects: may build the kit index.
        /// </remarks>
        public static ArchRegion? KitRegion(ObjectLookSpec spec, ObjectKitTable kit)
        {
            Contract.Requires(spec != null && kit != null, "spec and kit required");
            ArchRegion region = spec.Parts.Region;
            if ((int)region < ArchitectureMeshes.LookRegionCount) return null;
            return kit.Has(spec.Function, spec.FormEra, region) ? region : (ArchRegion?)null;
        }

        private static string[] CraftOf(ArchEra era, ArchRegion? region) =>
            region.HasValue ? RegionCraft[region.Value][era] : Craft[era];

        /// <summary>Whether a kit material emits light (drawn in <see cref="GlowSubmesh"/>).</summary>
        /// <remarks>Pre: material non-null. Post: pure. Side effects: none.</remarks>
        public static bool IsGlow(string material)
        {
            Contract.Requires(material != null, "material required");
            return material.StartsWith("glow", StringComparison.Ordinal);
        }

        /// <summary>Which of the region colourways <paramref name="spec"/> is drawn in.</summary>
        /// <remarks>
        /// Derived from the part variants like GearMeshes.ColourwayOf, so ObjectLooks' snapshot stays the only sampling
        /// contract. Pre: spec non-null. Post: in [0, GearMeshes.ColourwaysPerRegion). Side effects: none.
        /// </remarks>
        public static int ColourwayOf(ObjectLookSpec spec)
        {
            Contract.Requires(spec != null, "spec required");
            ulong h = 1469598103934665603ul ^ (ulong)spec.Function;
            foreach (int v in spec.PartVariants) h = (h ^ (ulong)v) * 1099511628211ul;
            h ^= math.asuint(spec.Proportion);
            h *= 1099511628211ul;
            return (int)((h >> 33) % GearMeshes.ColourwaysPerRegion);
        }

        /// <summary>Whether <paramref name="kit"/> can assemble <paramref name="spec"/>.</summary>
        /// <remarks>
        /// Pre: spec and kit non-null. Post: true ⇒ TryBuild succeeds; a Damaged spec also needs every slot's broken shape
        /// (Q-A43; contract change). Side effects: may build the kit index.
        /// </remarks>
        public static bool CanBuild(ObjectLookSpec spec, ObjectKitTable kit)
        {
            Contract.Requires(spec != null && kit != null, "spec and kit required");
            if (!kit.Has(spec.Function, spec.FormEra)) return false;
            return !spec.Damaged || kit.HasDamaged(spec.Function, spec.FormEra, KitRegion(spec, kit));
        }

        /// <summary>Assembles the object's mesh at life size in metres: +Y up, front −Z, grip or ground point at the origin.</summary>
        /// <remarks>
        /// Pre: spec and kit non-null; main thread.
        /// Post: false ⇔ the kit has no (Function, FormEra) delivery, then mesh is null. True ⇒ mesh named
        /// "Object_&lt;function&gt;" with exactly two submeshes (<see cref="BodySubmesh"/>, <see cref="GlowSubmesh"/>, the
        /// latter possibly empty); same spec and kit → identical vertices, colours and triangles; vertex alpha 1.
        /// Side effects: allocates a Mesh.
        /// </remarks>
        public static bool TryBuild(ObjectLookSpec spec, ObjectKitTable kit, out Mesh mesh)
        {
            mesh = null;
            if (!CanBuild(spec, kit)) return false;

            var pos = new List<Vector3>();
            var nrm = new List<Vector3>();
            var col = new List<Color>();
            var body = new List<int>();
            var glow = new List<int>();
            Assemble(spec, kit, pos, nrm, col, body, glow);

            mesh = new Mesh { name = "Object_" + spec.Function };
            if (pos.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetColors(col);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(body, BodySubmesh);
            mesh.SetTriangles(glow, GlowSubmesh);
            mesh.RecalculateBounds();
            return true;
        }

        /// <summary>Appends the assembled object to caller-owned buffers (same geometry and colours as TryBuild).</summary>
        /// <remarks>
        /// Pre: CanBuild(spec, kit); buffers non-null, nrm may be null; body and glow index into pos.
        /// Post: pos/col (and nrm) grow by the same count; triangle indices are offset by pos.Count at entry.
        /// Side effects: appends to the buffers.
        /// </remarks>
        internal static void Assemble(ObjectLookSpec spec, ObjectKitTable kit, List<Vector3> pos, List<Vector3> nrm,
            List<Color> col, List<int> body, List<int> glow)
        {
            Contract.Requires(CanBuild(spec, kit), "kit must hold the spec's FormEra delivery");
            var srcPos = new List<Vector3>();
            var srcNrm = new List<Vector3>();
            var srcCol = new List<Color>();
            var srcTri = new List<int>();

            // REQ: everyday-objects.md#抽樣 — Proportion is width over height, so it widens the footprint only.
            var scale = new Vector3(spec.Size * spec.Proportion, spec.Size, spec.Size * spec.Proportion);
            ObjectColours colours = ColoursFor(spec);
            ArchRegion? kitRegion = KitRegion(spec, kit);

            // REQ: everyday-objects.md#抽樣 (Q-A43) — a broken object takes every slot's broken base shape and may lose
            // its end slot (CanBuild guarantees the broken shapes were delivered).
            bool broken = spec.Damaged;
            for (int slot = 0; slot < spec.PartVariants.Count; slot++)
            {
                if (broken && slot == spec.MissingSlot) continue;
                ObjectKitPart part;
                if (broken) kit.TryGetDamaged(spec.Function, spec.FormEra, kitRegion, slot, out part);
                else kit.TryGet(spec.Function, spec.FormEra, kitRegion, slot, spec.PartVariants[slot], out part);
                part.GetVertices(srcPos);
                part.GetNormals(srcNrm);
                part.GetColors(srcCol);
                Matrix4x4 m = Matrix4x4.Scale(scale) * part.ToObject;
                Matrix4x4 n = m.inverse.transpose;
                int baseIndex = pos.Count;
                for (int i = 0; i < srcPos.Count; i++)
                {
                    pos.Add(m.MultiplyPoint3x4(srcPos[i]));
                    nrm?.Add(i < srcNrm.Count ? n.MultiplyVector(srcNrm[i]).normalized : Vector3.up);
                }

                // Vertices shared between submeshes take the colour of the last submesh that owns them; the forge
                // splits vertices per material, so in practice each vertex belongs to one submesh.
                var vertexCol = new Color[srcPos.Count];
                for (int i = 0; i < vertexCol.Length; i++) vertexCol[i] = new Color(0f, 0f, 0f, 1f);
                for (int sub = 0; sub < part.SubmeshCount; sub++)
                {
                    string material = KitMaterial(sub < part.Materials.Count ? part.Materials[sub] : "", spec.FormEra, spec.Parts.Era, kitRegion);
                    bool lit = IsGlow(material);
                    part.GetTriangles(srcTri, sub);
                    List<int> into = lit ? glow : body;
                    foreach (int t in srcTri)
                    {
                        into.Add(baseIndex + t);
                        Color mask = t < srcCol.Count ? srcCol[t] : new Color(0f, 0f, 0f, 1f);
                        vertexCol[t] = Shade(material, mask, spec, colours);
                    }
                }

                col.AddRange(vertexCol);
            }
        }

        private readonly struct ObjectColours
        {
            public readonly Color Main;
            public readonly Color Second;
            public readonly Color Accent;

            public ObjectColours(Color main, Color second, Color accent)
            {
                Main = main;
                Second = second;
                Accent = accent;
            }
        }

        // REQ: everyday-objects.md#六面向 — palette region for cloth and paint, motif region for glaze and inlays.
        private static ObjectColours ColoursFor(ObjectLookSpec spec)
        {
            int colourway = ColourwayOf(spec);
            (Color main, Color second, _) = GearMeshes.RegionColours(spec.Palette.Region, colourway);
            (_, _, Color accent) = GearMeshes.RegionColours(spec.Motif.Region, colourway);
            return new ObjectColours(main, second, accent);
        }

        private static Color Shade(string material, Color mask, ObjectLookSpec spec, in ObjectColours colours)
        {
            float damaged = spec.Damage > 0f ? math.saturate((mask.b - (1f - spec.Damage)) * 6f) : 0f;
            if (IsGlow(material))
            {
                Color glowColour = Swatch.TryGetValue(material, out Color g) ? g : Color.white;
                Color c = glowColour * math.lerp(UnlitGlow, 1f, spec.Glow) * (1f - 0.85f * damaged);
                c.a = 1f;
                return c;
            }

            Color baseColour = Tint(material, colours, spec);
            baseColour = GearMeshes.Age(baseColour, spec.Age);

            // R cavity darkens creases; G convex edges get rubbed bright with use (握把磨亮), more the older it is.
            Color shaded = baseColour * (1f - 0.5f * mask.r);
            Color polish = Color.Lerp(baseColour, Color.white, 0.45f);
            shaded = Color.Lerp(shaded, polish, mask.g * (0.15f + 0.45f * spec.Age));

            // B is the forge damage mask: the runtime threshold opens chips and rust where the mask is highest.
            if (damaged > 0f)
            {
                Color broken = Metals.Contains(material) ? Color.Lerp(shaded, Rust, 0.8f) : shaded * 0.42f;
                shaded = Color.Lerp(shaded, broken, damaged);
            }

            shaded.a = 1f;
            return shaded;
        }

        // Region colour goes where the craft is dyed, painted or glazed; raw wood, leather and ceramic only lean toward
        // it, so a Lava barrel and an Ice barrel of the same era still share their timber.
        private static Color Tint(string material, in ObjectColours colours, ObjectLookSpec spec)
        {
            Color swatch = Swatch.TryGetValue(material, out Color s) ? s : new Color(0.6f, 0.6f, 0.6f);
            Color c = material switch
            {
                "paint" => colours.Main,
                "cloth" or "tarp" => colours.Main,
                "glaze" or "enamel" => colours.Accent,
                "lacquer" => Color.Lerp(swatch, colours.Main, 0.25f),
                "ceramic" => Color.Lerp(swatch, colours.Second, 0.35f),
                "shell" => Color.Lerp(swatch, colours.Main, 0.12f),
                "leather" or "hide" or "rope" => Color.Lerp(swatch, colours.Second, 0.25f),
                "wood" or "wood_dark" or "bark" or "teak" or "bamboo" or "rattan" or "gourd" => Color.Lerp(swatch, colours.Second, 0.2f),
                "clay" => Color.Lerp(swatch, colours.Second, 0.35f),
                _ => swatch,
            };
            bool dyed = material == "paint" || material == "cloth" || material == "glaze" || material == "tarp" || material == "enamel";
            return GearMeshes.Shift(c, dyed ? spec.HueShift : spec.HueShift * 0.5f, spec.ValueShift);
        }

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
    }
}
