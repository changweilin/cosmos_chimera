using System.Collections;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class Phase3CompletionPlayModeTests
    {
        [UnityTest]
        public IEnumerator P3_07_TreasureChests_plan_and_build_valid_destructible_views()
        {
            var config = new PlanetConfig(640f, float3.zero);
            AdvancedTerrainSpec spec = AdvancedTerrains.All[0];
            RoomDungeon dungeon = RoomDungeonPlanner.Generate(42UL, spec.Id, spec.MinSize,
                new[] { "affix_frenzy", "affix_fire_surge" });
            RoomDungeonGeometry geometry = RoomDungeonGeometry.Build(dungeon, config.Radius, new float3(0f, 1f, 0f));

            List<DungeonProp> chests = DungeonDressing.PlanTreasureChests(geometry);
            int treasureRooms = 0;
            for (int r = 0; r < dungeon.Rooms.Count; r++)
            {
                if (dungeon.Rooms[r].Role == DungeonRoomRole.Treasure) treasureRooms++;
            }

            Assert.That(chests.Count, Is.EqualTo(treasureRooms));
            var parent = new GameObject("TreasureChestTestRoot");
            var owned = new List<Object>();
            Mesh chestMesh = DungeonDressing.BuildTreasureChest();
            owned.Add(chestMesh);
            Assert.That(chestMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(chestMesh.subMeshCount, Is.EqualTo(DungeonDressing.SubCount));

            Material[] mats = new Material[DungeonDressing.SubCount];
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            for (int i = 0; i < mats.Length; i++)
            {
                mats[i] = new Material(shader);
                owned.Add(mats[i]);
            }

            foreach (DungeonProp chest in chests)
            {
                Assert.That(chest.Kind, Is.EqualTo(DungeonPropKind.TreasureChest));
                Assert.That(chest.NameKey, Is.EqualTo(DungeonProp.TreasureChestNameKey));
                GameObject go = DungeonDressing.BuildPropView(chest, geometry, config, _ => 0f, parent.transform,
                    null, mats, null, null, owned, chestMesh);
                Assert.That(go.GetComponent<BoxCollider>(), Is.Not.Null);
                Assert.That(go.GetComponentInChildren<MeshFilter>().sharedMesh, Is.EqualTo(chestMesh));
            }

            yield return null;
            Object.Destroy(parent);
            foreach (Object o in owned)
            {
                if (o != null) Object.Destroy(o);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator P3_30_DungeonAudioDirector_activates_ambience_reverb_footsteps_and_stings()
        {
            var host = new GameObject("DungeonAudioTestHost");
            var camGo = new GameObject("TestCam");
            Camera cam = camGo.AddComponent<Camera>();
            var sunGo = new GameObject("TestSun");
            Light sun = sunGo.AddComponent<Light>();
            var playerGo = new GameObject("TestPlayer");
            playerGo.transform.position = new Vector3(0f, 640f, 0f);

            DungeonAtmosphere atmo = host.AddComponent<DungeonAtmosphere>();
            atmo.Configure(cam, sun, playerGo.transform, DungeonMood.For("crypt"));
            DungeonAudioDirector audio = host.AddComponent<DungeonAudioDirector>();
            audio.Configure(playerGo.transform, atmo);

            atmo.SetInside(true);
            float waited = 0f;
            while (atmo.Weight < 0.8f && waited < 2f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.That(audio.ReverbActive, Is.True);
            Assert.That(audio.IsAmbientPlaying, Is.True);

            audio.OnRoomEntered(DungeonRoomRole.Elite);
            audio.OnRoomEntered(DungeonRoomRole.Boss);
            Assert.That(audio.EliteStingCount, Is.EqualTo(1));
            Assert.That(audio.BossStingCount, Is.EqualTo(1));

            // Walk 4 m in small steps to trigger at least one reverberant footstep echo.
            for (int step = 0; step < 5; step++)
            {
                playerGo.transform.position += new Vector3(0.8f, 0f, 0f);
                yield return null;
            }

            Assert.That(audio.FootstepEchoCount, Is.GreaterThanOrEqualTo(1));

            Object.Destroy(host);
            Object.Destroy(camGo);
            Object.Destroy(sunGo);
            Object.Destroy(playerGo);
            yield return null;
        }

        [UnityTest]
        public IEnumerator P3_17_FieldSpecimenView_ResolveBodyOverlap_pushes_player_out_of_vehicle()
        {
            var viewGo = new GameObject("VehicleOverlapTestView");
            FieldSpecimenView view = viewGo.AddComponent<FieldSpecimenView>();
            var config = new PlanetConfig(640f, float3.zero);
            var (plan, layout, _) = PopulaceViewTests.Make(7UL);
            List<FieldSpecimen> items = FieldSpecimen.Generate(config, layout, plan, "verdant_planet",
                7UL, _ => 4f, _ => true, _ => false);

            int vehicleIdx = -1;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Solid && items[i].Form >= FieldForm.Wagon && items[i].Form <= FieldForm.SteamCar)
                {
                    vehicleIdx = i;
                    break;
                }
            }

            Assert.That(vehicleIdx, Is.GreaterThanOrEqualTo(0), "expected a moving solid vehicle");
            Shader shader = Shader.Find("Cosmimera/ToonScenery") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            view.Configure(items, shader, null);
            items[vehicleIdx].Step(1000);
            view.Sync(1000);

            Vector3 vehiclePos = view.Root(vehicleIdx).transform.position;
            var playerGo = new GameObject("OverlapPlayer");
            playerGo.transform.position = vehiclePos;
            playerGo.transform.rotation = Quaternion.FromToRotation(Vector3.up, vehiclePos.normalized);
            CapsuleCollider cap = playerGo.AddComponent<CapsuleCollider>();
            cap.radius = 0.4f;
            cap.height = 1.6f;
            cap.center = new Vector3(0f, 0.8f, 0f);

            Physics.SyncTransforms();
            yield return null;

            bool resolved = view.ResolveBodyOverlap(playerGo.transform, cap);
            Assert.That(resolved, Is.True);
            float movedDist = Vector3.Distance(playerGo.transform.position, vehiclePos);
            Assert.That(movedDist, Is.GreaterThan(0.1f));
            // Must push laterally along the sphere tangent, never down into the planet.
            Assert.That(playerGo.transform.position.magnitude, Is.GreaterThanOrEqualTo(vehiclePos.magnitude - 0.05f));

            Object.Destroy(viewGo);
            Object.Destroy(playerGo);
            yield return null;
        }
    }
}
