using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: vision.md#美術投資 第 7 項 (P1-20): cel shading and the time/weather grade, parameters only.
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
        }

        [TestCase("PC", false)]
        [TestCase("SteamDeck", true)]
        [TestCase("unknown", true)]
        public void Only_the_deck_floor_pays_for_fxaa(string quality, bool fxaa)
        {
            Assert.That(CameraAntialiasing.UsesFxaa(quality), Is.EqualTo(fxaa));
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
        public void Grade_rejects_out_of_range_inputs()
        {
            Assert.Throws<ContractException>(() => CelGrade.Evaluate(ShadingStyle.Cel, 1.5f, 0f, Dusk, Night));
            Assert.Throws<ContractException>(() => CelGrade.Evaluate(ShadingStyle.Cel, 0f, -0.1f, Dusk, Night));
            Assert.Throws<ContractException>(() => CelGrade.Evaluate(ShadingStyle.Cel, 0f, 1.1f, Dusk, Night));
        }
    }
}
