using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;


namespace Cosmimera.Bootstrap.Demo
{
    // REQ: combat-feel.md#地城氛圍 — 擊倒時爆散成屬性粒子，掉落物彈跳噴灑並有落地音. Presentation only.
    internal sealed partial class CombatFeedback
    {
        private sealed class Shard
        {
            public GameObject Go;
            public Renderer Renderer;
            public float3 Pos;
            public float3 Vel;
            public float3 Up;
            public float3 Ground;
            public float3 SpinAxis;
            public float Spin;
            public float Size;
            public float Age;
            public float Life;
            public float Gravity;
            public float Drag;
            public Color Color;
            public bool Bounces;
            public int BouncesLeft;
            public bool LandSfx;
        }


        private const int MaxShardPool = 72;
        private const int BurstShards = 16;
        private const float FadeTailSec = 0.35f;


        private static readonly int ShardBaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ShardLegacyColorId = Shader.PropertyToID("_Color");


        private readonly List<Shard> _shards = new List<Shard>(MaxShardPool);
        private readonly MaterialPropertyBlock _shardMpb = new MaterialPropertyBlock();
        private Material _sharedShardMat;
        private Mesh _shardCrystalMesh;
        private int _shardColorPropId;
        private AudioClip _landClip;


        /// <summary>Knock-out burst: element-coloured shards fly out of the body and fade.</summary>
        /// <remarks>
        /// Pre: not disposed (no-op otherwise); localUp non-zero; radiusM &gt; 0.
        /// Post: up to <see cref="BurstShards"/> pooled shards active.
        /// Side effects: activates or creates pooled primitives; uses UnityEngine.Random (presentation stream).
        /// </remarks>
        public void ShowKnockoutBurst(float3 worldPos, float3 forward, float3 localUp, float radiusM, Color elementColor)
        {
            if (_disposed)
            {
                return;
            }


            float3 up = math.normalizesafe(localUp);
            Tangents(up, forward, out float3 t1, out float3 t2);
            float3 center = worldPos + up * (radiusM * 0.6f);
            for (int i = 0; i < BurstShards; i++)
            {
                float a = (i + Random.value * 0.6f) / BurstShards * math.PI * 2f;
                float lift = Random.Range(-0.2f, 0.9f);
                float3 dir = math.normalize(math.cos(a) * t1 + math.sin(a) * t2 + lift * up);
                // Every third shard is white: reads as the burst's core flash against the element tint.
                Color c = i % 3 == 0 ? Color.Lerp(elementColor, Color.white, 0.7f) : elementColor;
                Spawn(center + dir * (radiusM * 0.3f), dir * Random.Range(3f, 6.5f) * math.max(0.7f, radiusM),
                    up, worldPos, c, math.max(0.08f, radiusM * Random.Range(0.12f, 0.22f)),
                    Random.Range(0.55f, 0.9f), gravity: 2f, drag: 3.2f, bounces: false, landSfx: false);
            }
        }


        /// <summary>Loot spray: gem chips hop out of the knocked-out body, bounce on the ground and fade.</summary>
        /// <remarks>
        /// Pre: not disposed (no-op otherwise); localUp non-zero; pieces &gt;= 1.
        /// Post: min(pieces, 6) pooled shards active; the first one plays the landing SFX on its first bounce.
        /// Side effects: activates or creates pooled primitives; uses UnityEngine.Random (presentation stream).
        /// </remarks>
        public void ShowLootSpray(float3 worldPos, float3 forward, float3 localUp, float radiusM, int pieces, Color tint)
        {
            if (_disposed || pieces < 1)
            {
                return;
            }


            float3 up = math.normalizesafe(localUp);
            Tangents(up, forward, out float3 t1, out float3 t2);
            int n = math.min(pieces, 6);
            float phase = Random.value * math.PI * 2f;
            for (int i = 0; i < n; i++)
            {
                float a = phase + i / (float)n * math.PI * 2f + Random.Range(-0.3f, 0.3f);
                float3 side = math.cos(a) * t1 + math.sin(a) * t2;
                float3 vel = side * Random.Range(1.6f, 3.2f) + up * Random.Range(4.5f, 6f);
                Spawn(worldPos + up * (radiusM * 0.9f), vel, up, worldPos, Color.Lerp(tint, Color.white, i % 2 * 0.35f),
                    0.16f, 1.9f, gravity: 14f, drag: 0.2f, bounces: true, landSfx: i == 0);
            }
        }


        private void UpdateShards(float dt)
        {
            for (int i = 0; i < _shards.Count; i++)
            {
                Shard s = _shards[i];
                if (!s.Go.activeSelf)
                {
                    continue;
                }


                s.Age += dt;
                if (s.Age >= s.Life)
                {
                    s.Go.SetActive(false);
                    continue;
                }


                s.Vel -= s.Up * (s.Gravity * dt);
                s.Vel *= math.max(0f, 1f - s.Drag * dt);
                s.Pos += s.Vel * dt;
                if (s.Bounces)
                {
                    // Tangent plane at the knock-out point: the spray stays within ~2 m, where the planet's curvature
                    // (R >= 320 m) drops the ground by under 1 cm, so a plane is enough.
                    float h = math.dot(s.Pos - s.Ground, s.Up);
                    float vn = math.dot(s.Vel, s.Up);
                    if (h < 0f && vn < 0f)
                    {
                        s.Pos -= s.Up * h;
                        if (s.BouncesLeft > 0)
                        {
                            s.BouncesLeft--;
                            s.Vel = (s.Vel - s.Up * vn) * 0.7f - s.Up * (vn * 0.45f);
                            s.Spin *= 0.6f;
                            if (s.LandSfx)
                            {
                                s.LandSfx = false;
                                Play(_landClip, 0.4f);
                            }
                        }
                        else
                        {
                            s.Vel = float3.zero;
                            s.Spin = 0f;
                            s.Gravity = 0f;
                        }
                    }
                }


                float left = s.Life - s.Age;
                float fade = left < FadeTailSec ? left / FadeTailSec : 1f;
                Transform t = s.Go.transform;
                t.position = (Vector3)s.Pos;
                t.rotation = Quaternion.AngleAxis(s.Spin * s.Age, (Vector3)s.SpinAxis) *
                    Quaternion.LookRotation((Vector3)s.Up);
                t.localScale = Vector3.one * (s.Size * (s.Bounces ? 1f : math.lerp(1f, 0.35f, s.Age / s.Life)));
                // PA-06-06: 2-phase cel flash (0.08s white-hot burst core -> vibrant element -> cool-shifted fade tail).
                float flash = math.saturate(1f - s.Age / 0.08f);
                Color c = Color.Lerp(s.Color, Color.white, flash * 0.62f);
                if (fade < 1f)
                {
                    float cool = (1f - fade) * 0.25f;
                    c.r *= 1f - cool;
                    c.g *= 1f - cool * 0.6f;
                    c.b = math.saturate(c.b + cool * 0.18f);
                }
                c.a *= fade;
                ApplyShardColor(s.Renderer, c);
            }
        }


        private void Spawn(float3 pos, float3 vel, float3 up, float3 ground, Color color, float size, float life,
            float gravity, float drag, bool bounces, bool landSfx)
        {
            Shard slot = null;
            for (int i = 0; i < _shards.Count; i++)
            {
                if (!_shards[i].Go.activeSelf)
                {
                    slot = _shards[i];
                    break;
                }
            }


            if (slot == null)
            {
                if (_shards.Count >= MaxShardPool)
                {
                    return;
                }


                EnsureShardAssets();
                var go = new GameObject("CombatShardVfx");
                go.transform.SetParent(_parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = _shardCrystalMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _sharedShardMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                slot = new Shard { Go = go, Renderer = mr };
                _shards.Add(slot);
            }


            _landClip ??= BuildChimeClip("SfxLootLand", 0.09f, 1318.5f, 1760f);
            slot.Pos = pos;
            slot.Vel = vel;
            slot.Up = up;
            slot.Ground = ground;
            slot.SpinAxis = Random.onUnitSphere;
            slot.Spin = Random.Range(240f, 720f);
            slot.Size = size;
            slot.Age = 0f;
            slot.Life = life;
            slot.Gravity = gravity;
            slot.Drag = drag;
            slot.Color = color;
            slot.Bounces = bounces;
            slot.BouncesLeft = 2;
            slot.LandSfx = landSfx;
            slot.Go.transform.position = (Vector3)pos;
            slot.Go.transform.localScale = Vector3.one * size;
            ApplyShardColor(slot.Renderer, Color.Lerp(color, Color.white, 0.62f));
            slot.Go.SetActive(true);
        }


        private void DisposeShards()
        {
            for (int i = 0; i < _shards.Count; i++)
            {
                if (_shards[i].Go != null)
                {
                    Object.Destroy(_shards[i].Go);
                }


            }


            _shards.Clear();
            if (_sharedShardMat != null)
            {
                Object.Destroy(_sharedShardMat);
                _sharedShardMat = null;
            }
            if (_shardCrystalMesh != null)
            {
                Object.Destroy(_shardCrystalMesh);
                _shardCrystalMesh = null;
            }
            DestroyClip(_landClip);
            _landClip = null;
        }


        private void EnsureShardAssets()
        {
            if (_sharedShardMat == null)
            {
                _sharedShardMat = CreateTranslucentMaterial(Color.white);
                _sharedShardMat.enableInstancing = true;
                _shardColorPropId = _sharedShardMat.HasProperty(ShardBaseColorId)
                    ? ShardBaseColorId
                    : ShardLegacyColorId;
            }


            if (_shardCrystalMesh == null)
            {
                // PA-06-06 + PA-21: 14-vertex, 24-triangle asymmetric 1-tier beveled sculpted rock/crystal chunk
                // with warm sunlit crown/shoulder facets and cool slate-indigo underside AO (zero extra Draw Calls).
                var mesh = new Mesh { name = "CombatSculptedRockShard" };
                mesh.vertices = new[]
                {
                    new Vector3( 0.06f,  0.56f,  0.04f), // 0 asymmetric top crown
                    new Vector3( 0.48f,  0.30f,  0.08f), // 1 upper 1-tier bevel shoulder
                    new Vector3( 0.22f,  0.34f,  0.46f), // 2
                    new Vector3(-0.34f,  0.26f,  0.38f), // 3
                    new Vector3(-0.52f,  0.24f, -0.10f), // 4
                    new Vector3(-0.18f,  0.32f, -0.44f), // 5
                    new Vector3( 0.34f,  0.22f, -0.36f), // 6
                    new Vector3( 0.44f, -0.20f,  0.14f), // 7 lower 1-tier bevel belly
                    new Vector3( 0.16f, -0.26f,  0.42f), // 8
                    new Vector3(-0.38f, -0.22f,  0.32f), // 9
                    new Vector3(-0.46f, -0.28f, -0.16f), // 10
                    new Vector3(-0.14f, -0.18f, -0.42f), // 11
                    new Vector3( 0.30f, -0.24f, -0.32f), // 12
                    new Vector3(-0.05f, -0.50f, -0.04f), // 13 asymmetric bottom keel
                };
                mesh.colors = new[]
                {
                    new Color(1.00f, 0.98f, 0.91f, 1f), // warm sunlit top crown
                    new Color(0.98f, 0.95f, 0.88f, 1f),
                    new Color(1.00f, 0.96f, 0.89f, 1f),
                    new Color(0.92f, 0.93f, 0.94f, 1f),
                    new Color(0.90f, 0.92f, 0.96f, 1f),
                    new Color(0.96f, 0.95f, 0.90f, 1f),
                    new Color(0.94f, 0.92f, 0.88f, 1f),
                    new Color(0.68f, 0.76f, 0.90f, 1f), // cool underside bevel shadow
                    new Color(0.70f, 0.78f, 0.92f, 1f),
                    new Color(0.64f, 0.73f, 0.89f, 1f),
                    new Color(0.62f, 0.71f, 0.88f, 1f),
                    new Color(0.66f, 0.75f, 0.90f, 1f),
                    new Color(0.65f, 0.74f, 0.89f, 1f),
                    new Color(0.54f, 0.63f, 0.82f, 1f), // deep cool indigo-slate keel
                };
                mesh.triangles = new[]
                {
                    0, 2, 1,   0, 3, 2,   0, 4, 3,   0, 5, 4,   0, 6, 5,   0, 1, 6,
                    1, 2, 8,   1, 8, 7,   2, 3, 9,   2, 9, 8,   3, 4, 10,  3, 10, 9,
                    4, 5, 11,  4, 11, 10, 5, 6, 12,  5, 12, 11, 6, 1, 7,   6, 7, 12,
                    13, 7, 8,  13, 8, 9,  13, 9, 10, 13, 10, 11, 13, 11, 12, 13, 12, 7,
                };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                if (Application.isPlaying)
                {
                    mesh.UploadMeshData(true);
                }
                _shardCrystalMesh = mesh;
            }
        }


        private void ApplyShardColor(Renderer renderer, Color color)
        {
            if (renderer == null) return;
            _shardMpb.SetColor(_shardColorPropId, color);
            renderer.SetPropertyBlock(_shardMpb);
        }


        // Tangent basis from the caller's facing, not a world axis: on the sphere no fixed axis is "sideways".
        private static void Tangents(float3 up, float3 forward, out float3 t1, out float3 t2)
        {
            t1 = forward - up * math.dot(forward, up);
            t1 = math.lengthsq(t1) > 1e-6f ? math.normalize(t1) : math.normalize(math.cross(up, new float3(0.6f, 0.48f, 0.64f)));
            t2 = math.cross(up, t1);
        }
    }
}