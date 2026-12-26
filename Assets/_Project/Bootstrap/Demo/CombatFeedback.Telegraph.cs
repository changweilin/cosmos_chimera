using System.Collections.Generic;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    internal sealed partial class CombatFeedback
    {
        /// <summary>Presentation snapshot of one active move windup ground telegraph (P2-16, combat-feel.md).</summary>
        /// <remarks>Pre: Up is unit-length surface normal; RadiusM &gt; 0; Progress01 in 0..1. Post: immutable. Side effects: none.</remarks>
        internal readonly struct WindupTelegraphSnapshot
        {
            public readonly float3 Center;
            public readonly float3 Up;
            public readonly float RadiusM;
            public readonly float Progress01;
            public readonly bool IsBoss;
            public readonly bool Terrain, Safe;

            public WindupTelegraphSnapshot(float3 center, float3 up, float radiusM, float progress01, bool isBoss, bool terrain = false, bool safe = false)
            {
                Center = center;
                Up = up;
                RadiusM = radiusM;
                Progress01 = progress01;
                IsBoss = isBoss;
                Terrain = terrain;
                Safe = safe;
            }
        }

        private readonly List<FieldVfx> _windupRings = new List<FieldVfx>(8);
        private int _activeWindupCount;

        /// <summary>Number of currently visible windup ground telegraph rings.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        internal int ActiveWindupTelegraphCount => _activeWindupCount;

        /// <summary>Syncs pooled ground warning rings for all currently winding-up hostile moves (presentation only).</summary>
        /// <remarks>
        /// REQ: docs/design/combat-feel.md#BOSS-戰加強 (P2-16).
        /// Pre: main thread; telegraphs may be null or empty.
        /// Post: exactly telegraphs.Count rings are active and aligned tangent to the planet sphere.
        /// Side effects: activates/updates pooled GameObjects and materials; allocates only when pool grows.
        /// </remarks>
        public void SyncWindupTelegraphs(IReadOnlyList<WindupTelegraphSnapshot> telegraphs)
        {
            if (_disposed)
            {
                return;
            }

            int count = telegraphs != null ? telegraphs.Count : 0;
            _activeWindupCount = count;

            while (_windupRings.Count < count)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "CombatWindupTelegraphRing";
                go.transform.SetParent(_parent, false);
                Collider col = go.GetComponent<Collider>();
                if (col != null)
                {
                    UnityEngine.Object.Destroy(col);
                }

                Material mat = CreateTranslucentMaterial(new Color(1f, 0.2f, 0.14f, 0.35f));
                go.GetComponent<Renderer>().sharedMaterial = mat;
                _windupRings.Add(new FieldVfx { Go = go, Material = mat });
            }

            for (int i = 0; i < _windupRings.Count; i++)
            {
                FieldVfx ring = _windupRings[i];
                if (i >= count)
                {
                    if (ring.Go != null && ring.Go.activeSelf)
                    {
                        ring.Go.SetActive(false);
                    }

                    continue;
                }

                WindupTelegraphSnapshot snap = telegraphs[i];
                if (!ring.Go.activeSelf)
                {
                    ring.Go.SetActive(true);
                }

                float p = Mathf.Clamp01(snap.Progress01);
                float diameter = Mathf.Max(0.8f, snap.RadiusM * 2f) * (snap.Terrain ? 1f : Mathf.Lerp(0.55f, 1.0f, p));
                float3 up = math.lengthsq(snap.Up) > 1e-6f ? math.normalize(snap.Up) : new float3(0f, 1f, 0f);
                float3 refAxis = math.abs(up.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f);
                float3 fwd = math.normalize(math.cross(refAxis, up));
                ring.Go.transform.SetPositionAndRotation(
                    new Vector3(snap.Center.x, snap.Center.y, snap.Center.z),
                    quaternion.LookRotationSafe(fwd, up));
                ring.Go.transform.localScale = new Vector3(diameter, snap.IsBoss ? 0.05f : 0.03f, diameter);

                float alpha = Mathf.Lerp(snap.IsBoss ? 0.24f : 0.16f, snap.IsBoss ? 0.62f : 0.45f, p);
                Color col = snap.IsBoss
                    ? new Color(1f, 0.15f, 0.12f, alpha)
                    : new Color(1f, 0.56f, 0.18f, alpha);
                if (ring.Material != null)
                {
                    ring.Material.color = snap.Safe ? new Color(0.2f, 0.85f, 1f, alpha) : col;
                }
            }
        }

        private void DisposeWindupTelegraphs()
        {
            for (int i = 0; i < _windupRings.Count; i++)
            {
                if (_windupRings[i].Go != null)
                {
                    UnityEngine.Object.Destroy(_windupRings[i].Go);
                }

                if (_windupRings[i].Material != null)
                {
                    UnityEngine.Object.Destroy(_windupRings[i].Material);
                }
            }

            _windupRings.Clear();
            _activeWindupCount = 0;
        }
    }
}
