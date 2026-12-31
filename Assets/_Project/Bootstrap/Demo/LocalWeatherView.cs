using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;


namespace Cosmimera.Bootstrap.Demo
{
    internal sealed class LocalWeatherView
    {
        private enum SizeProfile
        {
            Streak,
            Sparkle,
            Puff,
            Debris
        }


        private readonly Material _material;
        private readonly Transform _root, _ground;
        private readonly ParticleSystem _rain, _snow, _dust, _ash, _embers;
        private readonly ParticleSystem _radDust, _sporeHaze, _saltSpray, _crystalDust, _diamondDust, _diamondPillar, _miasma, _ionStorm;
        private readonly ParticleSystem _leaves, _twigs, _wreckage;
        private readonly ParticleSystem _ambientLeaves, _ambientPetals, _rainSplashes, _canopyDrips, _snowShake;
        private readonly ParticleSystem _stepLeaves, _treeBurst;
        private readonly Mesh _quad, _leaf, _petal, _twigMesh, _plankMesh, _shingleMesh;
        private readonly Material _debrisMaterial;
        private bool _sheltered;
        private readonly ParticleSystem.MinMaxGradient _rainClearGradient;
        private readonly ParticleSystem.MinMaxGradient _rainMudGradient;
        private readonly ParticleSystem.MinMaxGradient _leafSummerGrad;
        private readonly ParticleSystem.MinMaxGradient _leafAutumnGrad;
        private readonly ParticleSystem.MinMaxGradient _leafSpringGrad;
        private readonly ParticleSystem.MinMaxGradient _burntGrad;
        private Season? _lastLeafSeason;
        private Color _lastPetalA = Color.clear;
        private Color _lastPetalB = Color.clear;
        private readonly AnimationCurve _streakSizeCurve;
        private readonly AnimationCurve _sparkleSizeCurve;
        private readonly AnimationCurve _puffSizeCurve;
        private readonly AnimationCurve _debrisSizeCurve;
        private bool _rainStateInitialized;
        private bool _wasMudRain;

        /// <summary>Presentation-only multiplier [0, 1] for ambient leaves, petals, splashes, drips, and snow-shake (V34).</summary>
        internal float AmbientParticleScale { get; set; } = 1f;

        private void ClearAllLayers()
        {
            ClearLayer(_rain);
            ClearLayer(_snow);
            ClearLayer(_dust);
            ClearLayer(_ash);
            ClearLayer(_embers);
            ClearLayer(_radDust);
            ClearLayer(_sporeHaze);
            ClearLayer(_saltSpray);
            ClearLayer(_crystalDust);
            ClearLayer(_diamondDust);
            ClearLayer(_diamondPillar);
            ClearLayer(_miasma);
            ClearLayer(_ionStorm);
            ClearLayer(_leaves);
            ClearLayer(_twigs);
            ClearLayer(_wreckage);
            ClearLayer(_ambientLeaves);
            ClearLayer(_ambientPetals);
            ClearLayer(_rainSplashes);
            ClearLayer(_canopyDrips);
            ClearLayer(_snowShake);
            ClearLayer(_stepLeaves);
            ClearLayer(_treeBurst);
        }

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        internal int ActiveParticleCountForTests()
        {
            int count = 0;
            ParticleSystem[] all =
            {
                _rain, _snow, _dust, _ash, _embers,
                _radDust, _sporeHaze, _saltSpray, _crystalDust, _diamondDust, _diamondPillar, _miasma, _ionStorm,
                _leaves, _twigs, _wreckage,
                _ambientLeaves, _ambientPetals, _rainSplashes, _canopyDrips, _snowShake,
                _stepLeaves, _treeBurst,
            };
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null) count += all[i].particleCount;
            }
            return count;
        }

        internal bool AnyEmittingForTests()
        {
            ParticleSystem[] all =
            {
                _rain, _snow, _dust, _ash, _embers,
                _radDust, _sporeHaze, _saltSpray, _crystalDust, _diamondDust, _diamondPillar, _miasma, _ionStorm,
                _leaves, _twigs, _wreckage,
                _ambientLeaves, _ambientPetals, _rainSplashes, _canopyDrips, _snowShake,
                _stepLeaves, _treeBurst,
            };
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].isEmitting) return true;
            }
            return false;
        }
#endif


        internal LocalWeatherView(Transform parent)
        {
            Shader shader = Resources.Load<Shader>("WeatherMote")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Sprites/Default");
            _material = shader != null ? new Material(shader) : new Material(Shader.Find("Standard"));
            _root = new GameObject("Local weather").transform;
            _root.SetParent(parent, false);
            _ground = new GameObject("Vegetation ground").transform;
            _ground.SetParent(_root, false);


            // PA-23: Pre-baked sculpted Clash Royale size curves shared across emitters (zero runtime GC).
            _streakSizeCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.52f),
                new Keyframe(0.12f, 1.00f),
                new Keyframe(0.84f, 0.92f),
                new Keyframe(1.00f, 0.22f));
            _sparkleSizeCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.25f),
                new Keyframe(0.16f, 1.06f),
                new Keyframe(0.50f, 0.78f),
                new Keyframe(0.78f, 1.10f),
                new Keyframe(1.00f, 0.00f));
            _puffSizeCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.34f),
                new Keyframe(0.16f, 1.08f),
                new Keyframe(0.68f, 0.88f),
                new Keyframe(1.00f, 0.14f));
            _debrisSizeCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.40f),
                new Keyframe(0.10f, 1.00f),
                new Keyframe(0.85f, 0.95f),
                new Keyframe(1.00f, 0.18f));


            // PA-23: Cached two-tone cel rain gradients (prevents per-frame color overwrite & GC in Apply).
            _rainClearGradient = new ParticleSystem.MinMaxGradient(
                new Color(0.68f, 0.88f, 1.00f, 0.68f),
                new Color(0.96f, 0.99f, 1.00f, 0.78f));
            _rainMudGradient = new ParticleSystem.MinMaxGradient(
                new Color(0.54f, 0.46f, 0.38f, 0.68f),
                new Color(0.72f, 0.64f, 0.52f, 0.74f));


            // PA-06-04 + PA-23: High-readability Clash Royale cel palettes, crisp diagonal rain, warm-white/ice-blue snow, & cool-shadow ramps.
            _rain = Layer("Rain", new Color(0.74f, 0.90f, 1.00f, 0.72f), 0.036f, 14.5f, 1.05f, true,
                new Color(1.00f, 1.00f, 1.00f), new Color(0.66f, 0.88f, 1.00f), new Color(0.34f, 0.62f, 0.96f),
                SizeProfile.Streak);
            var rainMain = _rain.main;
            rainMain.startColor = _rainClearGradient;


            _snow = Layer("Snow", new Color(0.82f, 0.94f, 1.00f, 0.94f), 0.095f, 2.5f, 4f, false,
                new Color(1.00f, 0.99f, 0.94f), new Color(0.92f, 0.98f, 1.00f), new Color(0.58f, 0.82f, 1.00f),
                SizeProfile.Sparkle, tumbleSpeed: 1.8f);
            var profile = new MaterialPropertyBlock();
            profile.SetFloat("_Precipitation", 1f);
            _rain.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(profile);
            profile.SetFloat("_Precipitation", 2f);
            _snow.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(profile);
            var snowMain = _snow.main;
            snowMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.00f, 0.99f, 0.94f, 0.96f),
                new Color(0.74f, 0.93f, 1.00f, 0.92f));


            _dust = Layer("Windblown dust", new Color(0.88f, 0.71f, 0.44f, 0.48f), 0.105f, 5.2f, 3f, false,
                new Color(1.00f, 0.95f, 0.80f), new Color(0.92f, 0.76f, 0.52f), new Color(0.56f, 0.54f, 0.62f),
                SizeProfile.Puff);
            // Set rotates the box's X axis nearly vertical. Concentrate the existing grains near the crest.
            var dustShape = _dust.shape;
            dustShape.scale = new Vector3(4.5f, 16f, 2f);
            var dustRenderer = _dust.GetComponent<ParticleSystemRenderer>();
            dustRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            dustRenderer.lengthScale = 1.15f;
            dustRenderer.velocityScale = 0.042f;
            dustRenderer.maxParticleSize = 0.035f;


            _ash = Layer("Volcanic ash", new Color(0.48f, 0.46f, 0.48f, 0.88f), 0.075f, 1.8f, 4.8f, false,
                new Color(1.00f, 0.88f, 0.74f), new Color(0.64f, 0.62f, 0.66f), new Color(0.38f, 0.44f, 0.58f),
                SizeProfile.Puff, tumbleSpeed: 2.2f);


            _embers = Layer("Rising embers", new Color(1.00f, 0.52f, 0.10f, 0.98f), 0.060f, 1.75f, 2.7f, false,
                new Color(1.00f, 0.97f, 0.66f), new Color(1.00f, 0.50f, 0.10f), new Color(0.56f, 0.14f, 0.24f),
                SizeProfile.Sparkle, tumbleSpeed: 2.6f);


            // Exotic weather particle layers (REQ: docs/design/elemental-interactions.md#2).
            _radDust = Layer("RadDust", new Color(0.86f, 0.88f, 0.22f, 0.78f), 0.085f, 2.4f, 4.2f, false,
                new Color(1.00f, 1.00f, 0.76f), new Color(0.84f, 0.92f, 0.28f), new Color(0.44f, 0.62f, 0.36f),
                SizeProfile.Sparkle, tumbleSpeed: 1.6f);
            _sporeHaze = Layer("SporeHaze", new Color(0.70f, 0.44f, 0.94f, 0.70f), 0.115f, 1.6f, 4.5f, false,
                new Color(1.00f, 0.88f, 1.00f), new Color(0.76f, 0.52f, 0.96f), new Color(0.42f, 0.38f, 0.76f),
                SizeProfile.Puff, tumbleSpeed: 1.2f);
            _saltSpray = Layer("SaltSpray", new Color(0.82f, 0.97f, 1.00f, 0.70f), 0.082f, 6.2f, 1.6f, false,
                new Color(1.00f, 0.99f, 0.94f), new Color(0.74f, 0.96f, 1.00f), new Color(0.38f, 0.68f, 0.94f),
                SizeProfile.Puff, tumbleSpeed: 1.8f);
            _crystalDust = Layer("CrystalDust", new Color(0.78f, 0.96f, 1.00f, 0.84f), 0.084f, 2.2f, 3.4f, false,
                new Color(1.00f, 0.79f, 0.54f), new Color(0.73f, 1.00f, 1.00f), new Color(0.69f, 0.52f, 1.00f),
                SizeProfile.Sparkle, tumbleSpeed: 2.0f);
            _crystalDust.GetComponent<ParticleSystemRenderer>().maxParticleSize = 0.012f;
            _diamondDust = Layer("DiamondDust", new Color(0.80f, 0.97f, 1.00f, 0.95f), 0.088f, 1.4f, 4.0f, false,
                new Color(1.00f, 1.00f, 0.96f), new Color(0.78f, 0.96f, 1.00f), new Color(0.46f, 0.76f, 0.98f),
                SizeProfile.Sparkle, tumbleSpeed: 2.2f);
            _diamondPillar = Layer("DiamondLightPillars", new Color(0.92f, 0.99f, 1.00f, 0.64f), 0.18f, 3.0f, 2.6f, true,
                new Color(1.00f, 1.00f, 0.94f), new Color(0.80f, 0.96f, 1.00f), new Color(0.48f, 0.76f, 0.98f),
                SizeProfile.Streak);
            _miasma = Layer("Miasma", new Color(0.42f, 0.18f, 0.56f, 0.68f), 0.34f, 0.9f, 5.2f, false,
                new Color(0.98f, 0.78f, 1.00f), new Color(0.56f, 0.28f, 0.72f), new Color(0.28f, 0.24f, 0.56f),
                SizeProfile.Puff, tumbleSpeed: 0.8f);
            _ionStorm = Layer("IonStorm", new Color(0.36f, 0.92f, 1.00f, 0.95f), 0.092f, 7.8f, 1.05f, true,
                new Color(1.00f, 1.00f, 0.94f), new Color(0.46f, 0.92f, 1.00f), new Color(0.32f, 0.56f, 0.98f),
                SizeProfile.Streak);


            _quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            _leaf = FoldedBlade(false);
            _petal = FoldedBlade(true);
            _twigMesh = VortexView.BuildTwigBranchMesh();
            _plankMesh = VortexView.BuildWoodPlankMesh();
            _shingleMesh = VortexView.BuildRoofShingleMesh();
            Shader debrisShader = Resources.Load<Shader>("DebrisMote") ?? shader;
            _debrisMaterial = new Material(debrisShader) { enableInstancing = true };
            if (_debrisMaterial.HasProperty("_BaseColor")) _debrisMaterial.SetColor("_BaseColor", Color.white);
            if (_debrisMaterial.HasProperty("_Emissive")) _debrisMaterial.SetFloat("_Emissive", 0.08f);
            // REQ: weather.md#風向 暴風碎片 — leaves, snapped twigs and, near settlements, bits of broken buildings.
            // PA-23: Sunlit emerald & warm autumn-gold leaves with cool blue-violet shadow contrast.
            _leaves = Debris("Storm leaves", new Vector3(0.24f, 0.14f, 1f), 0.34f,
                new Color(0.42f, 0.78f, 0.24f), new Color(0.98f, 0.74f, 0.22f),
                new Color(1.00f, 0.97f, 0.84f), new Color(0.50f, 0.60f, 0.80f));
            _leaves.GetComponent<ParticleSystemRenderer>().mesh = _leaf;
            _twigs = Debris("Storm twigs", new Vector3(0.48f, 0.26f, 1f), 0.30f,
                Color.white, Color.white, Color.white, Color.white);
            var twigColor = _twigs.colorOverLifetime;
            twigColor.enabled = false;
            var twigRen = _twigs.GetComponent<ParticleSystemRenderer>();
            twigRen.sharedMaterial = _debrisMaterial;
            twigRen.mesh = _twigMesh;
            _wreckage = Debris("Storm wreckage", new Vector3(0.52f, 0.36f, 1f), 0.32f,
                Color.white, Color.white, Color.white, Color.white);
            var wreckColor = _wreckage.colorOverLifetime;
            wreckColor.enabled = false;
            var wreckRen = _wreckage.GetComponent<ParticleSystemRenderer>();
            wreckRen.sharedMaterial = _debrisMaterial;
            wreckRen.SetMeshes(new[] { _plankMesh, _shingleMesh });

            // V22: Calm ambient falling leaves & drifting flower petals (strictly gated outdoors above ground/water).
            _leafSpringGrad = new ParticleSystem.MinMaxGradient(new Color(0.56f, 0.84f, 0.30f), new Color(0.88f, 0.92f, 0.48f));
            _leafSummerGrad = new ParticleSystem.MinMaxGradient(new Color(0.36f, 0.70f, 0.24f), new Color(0.62f, 0.84f, 0.34f));
            _leafAutumnGrad = new ParticleSystem.MinMaxGradient(new Color(0.88f, 0.38f, 0.14f), new Color(0.98f, 0.74f, 0.22f));
            _burntGrad = new ParticleSystem.MinMaxGradient(new Color(0.18f, 0.14f, 0.12f), new Color(0.98f, 0.44f, 0.12f));

            _ambientLeaves = AmbientFloat("Ambient leaves", new Vector3(0.16f, 0.085f, 1f), 48, 4.6f, 1.4f, _leafSummerGrad);
            _ambientPetals = AmbientFloat("Ambient petals", new Vector3(0.11f, 0.085f, 1f), 40, 3.8f, 0.32f,
                new ParticleSystem.MinMaxGradient(new Color(0.98f, 0.76f, 0.86f), new Color(1.00f, 0.96f, 0.84f)));

            _ambientPetals.GetComponent<ParticleSystemRenderer>().mesh = _petal;
            SetLandingPlane(_ambientLeaves);
            SetLandingPlane(_ambientPetals);

            // V24: Rain splashes on ground, post-rain canopy drips, and wind/gust snow shake puffs.
            _rainSplashes = Layer("Rain splashes", new Color(0.82f, 0.94f, 1.00f, 0.72f), 0.11f, 1.1f, 0.28f, false,
                new Color(1f, 1f, 1f), new Color(0.76f, 0.92f, 1f), new Color(0.54f, 0.76f, 0.98f), SizeProfile.Sparkle);
            {
                var main = _rainSplashes.main;
                main.maxParticles = 70;
                var shape = _rainSplashes.shape;
                shape.scale = new Vector3(14f, 14f, 0.15f);
            }

            _canopyDrips = Layer("Canopy drips", new Color(0.78f, 0.92f, 1.00f, 0.80f), 0.055f, 4.8f, 0.95f, true,
                new Color(1f, 1f, 1f), new Color(0.74f, 0.90f, 1f), new Color(0.46f, 0.72f, 0.98f), SizeProfile.Streak);
            {
                var main = _canopyDrips.main;
                main.maxParticles = 45;
                var shape = _canopyDrips.shape;
                shape.scale = new Vector3(12f, 12f, 0.6f);
            }

            _snowShake = Layer("Canopy snow shake", new Color(0.94f, 0.98f, 1.00f, 0.86f), 0.22f, 2.1f, 1.8f, false,
                new Color(1f, 1f, 1f), new Color(0.88f, 0.95f, 1f), new Color(0.62f, 0.82f, 0.98f), SizeProfile.Puff, tumbleSpeed: 1.5f);
            {
                var main = _snowShake.main;
                main.maxParticles = 48;
                var shape = _snowShake.shape;
                shape.scale = new Vector3(12f, 12f, 0.8f);
            }

            // V23 & V26: One-shot pooled burst layers for footsteps on forest litter and felling/burn/wind tree bursts.
            _stepLeaves = BurstEmitter("Footstep leaves", new Vector3(0.12f, 0.07f, 1f), 24, 1.1f, 1.8f, _leafAutumnGrad);
            _treeBurst = BurstEmitter("Tree debris burst", new Vector3(0.18f, 0.095f, 1f), 48, 2.1f, 4.2f, _leafSummerGrad);
        }

        // WeatherMote fades radial UVs. Keep the folded silhouette inside the opaque core.
        private static Mesh FoldedBlade(bool petal)
        {
            float shoulder = petal ? 0.26f : 0.08f;
            var mesh = new Mesh
            {
                name = petal ? "Cupped petal" : "Folded leaf",
                vertices = new[]
                {
                    new Vector3(-0.5f, 0f, 0f), new Vector3(-0.22f, 0.31f, 0f),
                    new Vector3(shoulder, 0.5f, 0.09f), new Vector3(0.5f, 0f, petal ? 0.18f : 0.02f),
                    new Vector3(shoulder, -0.46f, 0.08f), new Vector3(-0.22f, -0.28f, 0f),
                    new Vector3(0f, 0f, petal ? -0.09f : 0.16f)
                },
                uv = new[]
                {
                    new Vector2(0.18f, 0.5f), new Vector2(0.36f, 0.74f), new Vector2(0.6f, 0.76f),
                    new Vector2(0.74f, 0.5f), new Vector2(0.6f, 0.2f), new Vector2(0.36f, 0.22f),
                    new Vector2(0.5f, 0.5f)
                },
                triangles = new[] { 6, 0, 1, 6, 1, 2, 6, 2, 3, 6, 3, 4, 6, 4, 5, 6, 5, 0 }
            };
            // Standalone particle renderers read these vertices when building their batches.
            mesh.UploadMeshData(false);
            return mesh;
        }

        private void SetLandingPlane(ParticleSystem ps)
        {
            // Local Y follows the planet normal. No per-particle physics queries.
            var collision = ps.collision;
            collision.type = ParticleSystemCollisionType.Planes;
            collision.AddPlane(_ground);
            collision.bounce = 0.04f;
            collision.dampen = 0.85f;
            collision.lifetimeLoss = 0.65f;
            collision.radiusScale = 0.2f;
            collision.enabled = true;
        }

        private ParticleSystem AmbientFloat(string name, Vector3 size, int maxParticles, float life, float speed,
            ParticleSystem.MinMaxGradient colors)
        {
            ParticleSystem ps = Layer(name, Color.white, 1f, speed, life, false, Color.white, Color.white, Color.white, SizeProfile.Debris);
            var main = ps.main;
            main.maxParticles = maxParticles;
            main.startColor = colors;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(size.x * 0.7f, size.x);
            main.startSizeY = new ParticleSystem.MinMaxCurve(size.y * 0.7f, size.y);
            main.startSizeZ = size.y;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-3.5f, 3.5f);
            spin.y = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);
            spin.z = new ParticleSystem.MinMaxCurve(-4.2f, 4.2f);
            var turbulence = ps.noise;
            turbulence.enabled = true;
            turbulence.strength = 0.85f;
            turbulence.frequency = 0.55f;
            var shape = ps.shape;
            shape.scale = new Vector3(13f, 13f, 1.2f);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = _leaf;
            renderer.alignment = ParticleSystemRenderSpace.Local;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        private ParticleSystem BurstEmitter(string name, Vector3 size, int maxParticles, float life, float speed,
            ParticleSystem.MinMaxGradient colors)
        {
            ParticleSystem ps = AmbientFloat(name, size, maxParticles, life, speed, colors);
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.scale = Vector3.one;
            shape.radius = 0.45f;
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 2.2f;
            return ps;
        }

        private ParticleSystem.MinMaxGradient LeafGradientFor(Season season) => season switch
        {
            Season.Spring => _leafSpringGrad,
            Season.Autumn or Season.Winter => _leafAutumnGrad,
            _ => _leafSummerGrad,
        };

        /// <summary>Kicks up a tiny burst of dry forest leaves under footsteps (V23).</summary>
        internal void EmitStepLeaves(Vector3 feet, float3 up, float3 moveDir, Season season)
        {
            if (_sheltered || _stepLeaves == null) return;
            var main = _stepLeaves.main;
            main.startColor = LeafGradientFor(season);
            float3 fwd = math.normalizesafe(moveDir - up * math.dot(moveDir, up), PlanetFrame.FromUp(up).North);
            _stepLeaves.transform.SetPositionAndRotation(feet + (Vector3)(up * 0.08f),
                Quaternion.LookRotation((Vector3)math.normalize(up * 0.85f - fwd * 0.55f), (Vector3)up));
            _stepLeaves.Emit(4);
        }

        /// <summary>Releases a burst of canopy leaves/embers/twigs on felling, burn-down, or wind-snap (V26).</summary>
        internal void EmitTreeBurst(Vector3 pos, float3 up, bool burnt, Season season)
        {
            if (_sheltered || _treeBurst == null) return;
            var main = _treeBurst.main;
            main.startColor = burnt ? _burntGrad : LeafGradientFor(season);
            _treeBurst.transform.SetPositionAndRotation(pos + (Vector3)(up * 2.0f), Quaternion.LookRotation(up, PlanetFrame.FromUp(up).North));
            _treeBurst.Emit(burnt ? 18 : 14);
        }


        private ParticleSystem Debris(string name, Vector3 size, float sizeJitter, Color a, Color b,
            Color headTint, Color shadowTint)
        {
            ParticleSystem ps = Layer(name, a, 1f, 10f, 3.2f, false, headTint, Color.white, shadowTint, SizeProfile.Debris);
            var main = ps.main;
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(size.x * (1f - sizeJitter), size.x);
            main.startSizeY = new ParticleSystem.MinMaxCurve(size.y * (1f - sizeJitter), size.y);
            main.startSizeZ = size.y;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.maxParticles = 160;
            // Tumbling: flat pieces spin on every axis, which is what makes a gust of leaves read as leaves.
            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-9f, 9f);
            spin.y = new ParticleSystem.MinMaxCurve(-7f, 7f);
            spin.z = new ParticleSystem.MinMaxCurve(-11f, 11f);
            var turbulence = ps.noise;
            turbulence.strength = 2.2f;
            turbulence.frequency = 0.6f;
            var shape = ps.shape;
            shape.scale = new Vector3(26f, 3f, 2f); // wide across the wind, thin along it
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = _quad;
            renderer.alignment = ParticleSystemRenderSpace.Local;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }


        internal void Dispose()
        {
            if (_root != null) Object.Destroy(_root.gameObject);
            if (_material != null) Object.Destroy(_material);
            if (_debrisMaterial != null) Object.Destroy(_debrisMaterial);
            Object.Destroy(_leaf);
            Object.Destroy(_petal);
            Object.Destroy(_twigMesh);
            Object.Destroy(_plankMesh);
            Object.Destroy(_shingleMesh);
        }


        private ParticleSystem Layer(string name, Color color, float size, float speed, float life, bool streak = false,
            Color? headTint = null, Color? midTint = null, Color? tailTint = null,
            SizeProfile sizeProfile = SizeProfile.Puff, float tumbleSpeed = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            // World-space emitters start at the planet center. Automatic culling can freeze
            // their initial bounds there before the first drop spawns at the surface.
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.72f, life);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.55f, size);
            Color hi = new Color(
                math.saturate(color.r * 1.10f + 0.05f),
                math.saturate(color.g * 1.10f + 0.05f),
                math.saturate(color.b * 1.10f + 0.06f),
                color.a);
            main.startColor = new ParticleSystem.MinMaxGradient(color, hi);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.8f, speed);
            main.maxParticles = streak ? 720 : 280;
            if (!streak && tumbleSpeed > 0f)
            {
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
                var spin = ps.rotationOverLifetime;
                spin.enabled = true;
                spin.z = new ParticleSystem.MinMaxCurve(-tumbleSpeed, tumbleSpeed);
            }


            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, SelectSizeCurve(sizeProfile));


            Color head = headTint ?? Color.white;
            Color tail = tailTint ?? Color.white;
            Color mid = midTint ?? Color.Lerp(head, tail, 0.45f);
            var opacity = new Gradient();
            opacity.SetKeys(
                new[]
                {
                    new GradientColorKey(head, 0.00f),
                    new GradientColorKey(mid, 0.48f),
                    new GradientColorKey(tail, 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.00f, 0.00f),
                    new GradientAlphaKey(1.00f, 0.10f),
                    new GradientAlphaKey(0.86f, 0.74f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            fade.color = opacity;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(16f, 16f, 2f);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (streak)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.029f;
                renderer.lengthScale = 1.25f;
            }
            else
            {
                var turbulence = ps.noise;
                turbulence.enabled = true;
                turbulence.strength = 0.5f;
                turbulence.frequency = 0.35f;
            }
            return ps;
        }


        private AnimationCurve SelectSizeCurve(SizeProfile profile)
        {
            switch (profile)
            {
                case SizeProfile.Streak: return _streakSizeCurve;
                case SizeProfile.Sparkle: return _sparkleSizeCurve;
                case SizeProfile.Debris: return _debrisSizeCurve;
                default: return _puffSizeCurve;
            }
        }


        /// <summary>Points every layer at the local weather and wind.</summary>
        /// <remarks>
        /// Pre: windTangent unit and tangent to frame.Up; gust in [0, 1].
        /// Post: emitters sit around position with local +x downwind; rates follow the effective strengths.
        /// Side effects: particle system transforms and emission.
        /// </remarks>
        internal void Apply(Vector3 position, PlanetFrame frame, in WeatherState weather, bool volcanic, float3 windTangent,
            float gust, bool foliage, bool settlement)
        {
            Apply(position, frame, weather, volcanic, windTangent, gust, foliage, settlement,
                indoor: false, underwater: false, canopyShare: 0f, meadowShare: 0f, waterDeposit: 0f, snowDeposit: 0f,
                season: Season.Summer, bloomPalette: null);
        }

        internal void Apply(Vector3 position, PlanetFrame frame, in WeatherState weather, bool volcanic, float3 windTangent,
            float gust, bool foliage, bool settlement, bool indoor, bool underwater, float canopyShare, float meadowShare,
            float waterDeposit, float snowDeposit, Season season, Color[] bloomPalette, float groundOffset = 0f,
            Vector4? blended = null)
        {
            // LookRotation's local +x is up × forward; forward = wind × up makes +x the downwind direction.
            _root.SetPositionAndRotation(position, Quaternion.LookRotation(math.cross(windTangent, frame.Up), frame.Up));
            // V35: Clear every weather and burst particle system immediately when indoors or underwater.
            _ground.localPosition = new Vector3(0f, groundOffset, 0f);
            _sheltered = indoor || underwater;
            if (_sheltered)
            {
                ClearAllLayers();
                return;
            }
            // REQ: weather.md#生效 — particle density follows effective strength, not a single dominant label.
            float rain = weather.RainPermille / 1000f, snow = weather.SnowPermille / 1000f, sand = weather.SandPermille / 1000f;
            float thunder = weather.ThunderPermille / 1000f, wind = weather.WindPermille / 1000f, ash = weather.AshPermille / 1000f;
            if (blended is Vector4 front) (rain, snow, sand, wind) = (front.x, front.y, front.z, front.w);
            bool mudRain = rain > 0.15f && weather.AshPermille > 150;
            if (!_rainStateInitialized || mudRain != _wasMudRain)
            {
                var rainMain = _rain.main;
                rainMain.startColor = mudRain ? _rainMudGradient : _rainClearGradient;
                _wasMudRain = mudRain;
                _rainStateInitialized = true;
            }


            Set(_rain, rain * (250f + 260f * thunder), 8f, 0.16f + 0.26f * math.max(thunder, wind), -1f);
            SetDrift(_snow, snow * 104f, 5f, wind * (1.6f + 1.2f * gust));
            Set(_dust, sand * 80f, 1.8f, 1f, -0.14f + 0.10f * wind * gust);
            // Volcanic ground keeps its light ash fall in any weather; an ash-fall phenomenon thickens it.
            Set(_ash, (volcanic ? 34f : 0f) + ash * 120f, 5f, 0.36f, -1f);
            Set(_embers, volcanic ? 13f : 0f, 0.6f, 0.24f, 1f);


            float exotic = weather.ExoticStrengthPermille / 1000f;
            Set(_radDust, weather.Exotic == WeatherKind.RadDust ? exotic * 90f : 0f, 3.5f, 0.5f, -0.3f);
            Set(_sporeHaze, weather.Exotic == WeatherKind.SporeHaze ? exotic * 75f : 0f, 2.8f, 0.25f, 0.1f);
            Set(_saltSpray, weather.Exotic == WeatherKind.SaltSpray ? exotic * 110f : 0f, 3.2f, 0.9f, -0.15f);
            Set(_crystalDust, weather.Exotic == WeatherKind.CrystalDust ? exotic * 85f : 0f, 3.5f, 0.35f, -0.2f);
            Set(_diamondDust, weather.Exotic == WeatherKind.DiamondDust ? exotic * 95f : 0f, 4.2f, 0.25f, -0.4f);
            Set(_diamondPillar, weather.Exotic == WeatherKind.DiamondDust ? exotic * 28f : 0f, 5.5f, 0.02f, -1f);
            Set(_miasma, weather.Exotic == WeatherKind.Miasma ? exotic * 55f : 0f, 1.4f, 0.15f, 0.08f);
            Set(_ionStorm, weather.Exotic == WeatherKind.IonStorm ? exotic * 140f : 0f, 6.5f, 0.45f, -0.7f);
            // Debris starts once the wind can tear things loose (> 0.5) and surges with each gust, in step with the
            // grass and trees, which bend on the same rule-layer gust (weather.md#風向).
            float tear = math.saturate((wind - 0.5f) * 2f) * (0.35f + 0.65f * gust);
            float speed = 7f + 13f * wind * (0.6f + 0.4f * gust);
            SetDebris(_leaves, foliage ? tear * 70f : 0f, speed);
            SetDebris(_twigs, foliage ? tear * 22f : 0f, speed * 0.85f);
            SetDebris(_wreckage, settlement ? tear * 26f : 0f, speed * 0.75f);

            if (season != _lastLeafSeason)
            {
                var leafMain = _ambientLeaves.main;
                leafMain.startColor = LeafGradientFor(season);
                var stormMain = _leaves.main;
                stormMain.startColor = LeafGradientFor(season);
                _lastLeafSeason = season;
            }

            if (bloomPalette != null && bloomPalette.Length >= 2 &&
                (bloomPalette[0] != _lastPetalA || bloomPalette[1] != _lastPetalB))
            {
                _lastPetalA = bloomPalette[0];
                _lastPetalB = bloomPalette[1];
                var petalMain = _ambientPetals.main;
                petalMain.startColor = new ParticleSystem.MinMaxGradient(_lastPetalA, _lastPetalB);
            }

            float ambientScale = math.saturate(AmbientParticleScale);
            float ambientLeafRate = foliage && season != Season.Winter
                ? math.lerp(4f, 12f, season == Season.Autumn ? 1f : 0.25f) * math.saturate(canopyShare * 2f)
                    * (1f - math.smoothstep(0.45f, 0.65f, wind)) * ambientScale
                : 0f;
            SetDrift(_ambientLeaves, ambientLeafRate, groundOffset + 4.2f, 0.35f + wind * 0.75f);

            float ambientPetalRate = season != Season.Winter
                ? 7f * math.saturate(meadowShare) * math.smoothstep(0.08f, 0.2f, meadowShare)
                    * (1f - math.smoothstep(0.5f, 0.65f, wind)) * ambientScale
                : 0f;
            SetDrift(_ambientPetals, ambientPetalRate, groundOffset + 0.65f, 0.45f + wind * 0.85f);

            Set(_rainSplashes, rain * 65f * ambientScale, groundOffset + 0.08f, 0.0f, 1.0f);
            float dripRate = foliage ? math.max(rain, waterDeposit) * math.smoothstep(0.02f, 0.35f, canopyShare) : 0f;
            Set(_canopyDrips, dripRate * 28f * ambientScale, groundOffset + 3.8f, 0.08f, -1.0f);
            float shake = foliage && canopyShare > 0.05f ? SnowShake(snowDeposit, gust, wind) : 0f;
            SetDrift(_snowShake, math.saturate(snowDeposit) * shake * 38f * ambientScale,
                groundOffset + 3.6f, 0.8f + wind * 1.2f);
        }

        internal static float SnowShake(float snow, float gust, float wind) =>
            math.smoothstep(0.15f, 0.4f, snow) * math.max(math.smoothstep(0.52f, 0.85f, gust), math.smoothstep(0.55f, 1f, wind));

        private static void SetDrift(ParticleSystem ps, float rate, float height, float drift)
        {
            // Tilting the 13 m emission box to steer the fall would spawn petals underground.
            Set(ps, rate, height, 0f, -1f);
            if (rate <= 0f) return;
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = drift;
        }

        private static void ClearLayer(ParticleSystem ps)
        {
            if (ps != null && (ps.isEmitting || ps.particleCount > 0))
            {
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }


        private static void SetDebris(ParticleSystem ps, float rate, float speed)
        {
            if (rate < 0.5f)
            {
                if (ps.isEmitting) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                return;
            }


            // Emitted from a wall 14 m upwind, low over the ground, flying downwind with a slight lift.
            ps.transform.localPosition = new Vector3(-14f, 1.6f, 0f);
            ps.transform.localRotation = Quaternion.LookRotation(new Vector3(1f, 0.12f, 0f), Vector3.up);
            var main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.7f, speed);
            var emission = ps.emission;
            emission.rateOverTime = rate;
            if (!ps.isEmitting) ps.Play(false);
        }


        private static void Set(ParticleSystem ps, float rate, float height, float drift, float rise)
        {
            if (rate == 0f)
            {
                if (ps.isEmitting) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                return;
            }


            ps.transform.localPosition = new Vector3(-drift * 3f, height, 0f);
            ps.transform.localRotation = Quaternion.LookRotation(new Vector3(drift, rise, 0f), Vector3.forward);
            var emission = ps.emission;
            emission.rateOverTime = rate;
            if (!ps.isEmitting) ps.Play(false);
        }
    }
}
