using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Food;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/planet-world.md#作物田 (P3-21, Q-W68–Q-W71).
    public sealed partial class RunSession
    {
        private CropFieldView _cropView;

        // One harvest per field per run (Q-W71), by hand or by a knockdown, whichever comes first.
        private readonly HashSet<int> _harvestedCropFields = new HashSet<int>();

        /// <summary>The Food ingredient a field of <paramref name="kind"/> yields, or null (tobacco, camphor: Q-W70).</summary>
        /// <remarks>Pre: kind defined. Post: an ingredient id in FoodCatalog.CreateDefault, or null. Side effects: none.</remarks>
        internal static string CropIngredientId(CropKind kind) => kind switch
        {
            CropKind.Rice => "ing_paddy_rice",
            CropKind.Wheat => "ing_sun_wheat",
            CropKind.SugarCane => "ing_cane_sugar",
            CropKind.Maize => "ing_field_maize",
            CropKind.Tea => "ing_tea_leaf",
            CropKind.Cacao => "ing_cacao_bean",
            CropKind.Coffee => "ing_coffee_bean",
            CropKind.Grape => "ing_vine_grape",
            CropKind.Apple => "ing_orchard_apple",
            CropKind.Olive => "ing_olive",
            _ => null,
        };

        // REQ: planet-world.md#作物田 (Q-W72) — the wild crop pool a wild field adds one roll of: the harvest_crops
        // grains, tubers and oil crops (field-utilities.md) that no crop field grows on its own, plus wheat.
        private static readonly string[] WildCropIngredientIds = { "ing_sun_wheat", "ing_golden_oilseed", "ing_wild_root" };
        private IngredientSpec[] _wildCropPool;

        private IReadOnlyList<IngredientSpec> WildCropPool()
        {
            if (_wildCropPool != null) return _wildCropPool;
            var pool = new IngredientSpec[WildCropIngredientIds.Length];
            for (int i = 0; i < pool.Length; i++)
            {
                bool known = _foodCatalog.TryGetIngredient(WildCropIngredientIds[i], out pool[i]);
                Contract.Requires(known, "wild crop ingredient missing from the food catalog: " + WildCropIngredientIds[i]);
            }

            _wildCropPool = pool;
            return _wildCropPool;
        }

        private void BuildCropView(in PlanetConfig config, System.Func<float3, float> groundAltitude, Shader sceneryShader)
        {
            if (_layout == null || _layout.CropFields.Count == 0 || sceneryShader == null) return;
            var root = new GameObject("CropFields");
            root.transform.SetParent(transform, false);
            _cropView = root.AddComponent<CropFieldView>();
            _cropView.Configure(config, _layout.CropFields, groundAltitude, sceneryShader, _setup.AssetOverrides);
        }

        private int NearbyCropField()
        {
            if (_worldObjects == null) return -1;
            float3 direction = _rig.Config.ToDirection(PlayerPosition());
            return _worldObjects.NearestCropField(direction, Encounter.InteractRadiusM);
        }

        private IngredientSpec CropIngredient(int field)
        {
            string id = CropIngredientId(_layout.CropFields[field].Kind);
            return id != null && _foodCatalog.TryGetIngredient(id, out IngredientSpec spec) ? spec : null;
        }

        // The journal's HarvestCrops / ForageBerries row next to a field: harvest that field's own crop instead of the
        // generic pool. False when the method does not apply to the nearby field, so the generic row draws as before.
        private bool DrawFieldHarvest(AdventurePanel ui, FoodAcquisitionMethod method, in GatheringContext environment)
        {
            int field = NearbyCropField();
            if (field < 0) return false;
            bool orchard = _layout.CropFields[field].Form == CropForm.Orchard;
            if (method != FoodAcquisitionMethod.HarvestCrops && !(orchard && method == FoodAcquisitionMethod.ForageBerries))
                return false;

            string crop = _copy.Ui("ui.object.crop_" + WorldObjects.CropKey(_layout.CropFields[field].Kind));
            ui.Label(_copy.Ui("gather." + method) + " · " + _copy.Ui("ui.skills.crop_field").Replace("{crop}", crop));
            bool done = _harvestedCropFields.Contains(field);
            if (ui.Button(_copy.Ui("ui.skills.use"), !done))
            {
                IReadOnlyList<IngredientSpec> wildPool = _layout.CropFields[field].Settlement < 0 ? WildCropPool() : null;
                GatheringRefusalReason refusal = FoodGatheringRules.TryHarvestField(method, orchard, CropIngredient(field),
                    environment, _foodInventory, ref _foodRng, _gathered, wildPool);
                if (refusal == GatheringRefusalReason.None) _harvestedCropFields.Add(field);
                ui.Message = refusal == GatheringRefusalReason.None ? GatheredMessage() : _copy.Ui("gather.reason." + refusal);
                GUIUtility.ExitGUI();
            }

            if (done) ui.Label(_copy.Ui("ui.skills.field_harvested"));
            return true;
        }

        // REQ: planet-world.md#作物田 (Q-W71) — a move that knocks a crop down with a harvesting caster harvests the
        // field, as one by hand would: one unit of its crop, once per field.
        private void HarvestCropKnockdown(in ObjectEvent ev)
        {
            int field = _worldObjects.CropFieldOf(ev.ObjectId);
            if (field < 0 || !_harvestedCropFields.Add(field)) return;
            IngredientSpec crop = CropIngredient(field);
            if (crop == null) return;
            _foodInventory.AddIngredient(crop.Id, 1);
            Toast(_copy.Ui("ui.skills.gathered") + " " + _copy.Ui(crop.Id) + " ×1");
        }
    }
}
