using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Pooled runtime player for imported move VFX FBX assets indexed by <see cref="MoveVfxTable"/>.
    /// Aligns each effect onto the spherical planet tangent frame, applies carrier + Plus Move scaling,
    /// and drives its <see cref="AnimationClip"/> deterministically with <see cref="PlayableGraph"/>.
    /// </summary>
    /// <remarks>
    /// Pre: parent non-null; main thread.
    /// Post: zero per-frame Update allocations; all pooled graphs and GameObjects destroyed on Dispose.
    /// Side effects: creates a child MoveVfxRoot GameObject and pooled VFX instances.
    /// </remarks>
    internal sealed class MoveVfxPlayer : IDisposable
    {
        private const int MaxInstances = 16;

        private sealed class Slot
        {
            public string MoveId;
            public GameObject Go;
            public PlayableGraph Graph;
            public AnimationClipPlayable Playable;
            public bool HasGraph;
            public bool AcquiredFromStream;
            public float Age;
            public float Duration;
            public bool Active;
        }

        private readonly Transform _root;
        private readonly MoveVfxTable _table;
        private readonly OnDemandAssetLoader _streamingLoader;
        private readonly List<Slot> _pool = new List<Slot>(MaxInstances);
        private bool _disposed;

        /// <summary>Creates a pooled move VFX player under <paramref name="parent"/> with optional on-demand streaming loader.</summary>
        /// <remarks>Pre: parent != null. Post: ready to play VFX entries from <paramref name="table"/> or <paramref name="streamingLoader"/>. Side effects: creates MoveVfxRoot.</remarks>
        public MoveVfxPlayer(Transform parent, MoveVfxTable table, OnDemandAssetLoader streamingLoader = null)
        {
            Contract.Requires(parent != null, "parent transform required");
            _table = table;
            _streamingLoader = streamingLoader;
            var rootGo = new GameObject("MoveVfxRoot");
            rootGo.transform.SetParent(parent, false);
            _root = rootGo.transform;
        }

        /// <summary>Number of currently active playing move VFX instances.</summary>
        /// <remarks>Pre: none. Post: 0..MaxInstances. Side effects: none.</remarks>
        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _pool.Count; i++)
                {
                    if (_pool[i].Active)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>
        /// Attempts to spawn or reuse a pooled FBX VFX for <paramref name="moveId"/> at <paramref name="casterPos"/>.
        /// </summary>
        /// <remarks>
        /// Pre: main thread.
        /// Post: returns true iff <paramref name="moveId"/> is registered in the table and playback started.
        /// Side effects: activates/instantiates a pooled VFX object and starts its PlayableGraph.
        /// </remarks>
        public bool TryPlay(
            string moveId,
            float3 casterPos,
            float3 forward,
            float3 localUp,
            CreatureSizeClass? casterSize,
            bool isPlusMove = false)
        {
            if (_disposed || string.IsNullOrEmpty(moveId))
            {
                return false;
            }

            MoveVfxEntry entry = default;
            bool acquiredFromStream = false;
            bool found = _table != null && _table.TryFind(moveId, out entry) && entry.prefab != null;
            if (!found && _streamingLoader != null)
            {
                acquiredFromStream = _streamingLoader.TryAcquireMoveVfx(moveId, out entry);
                found = acquiredFromStream && entry.prefab != null;
            }

            if (!found)
            {
                return false;
            }

            Slot slot = AcquireSlot(moveId, entry, acquiredFromStream);
            Vector3 up = math.lengthsq(localUp) > 1e-6f ? (Vector3)math.normalize(localUp) : Vector3.up;
            Vector3 fwd = (Vector3)forward;
            fwd -= up * Vector3.Dot(fwd, up);
            if (fwd.sqrMagnitude <= 1e-6f)
            {
                fwd = Mathf.Abs(up.x) < 0.9f
                    ? Vector3.Cross(up, Vector3.right).normalized
                    : Vector3.Cross(up, Vector3.up).normalized;
            }
            else
            {
                fwd.Normalize();
            }

            float scale = MoveVfxTable.CarrierScaleFor(entry, casterSize) * (isPlusMove ? 1.2f : 1f);
            // Why: Forge VFX FBXs were authored along Blender +X, which exports to Unity local -X under axis_forward=-Z;
            // +90 deg around local up rotates local -X onto world forward (+Z).
            Quaternion aligned = Quaternion.LookRotation(fwd, up) * Quaternion.Euler(0f, 90f, 0f);
            slot.Go.transform.SetPositionAndRotation((Vector3)casterPos, aligned);
            slot.Go.transform.localScale = Vector3.one * scale;
            slot.Age = 0f;
            slot.Duration = entry.durationSec > 0.05f ? entry.durationSec : (entry.clip != null && entry.clip.length > 0.05f ? entry.clip.length : 1.8f);
            slot.Active = true;
            slot.Go.SetActive(true);

            if (slot.HasGraph && slot.Graph.IsValid())
            {
                slot.Playable.SetTime(0d);
                slot.Graph.Evaluate(0f);
            }

            return true;
        }

        /// <summary>Advances all active VFX clips by <paramref name="dt"/> seconds and deactivates finished instances.</summary>
        /// <remarks>Pre: dt &gt;= 0. Post: expired slots deactivated. Side effects: evaluates PlayableGraphs and toggles GameObjects.</remarks>
        public void Update(float dt)
        {
            if (_disposed || dt < 0f)
            {
                return;
            }

            for (int i = 0; i < _pool.Count; i++)
            {
                Slot slot = _pool[i];
                if (!slot.Active)
                {
                    continue;
                }

                slot.Age += dt;
                if (slot.Age >= slot.Duration)
                {
                    slot.Active = false;
                    if (slot.Go != null)
                    {
                        slot.Go.SetActive(false);
                    }

                    continue;
                }

                if (slot.HasGraph && slot.Graph.IsValid())
                {
                    slot.Playable.SetTime(slot.Age);
                    slot.Graph.Evaluate(0f);
                }
            }
        }

        /// <summary>Destroys all pooled PlayableGraphs, VFX GameObjects, and the pool root.</summary>
        /// <remarks>Pre: main thread. Post: disposed; subsequent calls are no-ops. Side effects: Unity Destroy calls.</remarks>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            for (int i = 0; i < _pool.Count; i++)
            {
                DestroySlot(_pool[i]);
            }

            _pool.Clear();
            if (_root != null)
            {
                Object.Destroy(_root.gameObject);
            }
        }

        private Slot AcquireSlot(string moveId, in MoveVfxEntry entry, bool acquiredFromStream)
        {
            // 1. Prefer an inactive slot already instantiated for the same moveId.
            for (int i = 0; i < _pool.Count; i++)
            {
                if (!_pool[i].Active && string.Equals(_pool[i].MoveId, moveId, StringComparison.Ordinal))
                {
                    if (acquiredFromStream)
                    {
                        // Existing slot already holds the stream ref; drop the duplicate acquisition.
                        _streamingLoader?.ReleaseMoveVfx(moveId);
                    }
                    return _pool[i];
                }
            }

            // 2. Grow pool up to MaxInstances.
            if (_pool.Count < MaxInstances)
            {
                Slot created = CreateSlot(moveId, entry, acquiredFromStream);
                _pool.Add(created);
                return created;
            }

            // 3. Reuse any inactive slot (or oldest active slot if all are busy).
            int recycleIdx = -1;
            float maxAge = -1f;
            for (int i = 0; i < _pool.Count; i++)
            {
                if (!_pool[i].Active)
                {
                    recycleIdx = i;
                    break;
                }

                if (_pool[i].Age > maxAge)
                {
                    maxAge = _pool[i].Age;
                    recycleIdx = i;
                }
            }

            if (recycleIdx < 0)
            {
                recycleIdx = 0;
            }

            Slot existing = _pool[recycleIdx];
            if (string.Equals(existing.MoveId, moveId, StringComparison.Ordinal) && existing.Go != null)
            {
                if (acquiredFromStream)
                {
                    _streamingLoader?.ReleaseMoveVfx(moveId);
                }
                return existing;
            }

            DestroySlot(existing);
            Slot replacement = CreateSlot(moveId, entry, acquiredFromStream);
            _pool[recycleIdx] = replacement;
            return replacement;
        }

        private Slot CreateSlot(string moveId, in MoveVfxEntry entry, bool acquiredFromStream)
        {
            // Wrap under an anchor so FBX root translation/rotation curves stay local to casterPos instead of snapping to world origin.
            var anchor = new GameObject("MoveVfx_" + moveId);
            anchor.transform.SetParent(_root, false);

            GameObject model = Object.Instantiate(entry.prefab, anchor.transform, false);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            StripNonVisualComponents(model);

            var slot = new Slot
            {
                MoveId = moveId,
                Go = anchor,
                AcquiredFromStream = acquiredFromStream,
            };

            if (entry.clip != null)
            {
                Animator anim = model.GetComponentInChildren<Animator>(true);
                if (anim == null)
                {
                    anim = model.AddComponent<Animator>();
                }

                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.applyRootMotion = false;

                slot.Graph = PlayableGraph.Create("MoveVfx_" + moveId);
                slot.Graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                slot.Playable = AnimationClipPlayable.Create(slot.Graph, entry.clip);
                var output = AnimationPlayableOutput.Create(slot.Graph, "VfxAnim", anim);
                output.SetSourcePlayable(slot.Playable);
                slot.HasGraph = true;
            }

            return slot;
        }

        private void DestroySlot(Slot slot)
        {
            if (slot == null)
            {
                return;
            }

            if (slot.HasGraph && slot.Graph.IsValid())
            {
                slot.Graph.Destroy();
                slot.HasGraph = false;
            }

            if (slot.Go != null)
            {
                Object.Destroy(slot.Go);
                slot.Go = null;
            }

            if (slot.AcquiredFromStream && !string.IsNullOrEmpty(slot.MoveId))
            {
                slot.AcquiredFromStream = false;
                _streamingLoader?.ReleaseMoveVfx(slot.MoveId);
            }
        }

        private static void StripNonVisualComponents(GameObject go)
        {
            foreach (Collider col in go.GetComponentsInChildren<Collider>(true))
            {
                Object.Destroy(col);
            }

            foreach (Camera cam in go.GetComponentsInChildren<Camera>(true))
            {
                Object.Destroy(cam);
            }

            foreach (Light light in go.GetComponentsInChildren<Light>(true))
            {
                Object.Destroy(light);
            }
        }
    }
}
