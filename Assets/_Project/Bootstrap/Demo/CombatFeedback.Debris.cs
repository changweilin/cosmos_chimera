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
            public Material Material;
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

        private readonly List<Shard> _shards = new List<Shard>(MaxShardPool);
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
                Color c = s.Color;
                c.a *= fade;
                SetMaterialColor(s.Material, c);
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

                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "CombatShardVfx";
                go.transform.SetParent(_parent, false);
                Object.Destroy(go.GetComponent<Collider>());
                Material mat = CreateTranslucentMaterial(color);
                go.GetComponent<Renderer>().sharedMaterial = mat;
                slot = new Shard { Go = go, Material = mat };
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
            SetMaterialColor(slot.Material, color);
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

                if (_shards[i].Material != null)
                {
                    Object.Destroy(_shards[i].Material);
                }
            }

            _shards.Clear();
            DestroyClip(_landClip);
            _landClip = null;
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
