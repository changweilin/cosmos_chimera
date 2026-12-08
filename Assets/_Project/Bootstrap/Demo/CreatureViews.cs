using System;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>What a view factory may use to choose and size the scene representation of one creature unit.</summary>
    /// <remarks>
    /// Pre: Def != null; BodyRadiusM > 0. Post: none. Side effects: none.
    /// Def identifies species and stage, so evolving in the lobby changes the view on the next run without extra state
    /// (REQ: art-asset-pipeline.md 宙獸定稿 path is keyed by line and stage).
    /// </remarks>
    internal readonly struct CreatureViewRequest
    {
        public readonly CreatureDef Def;
        public readonly bool Ally;
        public readonly SpawnRole Role;
        public readonly float BodyRadiusM;

        /// <summary>Individual cosmetic traits (planet-world.md#自然生物): appearance only, never the hitbox.</summary>
        public readonly IndividualLook Look;

        public CreatureViewRequest(CreatureDef def, bool ally, SpawnRole role, float bodyRadiusM)
            : this(def, ally, role, bodyRadiusM, IndividualLook.Neutral)
        {
        }

        public CreatureViewRequest(CreatureDef def, bool ally, SpawnRole role, float bodyRadiusM, IndividualLook look)
        {
            Def = def;
            Ally = ally;
            Role = role;
            BodyRadiusM = bodyRadiusM;
            Look = look;
        }
    }

    /// <summary>Scene representation of one encounter unit; the run only positions, shows, greys out and disposes it.</summary>
    /// <remarks>Pre: main thread. Side effects: per member.</remarks>
    internal interface ICreatureView
    {
        /// <summary>Root transform the run places at the unit's position and facing.</summary>
        /// <remarks>Pre: not disposed. Post: non-null. Side effects: none.</remarks>
        Transform Root { get; }

        /// <summary>Marks the unit as fainted. Idempotent. Not callable after <see cref="Dispose"/>.</summary>
        /// <remarks>Pre: not disposed. Post: view reads as fainted. Side effects: mutates owned materials only.</remarks>
        void ShowFainted();

        /// <summary>Destroys the root and everything the view created. Idempotent.</summary>
        /// <remarks>
        /// Pre: main thread.
        /// Post: Root and ShowFainted are no longer callable; the root and owned materials are scheduled for destruction
        /// and are gone once Unity processes Destroy (end of frame), as with any Object.Destroy.
        /// Side effects: Destroy calls.
        /// </remarks>
        void Dispose();
    }

    /// <summary>Optional animation control interface implemented by rigged creature views (such as GLB models).</summary>
    /// <remarks>Pre: main thread; not disposed. Side effects: updates playable animation state on the creature view.</remarks>
    internal interface IAnimatedCreatureView
    {
        /// <summary>Updates locomotion/guard/fainted blend weights from current movement speed and combat state.</summary>
        /// <remarks>Pre: dt &gt;= 0. Post: target clip weights updated. Side effects: mutates PlayableGraph weights/timers.</remarks>
        void SyncMotion(float speedMps, bool isBlocking, bool isFainted, float dt);

        /// <summary>Triggers a one-shot attack or cast animation clip.</summary>
        /// <remarks>Pre: none. Post: one-shot clip begins from t=0 when available and not fainted. Side effects: updates PlayableGraph state.</remarks>
        void TriggerAttack(bool isRangedOrCast);

        /// <summary>Triggers a one-shot dodge roll animation clip.</summary>
        /// <remarks>Pre: none. Post: roll clip begins from t=0 when available and not fainted. Side effects: updates PlayableGraph state.</remarks>
        void TriggerRoll();

        /// <summary>Switches the animation graph between game time and unscaled time (for UI paperdoll previews).</summary>
        /// <remarks>Pre: none. Post: time update mode matches <paramref name="unscaled"/>. Side effects: updates PlayableGraph time mode.</remarks>
        void SetUnscaledTime(bool unscaled);
    }

    /// <summary>
    /// Builds creature views. The model-replacement seam required by art-asset-pipeline.md#佔位模型: real models land by
    /// adding a factory, not by editing <see cref="RunSession"/>.
    /// </summary>
    /// <remarks>Pre: main thread. Side effects: per member.</remarks>
    internal interface ICreatureViewFactory
    {
        /// <summary>Creates a view for <paramref name="request"/>; the caller owns it, sets its active state and disposes it.</summary>
        /// <remarks>
        /// Pre: request satisfies <see cref="CreatureViewRequest"/> preconditions.
        /// Post: result != null; any Collider on result.Root is scheduled for destruction and gone by the next frame (views must
        /// not take part in physics; combat geometry is rule-side).
        /// Side effects: instantiates scene objects and materials.
        /// </remarks>
        ICreatureView Create(in CreatureViewRequest request);
    }

    /// <summary>D0 placeholder: toon-shaded primitive in the main element's colour, sized by body class and spawn role.</summary>
    /// <remarks>
    /// Pre: none at construction; toonShader may be null (falls back to the primitive's default material, as before the seam).
    /// Side effects: per member.
    /// </remarks>
    internal sealed class PlaceholderCreatureViewFactory : ICreatureViewFactory
    {
        // Indexed by (int)Element.
        private static readonly Color[] ElementColors =
        {
            new Color(0.75f, 0.75f, 0.8f), new Color(0.3f, 0.7f, 0.25f), new Color(0.2f, 0.5f, 0.95f),
            new Color(0.95f, 0.35f, 0.15f), new Color(0.6f, 0.45f, 0.25f), new Color(0.6f, 0.9f, 1f),
            new Color(0.6f, 0.95f, 0.7f), new Color(0.95f, 0.85f, 0.2f), new Color(1f, 0.97f, 0.75f),
            new Color(0.35f, 0.25f, 0.5f),
        };

        private readonly Shader _toonShader;

        /// <summary>Creates a factory that shades placeholders with <paramref name="toonShader"/> when given.</summary>
        /// <remarks>Pre: none. Post: ready to create views. Side effects: none.</remarks>
        public PlaceholderCreatureViewFactory(Shader toonShader)
        {
            _toonShader = toonShader;
        }

        /// <summary>Diameter in metres of the placeholder for <paramref name="request"/>.</summary>
        /// <remarks>Pre: BodyRadiusM > 0; Look constructed. Post: result > 0. Side effects: none (pure).</remarks>
        public static float Scale(in CreatureViewRequest request)
        {
            Contract.Requires(request.BodyRadiusM > 0f, "body radius must be positive");
            Contract.Requires(request.Look.SizePermille > 0, "look must be constructed");
            // Boss (x1.5) and Elite (x1.25) BodyRadiusM already carry rule-layer scaling (Encounter.AddBoss / AddElite),
            // so the visual scale matches each unit's hitbox without stacking another multiplier on top.
            // REQ: planet-world.md#自然生物 — individual ±8 % size is presentation only; combat keeps the class radius.
            return request.BodyRadiusM * 2f * request.Look.SizePermille / 1000f;
        }

        /// <summary>Body colour of the placeholder for <paramref name="request"/>: element colour shaded by the individual's coat.</summary>
        /// <remarks>Pre: Def != null. Post: a colour within MaxShadePermille of the element colour. Side effects: none (pure).</remarks>
        public static Color CoatColor(in CreatureViewRequest request)
        {
            Color baseColor = ColorOf(request.Def);
            int shade = request.Look.ShadePermille;
            return shade == 0 ? baseColor : Color.Lerp(baseColor, shade > 0 ? Color.white : Color.black, Mathf.Abs(shade) / 1000f);
        }

        /// <summary>Base colour of the placeholder for <paramref name="def"/> (its main element).</summary>
        /// <remarks>Pre: def != null. Post: one of the ten element colours. Side effects: none (pure).</remarks>
        public static Color ColorOf(CreatureDef def)
        {
            Contract.Requires(def != null, "def required");
            return ColorOf(RunPlanner.MainElement(def));
        }

        /// <summary>The placeholder colour of <paramref name="element"/>, shared by creatures and ground materials.</summary>
        /// <remarks>Pre: element is a defined value. Post: one of the ten element colours. Side effects: none (pure).</remarks>
        public static Color ColorOf(Element element)
        {
            Contract.Requires((int)element >= 0 && (int)element < ElementColors.Length, "element must be defined");
            return ElementColors[(int)element];
        }

        /// <inheritdoc/>
        public ICreatureView Create(in CreatureViewRequest request)
        {
            Contract.Requires(request.Def != null, "def required");
            // Before CreatePrimitive: a Pre violation must not leave an ownerless scene object behind (SOL V-02).
            float scale = Scale(request);
            GameObject go = GameObject.CreatePrimitive(request.Ally ? PrimitiveType.Capsule : PrimitiveType.Sphere);
            CreatureGearAttachments.DestroyObject(go.GetComponent<Collider>());
            go.name = (request.Ally ? "Ally " : "Wild ") + request.Def.Id;
            go.transform.localScale = new Vector3(scale, scale, scale);
            var renderer = go.GetComponent<Renderer>();
            Color color = CoatColor(request);
            Material material;
            if (_toonShader != null)
            {
                // Outline width is in world metres (the hull extrudes along the normalized world normal).
                material = PlanetLook.CreatureMaterial(_toonShader, color, 0.03f);
                renderer.sharedMaterial = material;
            }
            else
            {
                material = renderer.material;
                material.color = color;
            }

            // REQ: planet-world.md#自然生物 — scar/chip marks as raised strokes read through the toon outline; they share
            // the one per-view material so PlaceholderView keeps owning (and greying) a single material.
            if ((request.Look.Marks & InjuryMarks.Scar) != 0)
            {
                AddMark(go.transform, "Scar", material, new Vector3(0.18f, 0.12f, 0.47f), Quaternion.Euler(0f, 0f, 35f),
                    new Vector3(0.05f, 0.4f, 0.05f));
            }

            if ((request.Look.Marks & InjuryMarks.ChippedHorn) != 0)
            {
                AddMark(go.transform, "Chip", material, new Vector3(-0.2f, 0.45f, 0.1f), Quaternion.Euler(20f, 0f, -30f),
                    new Vector3(0.12f, 0.12f, 0.12f));
            }

            return new PlaceholderView(go, renderer, material, _toonShader != null);
        }

        private static void AddMark(Transform parent, string name, Material bodyMaterial, Vector3 localPos, Quaternion localRot,
            Vector3 localScale)
        {
            GameObject mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
            CreatureGearAttachments.DestroyObject(mark.GetComponent<Collider>());
            mark.name = name;
            mark.transform.SetParent(parent, false);
            mark.transform.localPosition = localPos;
            mark.transform.localRotation = localRot;
            mark.transform.localScale = localScale;
            mark.GetComponent<Renderer>().sharedMaterial = bodyMaterial;
        }

        private sealed class PlaceholderView : ICreatureView
        {
            private GameObject _root;
            private readonly Material _material;
            private readonly bool _toon;
            private bool _fainted;

            public PlaceholderView(GameObject root, Renderer renderer, Material material, bool toon)
            {
                _root = root;
                _material = material;
                _toon = toon;
            }

            public Transform Root
            {
                get
                {
                    if (_root == null)
                    {
                        throw new ObjectDisposedException(nameof(PlaceholderView));
                    }

                    return _root.transform;
                }
            }

            public void ShowFainted()
            {
                if (_fainted)
                {
                    return;
                }

                _fainted = true;
                if (_toon)
                {
                    _material.SetColor("_BaseColor", Color.gray);
                }
                else
                {
                    _material.color = Color.gray;
                }
            }

            public void Dispose()
            {
                if (_root != null)
                {
                    CreatureGearAttachments.DestroyObject(_root);
                    _root = null;
                }

                // The material is per-view (never shared), so the view owns it; destroying the GameObject does not.
                if (_material != null)
                {
                    CreatureGearAttachments.DestroyObject(_material);
                }
            }
        }
    }
}
