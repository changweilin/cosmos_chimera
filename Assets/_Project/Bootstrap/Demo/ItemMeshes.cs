using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.Food;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Procedural 3D mesh generator for items, capture vessels, cooked dishes, ingredients, elemental materials,
    /// creature eggs, and harvest bundles that lack dedicated imported 3D models.
    /// </summary>
    /// <remarks>
    /// Pre: main thread (creates Unity Meshes).
    /// Post: deterministic output for the same inputs; single-submesh vertex-coloured meshes compatible with
    ///       <see cref="CreatureGearAttachments.CreateGearMaterial"/> (Cosmimera/ToonScenery).
    /// Side effects: allocates a UnityEngine.Mesh per call which the caller owns and must destroy.
    /// </remarks>
    public static class ItemMeshes
    {
        private const float FacetCos = 0.65f; // PA-18: Clash smooth-curve crease (~49.5 deg) for eggs/beads/pots while keeping 90-deg boxes crisp

        private static readonly Color Gold = new Color(0.92f, 0.76f, 0.34f);
        private static readonly Color Silver = new Color(0.80f, 0.84f, 0.90f);
        private static readonly Color Wood = new Color(0.56f, 0.36f, 0.20f);
        private static readonly Color WoodDark = new Color(0.36f, 0.22f, 0.13f);
        private static readonly Color Bamboo = new Color(0.76f, 0.66f, 0.38f);
        private static readonly Color Stone = new Color(0.54f, 0.52f, 0.48f);
        private static readonly Color Clay = new Color(0.68f, 0.40f, 0.26f);
        private static readonly Color Ceramic = new Color(0.90f, 0.88f, 0.82f);
        private static readonly Color Cloth = new Color(0.84f, 0.78f, 0.66f);
        private static readonly Color Leaf = new Color(0.30f, 0.68f, 0.34f);
        private static readonly Color Crispy = new Color(0.88f, 0.62f, 0.22f);
        private static readonly Color IceTint = new Color(0.70f, 0.92f, 0.98f);

        /// <summary>Builds a procedural 3D capture vessel mesh.</summary>
        /// <remarks>
        /// Pre: kind is a defined VesselKind; tier >= 1.
        /// Post: non-empty Mesh named "Item_Vessel_*".
        /// Side effects: allocates a Mesh.
        /// </remarks>
        public static Mesh BuildVessel(VesselKind kind, Element? accentElement = null, int tier = 1)
        {
            Contract.Requires(Enum.IsDefined(typeof(VesselKind), kind), "kind must be defined");
            Contract.Requires(tier >= 1, "tier must be >= 1");

            var b = new Builder();
            Color accent = accentElement.HasValue
                ? ElementColor(accentElement.Value)
                : kind switch
                {
                    VesselKind.TalismanCard => new Color(0.90f, 0.32f, 0.26f),
                    VesselKind.GlassBead => new Color(0.38f, 0.82f, 0.96f),
                    _ => new Color(0.72f, 0.48f, 0.94f),
                };
            Color trim = tier >= 3 ? Gold : tier == 2 ? Silver : new Color(0.68f, 0.62f, 0.48f);

            switch (kind)
            {
                case VesselKind.TalismanCard:
                {
                    // Layered beveled paper charm with gold border, central sigil & top cord knot.
                    b.Box(new float3(0f, 0.22f, 0f), new float3(0.14f, 0.22f, 0.016f), new Color(0.96f, 0.92f, 0.80f));
                    b.Box(new float3(0f, 0.22f, 0.014f), new float3(0.11f, 0.19f, 0.008f), accent);
                    b.Box(new float3(0f, 0.22f, -0.014f), new float3(0.11f, 0.19f, 0.008f), accent);
                    // Frame strips
                    b.Box(new float3(-0.135f, 0.22f, 0f), new float3(0.018f, 0.225f, 0.024f), trim);
                    b.Box(new float3(0.135f, 0.22f, 0f), new float3(0.018f, 0.225f, 0.024f), trim);
                    b.Box(new float3(0f, 0.435f, 0f), new float3(0.15f, 0.018f, 0.024f), trim);
                    b.Box(new float3(0f, 0.005f, 0f), new float3(0.15f, 0.018f, 0.024f), trim);
                    // Central raised rune sigil
                    b.Gem(new float3(0f, 0.23f, 0.026f), new float3(0f, 0f, 1f), 0.055f, 0.028f, Gold);
                    b.Bar(new float3(-0.06f, 0.32f, 0.022f), new float3(0.06f, 0.32f, 0.022f), 0.012f, 0.006f, new float3(0f, 0f, 1f), trim);
                    b.Bar(new float3(-0.05f, 0.12f, 0.022f), new float3(0.05f, 0.12f, 0.022f), 0.012f, 0.006f, new float3(0f, 0f, 1f), trim);
                    // Top loop & hanging cord
                    b.Ring(new float3(0f, 0.48f, 0f), new float3(0f, 0f, 1f), 0.036f, 0.010f, 8, trim);
                    if (tier >= 2)
                    {
                        b.Tube(new float3(-0.08f, -0.02f, 0f), new float3(-0.09f, -0.08f, 0f), 0.012f, 0.022f, 5, accent);
                        b.Tube(new float3(0.08f, -0.02f, 0f), new float3(0.09f, -0.08f, 0f), 0.012f, 0.022f, 5, accent);
                    }
                    break;
                }
                case VesselKind.GlassBead:
                {
                    // Faceted geodesic bead with inner bright core & equatorial metallic collar.
                    Color shellCol = Color.Lerp(accent, Color.white, 0.35f);
                    b.Ball(new float3(0f, 0.22f, 0f), 0.18f, shellCol);
                    b.Ball(new float3(0f, 0.22f, 0f), 0.11f, Color.Lerp(accent, Color.white, 0.72f));
                    b.Ring(new float3(0f, 0.22f, 0f), new float3(0f, 1f, 0f), 0.185f, 0.018f, 12, trim);
                    b.Gem(new float3(0f, 0.22f, 0.185f), new float3(0f, 0f, 1f), 0.045f, 0.024f, Gold);
                    b.Gem(new float3(0f, 0.22f, -0.185f), new float3(0f, 0f, -1f), 0.045f, 0.024f, Gold);
                    if (tier >= 2)
                    {
                        b.Ring(new float3(0f, 0.22f, 0f), new float3(1f, 0.4f, 0f), 0.192f, 0.010f, 10, trim);
                    }
                    break;
                }
                default: // MagicCube
                {
                    // 3x3 beveled puzzle cube with recessed seam grid & bright elemental center tiles.
                    Color darkCore = new Color(0.14f, 0.16f, 0.22f);
                    b.Box(new float3(0f, 0.22f, 0f), new float3(0.155f, 0.155f, 0.155f), darkCore);
                    const float step = 0.105f;
                    const float tileHalf = 0.044f;
                    const float faceOffset = 0.162f;
                    for (int ix = -1; ix <= 1; ix++)
                    {
                        for (int iy = -1; iy <= 1; iy++)
                        {
                            bool center = ix == 0 && iy == 0;
                            Color tileCol = center ? Color.Lerp(accent, Color.white, 0.3f) : (((ix + iy) & 1) == 0 ? trim : Color.Lerp(accent, darkCore, 0.45f));
                            float d = center ? 0.016f : 0.010f;
                            b.Box(new float3(ix * step, 0.22f + iy * step, faceOffset), new float3(tileHalf, tileHalf, d), tileCol);
                            b.Box(new float3(ix * step, 0.22f + iy * step, -faceOffset), new float3(tileHalf, tileHalf, d), tileCol);
                            b.Box(new float3(faceOffset, 0.22f + iy * step, ix * step), new float3(d, tileHalf, tileHalf), tileCol);
                            b.Box(new float3(-faceOffset, 0.22f + iy * step, ix * step), new float3(d, tileHalf, tileHalf), tileCol);
                            b.Box(new float3(ix * step, 0.22f + faceOffset, iy * step), new float3(tileHalf, d, tileHalf), tileCol);
                            b.Box(new float3(ix * step, 0.22f - faceOffset, iy * step), new float3(tileHalf, d, tileHalf), tileCol);
                        }
                    }
                    break;
                }
            }

            return Finalize(b, $"Item_Vessel_{kind}_T{tier}");
        }

        /// <summary>Builds a procedural 3D dish mesh for a <see cref="FoodItemSpec"/>.</summary>
        /// <remarks>
        /// Pre: food != null.
        /// Post: non-empty Mesh named "Item_Dish_*".
        /// Side effects: allocates a Mesh.
        /// </remarks>
        public static Mesh BuildDish(FoodItemSpec food)
        {
            Contract.Requires(food != null, "food must not be null");
            DishTheme theme = food.FreeDish.HasValue ? food.FreeDish.Value.Theme : InferThemeFromFoodId(food.Id);
            return BuildDish(food.Method, theme, food.Element, food.Tier, food.Id);
        }

        /// <summary>Builds a procedural 3D dish mesh from cooking method, theme, element, tier, and id.</summary>
        /// <remarks>
        /// Pre: id non-empty; theme and element defined; tier in 1..3.
        /// Post: non-empty Mesh named "Item_Dish_*".
        /// Side effects: allocates a Mesh.
        /// </remarks>
        public static Mesh BuildDish(CookingMethod? method, DishTheme theme, Element element, int tier, string id)
        {
            Contract.Requires(!string.IsNullOrEmpty(id), "id must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(DishTheme), theme), "theme must be defined");
            Contract.Requires(Enum.IsDefined(typeof(Element), element), "element must be defined");
            Contract.Requires(tier >= 1 && tier <= 3, "tier must be 1..3");

            var rng = new Pcg32(HashId(id), 0x44495348UL);
            var b = new Builder();
            Color elemCol = ElementColor(element);
            Color foodMain = Color.Lerp(ThemeColor(theme), elemCol, 0.22f);
            Color foodSub = Color.Lerp(foodMain, Color.white, 0.28f);
            Color rimCol = tier >= 3 ? Gold : tier == 2 ? Silver : Ceramic;
            bool dubious = id.Contains("dubious", StringComparison.OrdinalIgnoreCase);

            if (dubious || !method.HasValue)
            {
                Color murky = new Color(0.36f, 0.20f, 0.44f);
                Color goo = new Color(0.56f, 0.24f, 0.62f);
                b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.03f, 0f), 0.22f, 0.25f, 10, Ceramic);
                for (int i = 0; i < 6; i++)
                {
                    float a = i * 1.05f;
                    b.Ellipsoid(new float3(math.cos(a) * 0.08f, 0.06f + (i % 2) * 0.03f, math.sin(a) * 0.08f),
                        new float3(0.075f, 0.055f, 0.065f), i % 2 == 0 ? murky : goo);
                }
                b.Ball(new float3(0.02f, 0.13f, -0.01f), 0.045f, new Color(0.65f, 0.85f, 0.28f));
                return Finalize(b, $"Item_Dish_{id}");
            }

            switch (method.Value)
            {
                case CookingMethod.Grill:
                {
                    // Oblong wooden platter with twin charred skewers.
                    b.Box(new float3(0f, 0.022f, 0f), new float3(0.24f, 0.02f, 0.16f), Wood);
                    b.Box(new float3(0f, 0.042f, 0f), new float3(0.21f, 0.008f, 0.13f), rimCol);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float z = s * 0.055f;
                        b.Tube(new float3(-0.22f, 0.08f, z), new float3(0.22f, 0.08f, z), 0.008f, 0.006f, 6, Bamboo);
                        for (int k = 0; k < 4; k++)
                        {
                            float x = -0.10f + k * 0.07f;
                            Color chunkCol = k % 2 == 0 ? foodMain : new Color(0.86f, 0.34f, 0.22f);
                            b.Box(new float3(x, 0.085f, z), new float3(0.028f, 0.034f, 0.032f), chunkCol, 0.2f * k);
                            b.Box(new float3(x, 0.118f, z), new float3(0.024f, 0.006f, 0.028f), WoodDark);
                        }
                    }
                    b.Ellipsoid(new float3(0.14f, 0.065f, 0f), new float3(0.035f, 0.015f, 0.045f), Leaf);
                    break;
                }
                case CookingMethod.Stew:
                {
                    // Footed ceramic/iron stew pot with broth pool & chunky ingredients.
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.03f, 0f), 0.11f, 0.13f, 10, WoodDark);
                    b.Tube(new float3(0f, 0.03f, 0f), new float3(0f, 0.16f, 0f), 0.15f, 0.22f, 12, Color.Lerp(Clay, WoodDark, 0.35f));
                    b.Ring(new float3(0f, 0.165f, 0f), new float3(0f, 1f, 0f), 0.22f, 0.014f, 12, rimCol);
                    b.Ring(new float3(-0.23f, 0.13f, 0f), new float3(0f, 0f, 1f), 0.035f, 0.010f, 6, rimCol);
                    b.Ring(new float3(0.23f, 0.13f, 0f), new float3(0f, 0f, 1f), 0.035f, 0.010f, 6, rimCol);
                    Color broth = Color.Lerp(foodMain, new Color(0.92f, 0.62f, 0.22f), 0.45f);
                    b.Tube(new float3(0f, 0.12f, 0f), new float3(0f, 0.145f, 0f), 0.19f, 0.195f, 12, broth);
                    for (int k = 0; k < 5; k++)
                    {
                        float a = k * 1.25f + rng.NextFloat() * 0.4f;
                        float rad = 0.06f + rng.NextFloat() * 0.06f;
                        b.Ellipsoid(new float3(math.cos(a) * rad, 0.155f, math.sin(a) * rad),
                            new float3(0.038f, 0.025f, 0.032f), k % 2 == 0 ? foodMain : foodSub);
                    }
                    b.Ellipsoid(new float3(0f, 0.172f, 0f), new float3(0.03f, 0.01f, 0.02f), Leaf);
                    break;
                }
                case CookingMethod.StirFry:
                {
                    // Wide dark wok-plate piled high with seared strips and herbs.
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.055f, 0f), 0.12f, 0.25f, 12, new Color(0.20f, 0.22f, 0.25f));
                    b.Ring(new float3(0f, 0.058f, 0f), new float3(0f, 1f, 0f), 0.25f, 0.012f, 12, rimCol);
                    b.Ellipsoid(new float3(0f, 0.085f, 0f), new float3(0.16f, 0.065f, 0.16f), foodMain);
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * 1.04f;
                        b.Box(new float3(math.cos(a) * 0.08f, 0.11f + (k % 2) * 0.02f, math.sin(a) * 0.08f),
                            new float3(0.055f, 0.018f, 0.022f), k % 3 == 0 ? Leaf : foodSub, a);
                    }
                    break;
                }
                case CookingMethod.DeepFry:
                {
                    // Woven platter with golden crispy fried pieces.
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.045f, 0f), 0.16f, 0.24f, 12, Bamboo);
                    b.Ring(new float3(0f, 0.048f, 0f), new float3(0f, 1f, 0f), 0.24f, 0.014f, 12, rimCol);
                    b.Box(new float3(0f, 0.052f, 0f), new float3(0.16f, 0.005f, 0.14f), Cloth);
                    for (int k = 0; k < 5; k++)
                    {
                        float x = -0.10f + k * 0.05f;
                        float y = 0.085f + (k == 2 ? 0.04f : k % 2 * 0.02f);
                        float z = (k % 2 == 0 ? 1 : -1) * 0.035f;
                        b.Box(new float3(x, y, z), new float3(0.055f, 0.024f, 0.026f),
                            Color.Lerp(Crispy, foodMain, 0.22f), 0.35f * k, 0.25f);
                    }
                    b.Ball(new float3(0.12f, 0.075f, 0.08f), 0.034f, new Color(0.95f, 0.85f, 0.24f)); // citrus wedge
                    break;
                }
                case CookingMethod.Steam:
                {
                    // Tiered bamboo steamer basket with lid ring and steamed delicacy inside.
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.11f, 0f), 0.21f, 0.21f, 12, Bamboo);
                    b.Ring(new float3(0f, 0.03f, 0f), new float3(0f, 1f, 0f), 0.215f, 0.010f, 12, Wood);
                    b.Ring(new float3(0f, 0.10f, 0f), new float3(0f, 1f, 0f), 0.215f, 0.012f, 12, rimCol);
                    b.Tube(new float3(0f, 0.09f, 0f), new float3(0f, 0.105f, 0f), 0.19f, 0.19f, 12, Ceramic);
                    b.Ellipsoid(new float3(0f, 0.14f, 0f), new float3(0.13f, 0.045f, 0.095f), foodMain);
                    b.Ellipsoid(new float3(-0.04f, 0.17f, 0.02f), new float3(0.045f, 0.025f, 0.035f), Leaf);
                    b.Ellipsoid(new float3(0.05f, 0.17f, -0.02f), new float3(0.04f, 0.022f, 0.03f), foodSub);
                    break;
                }
                case CookingMethod.ColdMix:
                {
                    // Chilled shallow glass/ceramic bowl with crisp salad leaves & chilled bites.
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.075f, 0f), 0.12f, 0.24f, 12, Color.Lerp(IceTint, Ceramic, 0.5f));
                    b.Ring(new float3(0f, 0.078f, 0f), new float3(0f, 1f, 0f), 0.24f, 0.010f, 12, rimCol);
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * 1.05f;
                        b.Ellipsoid(new float3(math.cos(a) * 0.09f, 0.095f, math.sin(a) * 0.09f),
                            new float3(0.065f, 0.018f, 0.045f), Color.Lerp(Leaf, IceTint, 0.18f));
                    }
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * 1.57f + 0.4f;
                        b.Ball(new float3(math.cos(a) * 0.055f, 0.125f, math.sin(a) * 0.055f), 0.032f,
                            k % 2 == 0 ? foodMain : foodSub);
                    }
                    break;
                }
                case CookingMethod.Grind:
                {
                    // Stone apothecary mortar bowl with bright herbal/medicinal powder mound & pestle.
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.13f, 0f), 0.13f, 0.18f, 10, Stone);
                    b.Ring(new float3(0f, 0.132f, 0f), new float3(0f, 1f, 0f), 0.18f, 0.016f, 10, rimCol);
                    b.Spike(new float3(0f, 0.11f, 0f), new float3(0f, 0.20f, 0f), 0.14f, 10, Color.Lerp(foodMain, Color.white, 0.3f));
                    b.Tube(new float3(0.04f, 0.13f, -0.02f), new float3(0.18f, 0.28f, 0.06f), 0.028f, 0.038f, 8, Wood);
                    break;
                }
                default: // CookingMethod.ChillBrew
                {
                    // Frosted stemmed glass goblet with layered drink, ice cubes & garnish.
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.018f, 0f), 0.11f, 0.09f, 10, rimCol);
                    b.Tube(new float3(0f, 0.018f, 0f), new float3(0f, 0.09f, 0f), 0.024f, 0.020f, 8, rimCol);
                    b.Tube(new float3(0f, 0.09f, 0f), new float3(0f, 0.28f, 0f), 0.09f, 0.135f, 12, Color.Lerp(foodMain, IceTint, 0.35f));
                    b.Ring(new float3(0f, 0.282f, 0f), new float3(0f, 1f, 0f), 0.135f, 0.010f, 12, rimCol);
                    b.Box(new float3(-0.03f, 0.29f, 0.02f), new float3(0.030f, 0.030f, 0.030f), IceTint, 0.4f, 0.2f);
                    b.Box(new float3(0.04f, 0.30f, -0.02f), new float3(0.026f, 0.026f, 0.026f), IceTint, -0.5f, 0.15f);
                    b.Tube(new float3(0.04f, 0.24f, 0f), new float3(0.11f, 0.36f, 0.04f), 0.008f, 0.008f, 6, Bamboo);
                    b.Ellipsoid(new float3(-0.08f, 0.305f, -0.04f), new float3(0.04f, 0.012f, 0.025f), Leaf);
                    break;
                }
            }

            return Finalize(b, $"Item_Dish_{method}_{id}");
        }

        /// <summary>Builds a procedural 3D mesh for a raw or processed culinary ingredient.</summary>
        /// <remarks>
        /// Pre: ingredient != null.
        /// Post: non-empty Mesh named "Item_Ing_*".
        /// Side effects: allocates a Mesh.
        /// </remarks>
        public static Mesh BuildIngredient(IngredientSpec ingredient)
        {
            Contract.Requires(ingredient != null, "ingredient must not be null");
            var b = new Builder();
            Color elem = ElementColor(ingredient.Element);
            IngredientTags tags = ingredient.Traits.Tags;

            // Processed goods have dedicated recognizable silhouettes.
            if ((tags & (IngredientTags.Flour | IngredientTags.Powder)) != 0)
            {
                Color sack = (tags & IngredientTags.Powder) != 0 ? Color.Lerp(elem, Cloth, 0.4f) : Cloth;
                b.Ellipsoid(new float3(0f, 0.13f, 0f), new float3(0.14f, 0.13f, 0.12f), sack);
                b.Ring(new float3(0f, 0.24f, 0f), new float3(0f, 1f, 0f), 0.065f, 0.015f, 8, Wood);
                b.Tube(new float3(0f, 0.24f, 0f), new float3(0f, 0.30f, 0f), 0.055f, 0.095f, 8, sack);
                return Finalize(b, $"Item_Ing_{ingredient.Id}");
            }

            if ((tags & IngredientTags.Oil) != 0 || ingredient.Id.Contains("sauce", StringComparison.OrdinalIgnoreCase))
            {
                Color liquid = ingredient.Id.Contains("fish_sauce", StringComparison.OrdinalIgnoreCase)
                    ? new Color(0.46f, 0.24f, 0.12f)
                    : new Color(0.92f, 0.78f, 0.24f);
                b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.19f, 0f), 0.11f, 0.10f, 10, liquid);
                b.Tube(new float3(0f, 0.19f, 0f), new float3(0f, 0.27f, 0f), 0.09f, 0.042f, 10, new Color(0.74f, 0.88f, 0.86f));
                b.Tube(new float3(0f, 0.27f, 0f), new float3(0f, 0.32f, 0f), 0.042f, 0.045f, 8, Wood);
                return Finalize(b, $"Item_Ing_{ingredient.Id}");
            }

            if ((tags & IngredientTags.Chilled) != 0)
            {
                b.Box(new float3(0f, 0.14f, 0f), new float3(0.15f, 0.14f, 0.15f), IceTint, 0.25f);
            }

            switch (ingredient.Category)
            {
                case IngredientCategory.MeatGround:
                {
                    Color meat = (tags & IngredientTags.Smoked) != 0
                        ? new Color(0.46f, 0.18f, 0.14f)
                        : new Color(0.80f, 0.28f, 0.26f);
                    b.Ellipsoid(new float3(0f, 0.12f, 0f), new float3(0.18f, 0.11f, 0.12f), meat);
                    b.Tube(new float3(-0.23f, 0.12f, 0f), new float3(0.23f, 0.12f, 0f), 0.036f, 0.036f, 7, Ceramic);
                    b.Ball(new float3(-0.24f, 0.12f, 0.02f), 0.035f, Ceramic);
                    b.Ball(new float3(-0.24f, 0.12f, -0.02f), 0.035f, Ceramic);
                    break;
                }
                case IngredientCategory.MeatSky:
                {
                    Color meat = new Color(0.88f, 0.62f, 0.44f);
                    b.Ellipsoid(new float3(0.03f, 0.13f, 0f), new float3(0.16f, 0.11f, 0.11f), meat);
                    b.Tube(new float3(-0.08f, 0.13f, 0f), new float3(-0.24f, 0.17f, 0f), 0.035f, 0.022f, 7, Ceramic);
                    b.Ball(new float3(-0.25f, 0.18f, 0f), 0.035f, Ceramic);
                    break;
                }
                case IngredientCategory.Seafood:
                {
                    Color fish = Color.Lerp(new Color(0.42f, 0.64f, 0.86f), elem, 0.35f);
                    b.Ellipsoid(new float3(0.03f, 0.13f, 0f), new float3(0.21f, 0.09f, 0.06f), fish);
                    b.Box(new float3(-0.20f, 0.13f, 0f), new float3(0.06f, 0.085f, 0.015f), Color.Lerp(fish, Silver, 0.4f), 0f, 0.4f);
                    b.Ball(new float3(0.17f, 0.16f, 0.045f), 0.018f, new Color(0.1f, 0.1f, 0.12f));
                    break;
                }
                case IngredientCategory.BerryHerb:
                {
                    if ((tags & IngredientTags.Herb) != 0)
                    {
                        for (int k = 0; k < 4; k++)
                        {
                            float a = k * 1.4f - 0.6f;
                            b.Tube(new float3(0f, 0.02f, 0f), new float3(math.sin(a) * 0.12f, 0.24f, math.cos(a) * 0.10f), 0.016f, 0.008f, 5, Wood);
                            b.Ellipsoid(new float3(math.sin(a) * 0.14f, 0.25f, math.cos(a) * 0.11f),
                                new float3(0.06f, 0.018f, 0.04f), Color.Lerp(Leaf, elem, 0.25f));
                        }
                    }
                    else
                    {
                        Color berry = Color.Lerp(new Color(0.76f, 0.24f, 0.46f), elem, 0.35f);
                        b.Ball(new float3(-0.06f, 0.09f, 0.04f), 0.085f, berry);
                        b.Ball(new float3(0.07f, 0.10f, -0.04f), 0.080f, berry);
                        b.Ball(new float3(0f, 0.18f, 0f), 0.090f, Color.Lerp(berry, Color.white, 0.18f));
                        b.Ellipsoid(new float3(0f, 0.27f, 0f), new float3(0.07f, 0.018f, 0.04f), Leaf);
                    }
                    break;
                }
                case IngredientCategory.GrainCrop:
                {
                    Color grain = Color.Lerp(new Color(0.90f, 0.78f, 0.34f), elem, 0.2f);
                    for (int k = -1; k <= 1; k++)
                    {
                        b.Tube(new float3(k * 0.04f, 0.01f, 0f), new float3(k * 0.07f, 0.26f, 0f), 0.022f, 0.014f, 6, Bamboo);
                        b.Ellipsoid(new float3(k * 0.08f, 0.29f, 0f), new float3(0.04f, 0.085f, 0.035f), grain);
                    }
                    b.Ring(new float3(0f, 0.11f, 0f), new float3(0f, 1f, 0f), 0.078f, 0.012f, 8, Wood);
                    break;
                }
                case IngredientCategory.Dairy:
                {
                    if ((tags & IngredientTags.Fermented) != 0 || ingredient.Id.Contains("butter", StringComparison.OrdinalIgnoreCase))
                    {
                        // Cheese wedge / butter block
                        Color dairyCol = new Color(0.96f, 0.84f, 0.36f);
                        b.Box(new float3(0f, 0.09f, 0f), new float3(0.15f, 0.085f, 0.11f), dairyCol, 0.35f);
                    }
                    else
                    {
                        // Milk bottle
                        b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.19f, 0f), 0.10f, 0.095f, 10, Ceramic);
                        b.Tube(new float3(0f, 0.19f, 0f), new float3(0f, 0.26f, 0f), 0.09f, 0.045f, 10, Ceramic);
                        b.Tube(new float3(0f, 0.26f, 0f), new float3(0f, 0.30f, 0f), 0.045f, 0.048f, 8, Wood);
                    }
                    break;
                }
                case IngredientCategory.Egg:
                {
                    b.Ellipsoid(new float3(0f, 0.15f, 0f), new float3(0.12f, 0.16f, 0.12f), new Color(0.96f, 0.92f, 0.80f));
                    b.Ring(new float3(0f, 0.025f, 0f), new float3(0f, 1f, 0f), 0.12f, 0.022f, 10, Bamboo);
                    break;
                }
                case IngredientCategory.Fungi:
                {
                    Color capCol = Color.Lerp(new Color(0.74f, 0.32f, 0.24f), elem, 0.45f);
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.16f, 0f), 0.055f, 0.042f, 8, Cloth);
                    b.Ellipsoid(new float3(0f, 0.20f, 0f), new float3(0.16f, 0.085f, 0.16f), capCol);
                    b.Ball(new float3(0.06f, 0.26f, 0.05f), 0.025f, Ceramic);
                    b.Ball(new float3(-0.07f, 0.25f, -0.04f), 0.022f, Ceramic);
                    break;
                }
                case IngredientCategory.Critter:
                {
                    Color shell = Color.Lerp(new Color(0.42f, 0.62f, 0.34f), elem, 0.45f);
                    b.Ellipsoid(new float3(0f, 0.10f, 0f), new float3(0.11f, 0.08f, 0.15f), shell);
                    b.Ball(new float3(0f, 0.11f, 0.15f), 0.055f, Color.Lerp(shell, WoodDark, 0.35f));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Tube(new float3(s * 0.08f, 0.08f, 0.04f), new float3(s * 0.17f, 0.01f, 0.08f), 0.012f, 0.008f, 4, WoodDark);
                        b.Tube(new float3(s * 0.08f, 0.08f, -0.04f), new float3(s * 0.17f, 0.01f, -0.08f), 0.012f, 0.008f, 4, WoodDark);
                    }
                    break;
                }
                default: // SpiceOil
                {
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.16f, 0f), 0.095f, 0.095f, 8, Clay);
                    b.Spike(new float3(0f, 0.15f, 0f), new float3(0f, 0.24f, 0f), 0.09f, 8, Color.Lerp(elem, new Color(0.92f, 0.42f, 0.18f), 0.4f));
                    break;
                }
            }

            return Finalize(b, $"Item_Ing_{ingredient.Id}");
        }

        /// <summary>Builds a procedural 3D mesh for any <see cref="CraftItem"/>.</summary>
        /// <remarks>
        /// Pre: item != null.
        /// Post: non-empty Mesh; equipment items delegate to <see cref="GearMeshes.Build"/>.
        /// Side effects: allocates a Mesh.
        /// </remarks>
        public static Mesh BuildCraftItem(CraftItem item, ItemLook? look = null)
        {
            Contract.Requires(item != null, "item must not be null");
            if (item.Equipment != null)
            {
                ItemLook resolvedLook = look ?? new ItemLook(GearOrigin.Cradle, HashId(item.Id));
                GearLookSpec spec = GearLooks.ForCopy(GearLooks.KindFor(item.Equipment), resolvedLook);
                return GearMeshes.Build(spec);
            }

            if (item.Category == "capture")
            {
                VesselKind kind = item.Id.Contains("talisman", StringComparison.OrdinalIgnoreCase)
                    ? VesselKind.TalismanCard
                    : item.Id.Contains("bead", StringComparison.OrdinalIgnoreCase)
                        ? VesselKind.GlassBead
                        : VesselKind.MagicCube;
                Element? accent = item.Capture != null && item.Capture.Mode == "advanced"
                    ? item.Capture.TerrainElement
                    : (Element?)null;
                int tier = item.Capture != null ? (int)item.Capture.Tier + 1 : 1;
                return BuildVessel(kind, accent, math.max(1, tier));
            }

            var b = new Builder();
            string id = item.Id;

            if (item.Category == "trap")
            {
                b.Ring(new float3(0f, 0.04f, 0f), new float3(0f, 1f, 0f), 0.20f, 0.022f, 8, Wood);
                b.Bar(new float3(-0.18f, 0.06f, -0.10f), new float3(0.18f, 0.06f, 0.10f), 0.015f, 0.015f, new float3(0f, 1f, 0f), Stone);
                b.Bar(new float3(-0.18f, 0.06f, 0.10f), new float3(0.18f, 0.06f, -0.10f), 0.015f, 0.015f, new float3(0f, 1f, 0f), Stone);
                b.Tube(new float3(0f, 0.04f, 0f), new float3(0f, 0.18f, 0f), 0.02f, 0.015f, 6, Bamboo);
                return Finalize(b, $"Item_Craft_{id}");
            }

            if (item.Category == "tool")
            {
                if (id.Contains("needle", StringComparison.OrdinalIgnoreCase))
                {
                    b.Tube(new float3(-0.16f, 0.06f, 0f), new float3(0.20f, 0.28f, 0f), 0.018f, 0.004f, 6, Silver);
                    b.Tube(new float3(0.08f, 0.02f, 0.08f), new float3(0.08f, 0.14f, 0.08f), 0.055f, 0.055f, 8, new Color(0.84f, 0.28f, 0.32f));
                    b.Ring(new float3(0.08f, 0.14f, 0.08f), new float3(0f, 1f, 0f), 0.062f, 0.010f, 8, Wood);
                }
                else
                {
                    // Pickaxe
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.36f, 0f), 0.022f, 0.024f, 7, Wood);
                    b.Tube(new float3(-0.18f, 0.30f, 0f), new float3(0f, 0.35f, 0f), 0.008f, 0.032f, 6, Silver);
                    b.Tube(new float3(0.18f, 0.30f, 0f), new float3(0f, 0.35f, 0f), 0.008f, 0.032f, 6, Silver);
                }
                return Finalize(b, $"Item_Craft_{id}");
            }

            if (item.Category == "processed")
            {
                if (id.Contains("ingot", StringComparison.OrdinalIgnoreCase))
                {
                    Color metal = id.Contains("gold", StringComparison.OrdinalIgnoreCase) ? Gold
                        : id.Contains("copper", StringComparison.OrdinalIgnoreCase) ? new Color(0.78f, 0.44f, 0.24f)
                        : id.Contains("silver", StringComparison.OrdinalIgnoreCase) ? Silver
                        : id.Contains("mithril", StringComparison.OrdinalIgnoreCase) ? new Color(0.45f, 0.85f, 0.94f)
                        : id.Contains("adamant", StringComparison.OrdinalIgnoreCase) ? new Color(0.58f, 0.42f, 0.86f)
                        : Stone;
                    b.Box(new float3(0f, 0.08f, 0f), new float3(0.19f, 0.065f, 0.095f), metal, 0.22f);
                    b.Box(new float3(0f, 0.14f, 0f), new float3(0.14f, 0.022f, 0.065f), Color.Lerp(metal, Color.white, 0.25f), 0.22f);
                }
                else if (id.Contains("linen", StringComparison.OrdinalIgnoreCase) ||
                         id.Contains("cloth", StringComparison.OrdinalIgnoreCase) ||
                         id.Contains("silk", StringComparison.OrdinalIgnoreCase))
                {
                    Color fabric = id.Contains("silk", StringComparison.OrdinalIgnoreCase) ? new Color(0.92f, 0.82f, 0.94f)
                        : id.Contains("cotton", StringComparison.OrdinalIgnoreCase) ? Ceramic
                        : Cloth;
                    b.Tube(new float3(-0.18f, 0.10f, 0f), new float3(0.18f, 0.10f, 0f), 0.085f, 0.085f, 10, fabric);
                    b.Ring(new float3(0f, 0.10f, 0f), new float3(1f, 0f, 0f), 0.090f, 0.012f, 10, Gold);
                }
                else if (id.Contains("paper", StringComparison.OrdinalIgnoreCase))
                {
                    for (int k = 0; k < 3; k++)
                    {
                        b.Box(new float3(0f, 0.03f + k * 0.035f, 0f), new float3(0.16f, 0.014f, 0.20f), Ceramic, 0.08f * k);
                    }
                }
                else if (id.Contains("dye", StringComparison.OrdinalIgnoreCase))
                {
                    b.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.18f, 0f), 0.095f, 0.085f, 9, new Color(0.56f, 0.34f, 0.86f));
                    b.Tube(new float3(0f, 0.18f, 0f), new float3(0f, 0.26f, 0f), 0.042f, 0.042f, 8, Wood);
                }
                else if (id.Contains("cut_gem", StringComparison.OrdinalIgnoreCase) ||
                         id.Contains("magic_stone", StringComparison.OrdinalIgnoreCase))
                {
                    Color gem = id.Contains("magic", StringComparison.OrdinalIgnoreCase)
                        ? new Color(0.45f, 0.82f, 0.98f) : new Color(0.92f, 0.34f, 0.56f);
                    b.Gem(new float3(0f, 0.16f, 0f), new float3(0f, 1f, 0f), 0.15f, 0.16f, gem);
                }
                else // sigil_stone etc.
                {
                    Color sigil = id.Contains("t3", StringComparison.OrdinalIgnoreCase) ? Gold
                        : id.Contains("t2", StringComparison.OrdinalIgnoreCase) ? new Color(0.46f, 0.78f, 0.94f)
                        : Stone;
                    b.Box(new float3(0f, 0.17f, 0f), new float3(0.13f, 0.17f, 0.045f), new Color(0.32f, 0.34f, 0.40f));
                    b.Gem(new float3(0f, 0.17f, 0.05f), new float3(0f, 0f, 1f), 0.06f, 0.03f, sigil);
                }
                return Finalize(b, $"Item_Craft_{id}");
            }

            // Raw materials
            if (id.Contains("timber", StringComparison.OrdinalIgnoreCase))
            {
                b.Tube(new float3(-0.18f, 0.06f, -0.05f), new float3(0.18f, 0.06f, -0.05f), 0.055f, 0.055f, 8, Wood);
                b.Tube(new float3(-0.18f, 0.06f, 0.06f), new float3(0.18f, 0.06f, 0.06f), 0.055f, 0.055f, 8, Wood);
                b.Tube(new float3(-0.18f, 0.15f, 0.005f), new float3(0.18f, 0.15f, 0.005f), 0.055f, 0.055f, 8, WoodDark);
            }
            else if (id.Contains("crystal", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("stardust", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("aether", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("astral", StringComparison.OrdinalIgnoreCase))
            {
                Color c = id.Contains("astral", StringComparison.OrdinalIgnoreCase) ? new Color(0.72f, 0.44f, 0.96f)
                    : id.Contains("aether", StringComparison.OrdinalIgnoreCase) ? new Color(0.42f, 0.88f, 0.96f)
                    : new Color(0.64f, 0.72f, 0.98f);
                b.Spike(new float3(0f, 0f, 0f), new float3(0.02f, 0.34f, 0.01f), 0.085f, 6, c);
                b.Spike(new float3(-0.08f, 0f, 0.04f), new float3(-0.16f, 0.22f, 0.09f), 0.06f, 6, Color.Lerp(c, Color.white, 0.25f));
                b.Spike(new float3(0.09f, 0f, -0.04f), new float3(0.16f, 0.20f, -0.08f), 0.055f, 6, Color.Lerp(c, Color.white, 0.15f));
            }
            else if (id.Contains("hemp", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("cotton", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("cocoon", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("down", StringComparison.OrdinalIgnoreCase) ||
                     id.Contains("dye", StringComparison.OrdinalIgnoreCase))
            {
                Color c = id.Contains("cotton", StringComparison.OrdinalIgnoreCase) ? Ceramic
                    : id.Contains("cocoon", StringComparison.OrdinalIgnoreCase) ? new Color(0.94f, 0.90f, 0.78f)
                    : id.Contains("down", StringComparison.OrdinalIgnoreCase) ? new Color(0.86f, 0.90f, 0.96f)
                    : id.Contains("dye", StringComparison.OrdinalIgnoreCase) ? new Color(0.86f, 0.36f, 0.62f)
                    : new Color(0.56f, 0.72f, 0.38f);
                b.Ellipsoid(new float3(-0.05f, 0.11f, 0.03f), new float3(0.11f, 0.09f, 0.10f), c);
                b.Ellipsoid(new float3(0.06f, 0.14f, -0.03f), new float3(0.10f, 0.11f, 0.09f), Color.Lerp(c, Color.white, 0.2f));
            }
            else
            {
                // Ore / coal / stone / gem geode
                Color vein = id.Contains("gold", StringComparison.OrdinalIgnoreCase) ? Gold
                    : id.Contains("copper", StringComparison.OrdinalIgnoreCase) ? new Color(0.82f, 0.46f, 0.24f)
                    : id.Contains("silver", StringComparison.OrdinalIgnoreCase) ? Silver
                    : id.Contains("gem", StringComparison.OrdinalIgnoreCase) ? new Color(0.86f, 0.32f, 0.68f)
                    : id.Contains("coal", StringComparison.OrdinalIgnoreCase) ? new Color(0.16f, 0.16f, 0.18f)
                    : new Color(0.68f, 0.56f, 0.48f);
                b.Ellipsoid(new float3(0f, 0.13f, 0f), new float3(0.18f, 0.14f, 0.16f), Stone);
                b.Gem(new float3(0.09f, 0.19f, 0.09f), new float3(0.6f, 0.8f, 0.5f), 0.065f, 0.06f, vein);
                b.Gem(new float3(-0.10f, 0.16f, -0.07f), new float3(-0.7f, 0.6f, -0.4f), 0.055f, 0.05f, vein);
            }

            return Finalize(b, $"Item_Craft_{id}");
        }

        /// <summary>Builds a procedural 3D elemental material mesh (Tier 1..3).</summary>
        /// <remarks>
        /// Pre: key.Element is defined; key.Tier in 1..3.
        /// Post: non-empty Mesh named "Item_Mat_*".
        /// Side effects: allocates a Mesh.
        /// </remarks>
        public static Mesh BuildElementalMaterial(MaterialKey key)
        {
            Contract.Requires(Enum.IsDefined(typeof(Element), key.Element), "element must be defined");
            Contract.Requires(key.Tier >= 1 && key.Tier <= 3, "tier must be 1..3");

            var b = new Builder();
            Color col = ElementColor(key.Element);
            if (key.Tier == 1)
            {
                b.Ellipsoid(new float3(0f, 0.13f, 0f), new float3(0.17f, 0.13f, 0.15f), Color.Lerp(Stone, col, 0.45f));
                b.Gem(new float3(0.08f, 0.19f, 0.08f), new float3(0.5f, 0.8f, 0.5f), 0.06f, 0.055f, col);
            }
            else if (key.Tier == 2)
            {
                b.Spike(new float3(0f, 0f, 0f), new float3(0f, 0.34f, 0f), 0.085f, 6, col);
                b.Spike(new float3(-0.08f, 0f, 0.04f), new float3(-0.15f, 0.24f, 0.08f), 0.055f, 6, Color.Lerp(col, Color.white, 0.25f));
                b.Spike(new float3(0.08f, 0f, -0.05f), new float3(0.14f, 0.22f, -0.07f), 0.055f, 6, Color.Lerp(col, Color.white, 0.18f));
            }
            else
            {
                b.Gem(new float3(0f, 0.18f, 0f), new float3(0f, 1f, 0f), 0.16f, 0.17f, col);
                b.Ring(new float3(0f, 0.18f, 0f), new float3(0f, 1f, 0f), 0.17f, 0.012f, 10, Gold);
            }

            return Finalize(b, $"Item_Mat_{key.Element}_T{key.Tier}");
        }

        /// <summary>Builds a procedural 3D creature egg resting on a braided nest ring.</summary>
        /// <remarks>
        /// Pre: eggId non-null.
        /// Post: non-empty Mesh named "Item_Egg_*".
        /// Side effects: allocates a Mesh.
        /// </remarks>
        public static Mesh BuildEgg(string eggId, bool ready, Element? element = null)
        {
            Contract.Requires(eggId != null, "eggId must not be null");
            var rng = new Pcg32(HashId(eggId), 0x45474721UL);
            var b = new Builder();

            Color shell = new Color(0.95f, 0.92f, 0.84f);
            Color spot = element.HasValue
                ? ElementColor(element.Value)
                : Color.HSVToRGB(rng.NextFloat(), 0.55f, 0.85f);

            b.Ring(new float3(0f, 0.035f, 0f), new float3(0f, 1f, 0f), 0.16f, 0.028f, 12, Bamboo);
            b.Ellipsoid(new float3(0f, 0.20f, 0f), new float3(0.14f, 0.19f, 0.14f), shell);

            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.05f + rng.NextFloat() * 0.4f;
                float y = 0.14f + (i % 3) * 0.06f;
                float rx = 0.125f * (1f - math.abs(y - 0.20f) * 1.4f);
                b.Ball(new float3(math.cos(a) * rx, y, math.sin(a) * rx), 0.034f, spot);
            }

            if (ready)
            {
                // Golden ready ring & crown shimmer
                b.Ring(new float3(0f, 0.20f, 0f), new float3(0.25f, 0.95f, 0f), 0.155f, 0.012f, 12, Gold);
                b.Gem(new float3(0f, 0.40f, 0f), new float3(0f, 1f, 0f), 0.045f, 0.055f, Gold);
            }

            return Finalize(b, $"Item_Egg_{eggId}");
        }

        /// <summary>Builds a procedural 3D harvest bundle mesh for ground pickup piles.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: non-empty Mesh named "Item_HarvestBundle".
        /// Side effects: allocates a Mesh.
        /// </remarks>
        public static Mesh BuildHarvestBundle(ulong seed)
        {
            var b = new Builder();
            var rng = new Pcg32(seed == 0 ? 1UL : seed, 0x48415256UL);
            b.Ellipsoid(new float3(0f, 0.13f, 0f), new float3(0.18f, 0.13f, 0.16f), Cloth);
            b.Ring(new float3(0f, 0.22f, 0f), new float3(0f, 1f, 0f), 0.08f, 0.018f, 8, Wood);
            b.Tube(new float3(0.05f, 0.18f, 0f), new float3(0.14f, 0.34f, 0.05f), 0.03f, 0.025f, 6, WoodDark);
            b.Gem(new float3(-0.10f, 0.16f, 0.09f), new float3(-0.5f, 0.7f, 0.5f), 0.05f, 0.05f,
                rng.NextUInt(2) == 0 ? Gold : Leaf);
            return Finalize(b, "Item_HarvestBundle");
        }

        private static Color ElementColor(Element element) => element switch
        {
            Element.Metal => new Color(0.76f, 0.78f, 0.84f),
            Element.Wood => new Color(0.32f, 0.72f, 0.42f),
            Element.Water => new Color(0.28f, 0.64f, 0.92f),
            Element.Fire => new Color(0.92f, 0.36f, 0.24f),
            Element.Earth => new Color(0.74f, 0.56f, 0.32f),
            Element.Ice => new Color(0.56f, 0.86f, 0.96f),
            Element.Wind => new Color(0.42f, 0.84f, 0.70f),
            Element.Thunder => new Color(0.94f, 0.80f, 0.26f),
            Element.Light => new Color(0.98f, 0.92f, 0.62f),
            Element.Shadow => new Color(0.58f, 0.40f, 0.84f),
            _ => Gold,
        };

        private static Color ThemeColor(DishTheme theme) => theme switch
        {
            DishTheme.Meat => new Color(0.76f, 0.28f, 0.22f),
            DishTheme.Fowl => new Color(0.86f, 0.60f, 0.34f),
            DishTheme.Fish => new Color(0.42f, 0.68f, 0.88f),
            DishTheme.Seafood => new Color(0.88f, 0.44f, 0.34f),
            DishTheme.Mushroom => new Color(0.68f, 0.48f, 0.36f),
            DishTheme.Egg => new Color(0.96f, 0.84f, 0.36f),
            DishTheme.Vegetable => new Color(0.36f, 0.74f, 0.36f),
            DishTheme.Fruit => new Color(0.88f, 0.38f, 0.52f),
            DishTheme.Grain => new Color(0.90f, 0.78f, 0.44f),
            DishTheme.Dairy => new Color(0.95f, 0.92f, 0.82f),
            DishTheme.Nut => new Color(0.66f, 0.46f, 0.26f),
            DishTheme.Herb => new Color(0.32f, 0.68f, 0.46f),
            DishTheme.Tonic => new Color(0.46f, 0.82f, 0.76f),
            _ => new Color(0.84f, 0.56f, 0.32f),
        };

        private static DishTheme InferThemeFromFoodId(string id)
        {
            if (id.Contains("boar") || id.Contains("beast") || id.Contains("meat")) return DishTheme.Meat;
            if (id.Contains("fowl") || id.Contains("wing")) return DishTheme.Fowl;
            if (id.Contains("salmon") || id.Contains("bass") || id.Contains("trout")) return DishTheme.Fish;
            if (id.Contains("shrimp") || id.Contains("scallop")) return DishTheme.Seafood;
            if (id.Contains("herb") || id.Contains("powder")) return DishTheme.Herb;
            if (id.Contains("berry") || id.Contains("apple") || id.Contains("grape")) return DishTheme.Fruit;
            if (id.Contains("milk") || id.Contains("cheese")) return DishTheme.Dairy;
            if (id.Contains("egg")) return DishTheme.Egg;
            return DishTheme.Mixed;
        }

        private static ulong HashId(string id)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < id.Length; i++)
            {
                h = (h ^ id[i]) * 1099511628211UL;
            }
            return h == 0 ? 1UL : h;
        }

        private static Mesh Finalize(Builder b, string meshName)
        {
            // PA-06-01: Zero-cost Japanese cel-shading vertex gradient (warm sunlit top lift + cool indigo-violet base contact AO).
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            var pts = b.Part.P;
            for (int i = 0; i < pts.Count; i++)
            {
                float y = pts[i].y;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            float spanY = math.max(0.02f, maxY - minY);

            var data = new SceneryMeshes.MeshData();
            data.EmitFaceted(b.Part, 0, FacetCos, (pos, n, col) =>
            {
                float h = math.saturate((pos.y - minY) / spanY);
                float topLift = math.saturate((n.y - 0.30f) / 0.70f) * math.saturate((h - 0.40f) / 0.60f);
                float baseAo = math.saturate((0.24f - h) / 0.24f);
                float underAo = math.saturate((-n.y - 0.15f) / 0.85f);
                float shadow = math.saturate(baseAo * 0.75f + underAo * 0.65f);
                // PA-18: Warm 45-deg bevel highlight catch on chamfered item rims (+0% GPU cost).
                float bevel = math.smoothstep(0.18f, 0.72f, n.y) * (1f - math.smoothstep(0.86f, 0.99f, n.y));

                // Warm sunlit specular lift on upper facets; cool indigo-violet hue shift on ground/plate contact & undersides.
                float r = col.r * (1f - 0.15f * shadow + 0.06f * bevel) + 0.055f * topLift + 0.028f * bevel;
                float g = col.g * (1f - 0.13f * shadow + 0.04f * bevel) + 0.048f * topLift + 0.018f * bevel;
                float bl = col.b * (1f - 0.06f * shadow + 0.01f * bevel) + 0.032f * topLift + 0.025f * shadow;
                return (n, new Color(math.saturate(r), math.saturate(g), math.saturate(bl), col.a));
            });
            Mesh mesh = data.ToMesh(meshName);
            if (Application.isPlaying && mesh.isReadable)
            {
                mesh.UploadMeshData(true);
            }
            return mesh;
        }

        private sealed class Builder
        {
            public readonly SceneryMeshes.Part Part = new SceneryMeshes.Part();

            public void Tube(float3 a, float3 b, float ra, float rb, int sides, Color c)
            {
                float3 axis = math.normalizesafe(b - a, new float3(0f, 1f, 0f));
                float3 u = math.normalize(math.cross(axis, math.abs(axis.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f)));
                float3 v = math.cross(axis, u);
                int first = Part.P.Count;
                for (int i = 0; i < sides; i++)
                {
                    float ang = i * 2f * math.PI / sides;
                    float3 d = u * math.cos(ang) + v * math.sin(ang);
                    Part.Add(a + d * ra, c, float2.zero);
                    Part.Add(b + d * rb, c, float2.zero);
                }

                int ca = Part.Add(a, c, float2.zero);
                int cb = Part.Add(b, c, float2.zero);
                float3 mid = (a + b) * 0.5f;
                for (int i = 0; i < sides; i++)
                {
                    int i0 = first + i * 2;
                    int i1 = first + ((i + 1) % sides) * 2;
                    Part.Tri(i0, i1, i0 + 1, mid);
                    Part.Tri(i1, i1 + 1, i0 + 1, mid);
                    Part.Tri(ca, i0, i1, mid);
                    Part.Tri(cb, i0 + 1, i1 + 1, mid);
                }
            }

            public void Spike(float3 a, float3 tip, float r, int sides, Color c) => Tube(a, tip, r, r * 0.05f, sides, c);

            public void Gem(float3 centre, float3 axis, float r, float height, Color c)
            {
                float3 n = math.normalizesafe(axis, new float3(0f, 1f, 0f));
                Spike(centre, centre + n * height, r, 6, c);
                // PA-06-01: Cool hue-shifted cel crystal underside instead of muddy grey multiply.
                Color darker = new Color(c.r * 0.72f, c.g * 0.78f, math.saturate(c.b * 0.92f + 0.04f), 1f);
                Spike(centre, centre - n * height * 0.45f, r, 6, darker);
            }

            public void Ring(float3 centre, float3 axis, float radius, float thick, int segs, Color c)
            {
                float3 n = math.normalizesafe(axis, new float3(0f, 1f, 0f));
                float3 u = math.normalize(math.cross(n, math.abs(n.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f)));
                float3 v = math.cross(n, u);
                for (int i = 0; i < segs; i++)
                {
                    float a0 = i * 2f * math.PI / segs;
                    float a1 = (i + 1) * 2f * math.PI / segs;
                    Tube(centre + (u * math.cos(a0) + v * math.sin(a0)) * radius,
                        centre + (u * math.cos(a1) + v * math.sin(a1)) * radius,
                        thick, thick, 4, c);
                }
            }

            public void Bar(float3 a, float3 b, float halfWidth, float halfDepth, float3 normal, Color c)
            {
                float3 axis = math.normalizesafe(b - a, new float3(0f, 1f, 0f));
                float3 n = math.normalizesafe(normal - axis * math.dot(normal, axis), new float3(0f, 0f, 1f));
                float3 w = math.cross(n, axis) * halfWidth;
                float3 d = n * halfDepth;
                int first = Part.P.Count;
                float3[] corners = { a - w - d, a + w - d, a + w + d, a - w + d, b - w - d, b + w - d, b + w + d, b - w + d };
                for (int i = 0; i < corners.Length; i++) Part.Add(corners[i], c, float2.zero);
                float3 mid = (a + b) * 0.5f;
                int[] f = { 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7, 0, 3, 2, 0, 2, 1, 4, 5, 6, 4, 6, 7 };
                for (int i = 0; i < f.Length; i += 3) Part.Tri(first + f[i], first + f[i + 1], first + f[i + 2], mid);
            }

            public void Box(float3 centre, float3 half, Color c, float yaw = 0f, float roll = 0f)
            {
                quaternion q = math.mul(quaternion.RotateY(yaw), quaternion.RotateZ(roll));
                int first = Part.P.Count;
                // PA-18: 1-step Clash top bevel on crate/tray/base boxes within exact bounds.
                if (half.x >= 0.07f && half.y >= 0.035f && half.z >= 0.07f)
                {
                    float bh = math.min(half.y * 0.24f, 0.025f);
                    float bx = math.min(half.x * 0.16f, 0.025f);
                    float bz = math.min(half.z * 0.16f, 0.025f);
                    float shY = half.y - bh;
                    for (int i = 0; i < 8; i++)
                    {
                        bool up = (i & 2) != 0;
                        var corner = new float3(
                            (i & 1) != 0 ? half.x : -half.x,
                            up ? shY : -half.y,
                            (i & 4) != 0 ? half.z : -half.z);
                        Part.Add(centre + math.mul(q, corner), c, float2.zero);
                    }

                    int crown = Part.P.Count;
                    int[] topBits = { 2, 3, 6, 7 };
                    for (int k = 0; k < 4; k++)
                    {
                        int bit = topBits[k];
                        var corner = new float3(
                            (bit & 1) != 0 ? (half.x - bx) : -(half.x - bx),
                            half.y,
                            (bit & 4) != 0 ? (half.z - bz) : -(half.z - bz));
                        Part.Add(centre + math.mul(q, corner), c, float2.zero);
                    }

                    int[][] sideFaces =
                    {
                        new[] { 0, 2, 4, 6 }, new[] { 1, 3, 5, 7 },
                        new[] { 0, 1, 4, 5 },
                        new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 },
                    };
                    foreach (int[] f in sideFaces)
                    {
                        Part.Tri(first + f[0], first + f[1], first + f[2], centre);
                        Part.Tri(first + f[1], first + f[3], first + f[2], centre);
                    }

                    int[][] bevelQuads =
                    {
                        new[] { first + 2, crown + 0, first + 6, crown + 2 },
                        new[] { first + 3, first + 7, crown + 1, crown + 3 },
                        new[] { first + 2, first + 3, crown + 0, crown + 1 },
                        new[] { first + 6, crown + 2, first + 7, crown + 3 },
                        new[] { crown + 0, crown + 1, crown + 2, crown + 3 },
                    };
                    foreach (int[] f in bevelQuads)
                    {
                        Part.Tri(f[0], f[1], f[2], centre);
                        Part.Tri(f[1], f[3], f[2], centre);
                    }
                    return;
                }

                for (int i = 0; i < 8; i++)
                {
                    var corner = new float3(
                        (i & 1) != 0 ? half.x : -half.x,
                        (i & 2) != 0 ? half.y : -half.y,
                        (i & 4) != 0 ? half.z : -half.z);
                    Part.Add(centre + math.mul(q, corner), c, float2.zero);
                }

                int[][] faces =
                {
                    new[] { 0, 2, 4, 6 }, new[] { 1, 3, 5, 7 },
                    new[] { 0, 1, 4, 5 }, new[] { 2, 3, 6, 7 },
                    new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 },
                };
                foreach (int[] f in faces)
                {
                    Part.Tri(first + f[0], first + f[1], first + f[2], centre);
                    Part.Tri(first + f[1], first + f[3], first + f[2], centre);
                }
            }

            public void Ball(float3 centre, float r, Color c) => Ellipsoid(centre, new float3(r), c);

            public void Ellipsoid(float3 centre, float3 radii, Color c)
            {
                SceneryMeshes.Ico ico = SceneryMeshes.Ico.Get(1);
                int first = Part.P.Count;
                foreach (float3 v in ico.Vertices)
                {
                    Part.Add(centre + v * radii, c, float2.zero);
                }

                for (int t = 0; t < ico.Triangles.Length; t += 3)
                {
                    Part.Tri(first + ico.Triangles[t], first + ico.Triangles[t + 1], first + ico.Triangles[t + 2], centre);
                }
            }
        }
    }
}
