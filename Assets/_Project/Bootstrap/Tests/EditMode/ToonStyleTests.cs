using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: vision.md#美術投資 第 7 項 (P1-20): cel shading, HDR grading, FXAA and base-tinted outlines.
    public sealed class ToonStyleTests
    {
        private static readonly Color Dusk = new Color(0.95f, 0.55f, 0.35f);
        private static readonly Color Night = new Color(0.12f, 0.16f, 0.35f);
        private static readonly Color Grey = new Color(0.5f, 0.5f, 0.5f, 1f);

        [Test]
        public void Watercolor_is_the_legacy_shader_path()
        {
            (Vector4 a, Vector4 b) = ToonStyle.Params(ShadingStyle.Watercolor);
            Assert.That(a, Is.EqualTo(Vector4.zero));
            Assert.That(b, Is.EqualTo(Vector4.zero));
        }

        [TestCase(ShadingStyle.Cel)]
        [TestCase(ShadingStyle.Storybook)]
        [TestCase(ShadingStyle.ClashSculpt)]
        public void Style_parameters_stay_in_unit_range(ShadingStyle style)
        {
            (Vector4 a, Vector4 b) = ToonStyle.Params(style);
            for (int i = 0; i < 4; i++)
            {
                Assert.That(a[i], Is.InRange(0f, 1f));
                Assert.That(b[i], Is.InRange(0f, 1f));
            }

            Assert.That(a.x, Is.GreaterThan(0f), "a zero edge would fall back to the legacy 0.14");
        }

        [Test]
        public void Cel_has_a_crisper_edge_than_watercolor_and_storybook()
        {
            float cel = ToonStyle.Params(ShadingStyle.Cel).a.x;
            Assert.That(cel, Is.LessThan(0.14f));
            Assert.That(cel, Is.LessThan(ToonStyle.Params(ShadingStyle.Storybook).a.x));
        }

        [Test]
        public void Unknown_style_is_rejected()
        {
            Assert.Throws<ContractException>(() => ToonStyle.Params((ShadingStyle)99));
            Assert.Throws<ContractException>(() => CelGrade.Evaluate((ShadingStyle)99, 0f, 0f, Dusk, Night));
        }

        [Test]
        public void Apply_updates_current_style_and_shader_globals()
        {
            ShadingStyle before = ToonStyle.Current;
            try
            {
                foreach (ShadingStyle style in new[] { ShadingStyle.Watercolor, ShadingStyle.Cel, ShadingStyle.Storybook, ShadingStyle.ClashSculpt })
                {
                    (Vector4 a, Vector4 b) = ToonStyle.Params(style);
                    ToonStyle.Apply(style);
                    Assert.That(ToonStyle.Current, Is.EqualTo(style));
                    Assert.That(Shader.GetGlobalVector("_CosmiStyle"), Is.EqualTo(a));
                    Assert.That(Shader.GetGlobalVector("_CosmiStyleB"), Is.EqualTo(b));
                }
            }
            finally
            {
                ToonStyle.Apply(before);
            }
        }

        [TestCase("PC", false)]
        [TestCase("SteamDeck", true)]
        [TestCase("unknown", true)]
        public void Only_the_deck_floor_pays_for_fxaa(string quality, bool fxaa)
        {
            Assert.That(CameraAntialiasing.UsesFxaa(quality), Is.EqualTo(fxaa));
            Assert.That(CameraAntialiasing.For(quality),
                Is.EqualTo(fxaa ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None));
        }

        [Test]
        public void Watercolor_grade_is_neutral()
        {
            GradeTargets g = CelGrade.Evaluate(ShadingStyle.Watercolor, 0.1f, 0.5f, Dusk, Night);
            Assert.That(g.Saturation, Is.Zero);
            Assert.That(g.Contrast, Is.Zero);
            Assert.That(g.Temperature, Is.Zero);
            Assert.That(g.PostExposure, Is.Zero);
            Assert.That(g.SplitShadows, Is.EqualTo(Grey));
            Assert.That(g.SplitHighlights, Is.EqualTo(Grey));
        }

        [TestCase(ShadingStyle.Cel)]
        [TestCase(ShadingStyle.Storybook)]
        [TestCase(ShadingStyle.ClashSculpt)]
        public void Dusk_is_warmer_than_noon_and_night(ShadingStyle style)
        {
            float noon = CelGrade.Evaluate(style, 0.9f, 0f, Dusk, Night).Temperature;
            float dusk = CelGrade.Evaluate(style, 0.12f, 0f, Dusk, Night).Temperature;
            float night = CelGrade.Evaluate(style, -0.5f, 0f, Dusk, Night).Temperature;
            Assert.That(dusk, Is.GreaterThan(noon));
            Assert.That(dusk, Is.GreaterThan(night));
            Assert.That(night, Is.LessThan(noon));
        }

        [TestCase(ShadingStyle.Cel)]
        [TestCase(ShadingStyle.Storybook)]
        [TestCase(ShadingStyle.ClashSculpt)]
        public void Storm_never_raises_saturation(ShadingStyle style)
        {
            for (int i = -10; i <= 10; i++)
            {
                float e = i / 10f;
                float clear = CelGrade.Evaluate(style, e, 0f, Dusk, Night).Saturation;
                float storm = CelGrade.Evaluate(style, e, 1f, Dusk, Night).Saturation;
                Assert.That(storm, Is.LessThanOrEqualTo(clear));
            }
        }

        [TestCase(ShadingStyle.Cel)]
        [TestCase(ShadingStyle.Storybook)]
        [TestCase(ShadingStyle.ClashSculpt)]
        public void Grade_stays_inside_urp_ranges(ShadingStyle style)
        {
            for (int i = -20; i <= 20; i++)
            {
                for (int j = 0; j <= 4; j++)
                {
                    float e = i / 20f, s = j / 4f;
                    GradeTargets g = CelGrade.Evaluate(style, e, s, Dusk, Night);
                    Assert.That(g.Saturation, Is.InRange(-100f, 100f));
                    Assert.That(g.Contrast, Is.InRange(-100f, 100f));
                    Assert.That(g.Temperature, Is.InRange(-100f, 100f));
                }
            }
        }

        [Test]
        public void Grade_differentiates_planet_palettes_and_caps_night_shadow_saturation()
        {
            var ids = PlanetBiome.AllPlanetTypeIds;
            var grades = new GradeTargets[ids.Count];
            for (int i = 0; i < ids.Count; i++)
            {
                (_, Color dusk, Color night) = PlanetLook.Sky(ids[i]);
                grades[i] = CelGrade.Evaluate(ShadingStyle.Cel, 0.12f, 0f, dusk, night);
                GradeTargets nightGrade = CelGrade.Evaluate(ShadingStyle.Cel, -0.5f, 0f, dusk, night);
                Color.RGBToHSV(nightGrade.SplitShadows, out _, out float shadowSat, out _);
                Assert.That(shadowSat, Is.LessThanOrEqualTo(0.721f), $"{ids[i]} night split-tone saturation exceeded cap");
            }

            // Core 6 planet types must all have distinct split-toning palettes.
            var core = PlanetBiome.CorePlanetTypeIds;
            for (int i = 0; i < core.Count; i++)
            {
                (_, Color duskA, Color nightA) = PlanetLook.Sky(core[i]);
                GradeTargets ga = CelGrade.Evaluate(ShadingStyle.Cel, 0.12f, 0f, duskA, nightA);
                for (int j = i + 1; j < core.Count; j++)
                {
                    (_, Color duskB, Color nightB) = PlanetLook.Sky(core[j]);
                    GradeTargets gb = CelGrade.Evaluate(ShadingStyle.Cel, 0.12f, 0f, duskB, nightB);
                    float diff = ColorDist(ga.SplitHighlights, gb.SplitHighlights)
                        + ColorDist(ga.SplitShadows, gb.SplitShadows);
                    Assert.That(diff, Is.GreaterThan(0.02f), $"{core[i]} vs {core[j]}");
                }
            }

            // Across all 10 planet types, each planet must produce a unique split-toning signature.
            var unique = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < ids.Count; i++)
            {
                string key = $"{grades[i].SplitHighlights.r:F3},{grades[i].SplitHighlights.g:F3},{grades[i].SplitHighlights.b:F3}|" +
                    $"{grades[i].SplitShadows.r:F3},{grades[i].SplitShadows.g:F3},{grades[i].SplitShadows.b:F3}";
                unique.Add(key);
            }

            Assert.That(unique.Count, Is.EqualTo(ids.Count), "all 10 planet types should have unique dusk/night split-toning grades");
        }

        [Test]
        public void Grade_rejects_out_of_range_inputs()
        {
            Assert.Throws<ContractException>(() => CelGrade.Evaluate(ShadingStyle.Cel, 1.5f, 0f, Dusk, Night));
            Assert.Throws<ContractException>(() => CelGrade.Evaluate(ShadingStyle.Cel, 0f, -0.1f, Dusk, Night));
            Assert.Throws<ContractException>(() => CelGrade.Evaluate(ShadingStyle.Cel, 0f, 1.1f, Dusk, Night));
        }

#if UNITY_EDITOR
        [Test]
        public void Render_pipeline_assets_use_hdr_32_lut_and_expected_msaa()
        {
            var pc = UnityEditor.AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(
                "Assets/_Project/Settings/Rendering/PC_RPAsset.asset");
            var deck = UnityEditor.AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(
                "Assets/_Project/Settings/Rendering/SteamDeck_RPAsset.asset");
            Assert.That(pc, Is.Not.Null);
            Assert.That(deck, Is.Not.Null);

            Assert.That(pc.colorGradingMode, Is.EqualTo(ColorGradingMode.HighDynamicRange));
            Assert.That(deck.colorGradingMode, Is.EqualTo(ColorGradingMode.HighDynamicRange));
            Assert.That(pc.colorGradingLutSize, Is.EqualTo(32));
            Assert.That(deck.colorGradingLutSize, Is.EqualTo(32));
            Assert.That(pc.supportsHDR, Is.True);
            Assert.That(deck.supportsHDR, Is.True);
            Assert.That(pc.msaaSampleCount, Is.EqualTo(4));
            Assert.That(deck.msaaSampleCount, Is.EqualTo(1));
        }

        [TestCase("ToonTerrain", "DepthOnly")]
        [TestCase("ToonOutlined", "Outline")]
        public void Opaque_toon_materials_keep_their_shadow_and_auxiliary_passes(string name, string auxiliary)
        {
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(
                $"Assets/_Project/Art/Shaders/{name}.shader");
            Assert.That(shader, Is.Not.Null);
            Assert.That(UnityEditor.ShaderUtil.ShaderHasError(shader), Is.False);
            var material = new Material(shader);
            try
            {
                foreach (string pass in new[] { "ToonForward", "ShadowCaster", auxiliary })
                    Assert.That(material.FindPass(pass), Is.GreaterThanOrEqualTo(0), pass);
            }
            finally
            {
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void Outlined_and_road_shaders_expose_p1_20_properties_and_passes()
        {
            Shader outlined = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/_Project/Art/Shaders/ToonOutlined.shader");
            Assert.That(outlined, Is.Not.Null);
            Assert.That(outlined.FindPropertyIndex("_OutlineFromBase"), Is.GreaterThanOrEqualTo(0));
            Assert.That(outlined.FindPropertyIndex("_OutlineWidth"), Is.GreaterThanOrEqualTo(0));
            Assert.That(outlined.FindPropertyIndex("_OutlinePerMetre"), Is.GreaterThanOrEqualTo(0));
            Assert.That(outlined.FindPropertyIndex("_OutlineDepthBias"), Is.GreaterThanOrEqualTo(0));
            Assert.That(outlined.FindPropertyIndex("_VertexColor"), Is.GreaterThanOrEqualTo(0));

            Shader road = Resources.Load<Shader>("ToonRoad");
            Assert.That(road, Is.Not.Null);
            Assert.That(road.isSupported, Is.True);
        }
#endif

        private static float ColorDist(Color a, Color b)
        {
            float dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b;
            return Mathf.Sqrt(dr * dr + dg * dg + db * db);
        }
    }
}
