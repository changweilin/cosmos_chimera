using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private static readonly int FollowerAnimSpeedHash = Animator.StringToHash("Speed");

        private Shader _followerToonShader;
        private GameObject _followerViewRoot;
        private ResidentStride _followerViewStride;
        private Animator _followerViewAnimator;
        private bool _followerAnimHasSpeed;
        private string _followerDisplayedCharId;
        private float3 _followerLastWorldPos;
        private bool _followerPosInitialized;
        private readonly List<UnityEngine.Object> _followerViewOwned = new List<UnityEngine.Object>(8);

        internal GameObject FollowerViewRootForTests => _followerViewRoot;
        internal string FollowerDisplayedCharacterIdForTests => _followerDisplayedCharId;

        private void ConfigureCharacterFollowerView(Shader toonShader)
        {
            _followerToonShader = toonShader;
            DisposeCharacterFollowerView();
            SyncCharacterFollowerView();
        }

        // REQ: docs/design/combat.md#角色追隨者與雙打 — persistent 3D humanoid follower on the planet sphere.
        private void SyncCharacterFollowerView()
        {
            if (_encounter == null || !_encounter.HasCharacterFollower || _rig == null)
            {
                if (_followerViewRoot != null && _followerViewRoot.activeSelf)
                {
                    _followerViewRoot.SetActive(false);
                }

                return;
            }

            string desiredCharId = _encounter.ActiveLeadRole == DualLeadRole.Follower
                ? (!string.IsNullOrEmpty(_setup.PlayerCharacterId) ? _setup.PlayerCharacterId : "ye_chengxi")
                : _encounter.FollowerCharacterId;
            if (string.IsNullOrEmpty(desiredCharId))
            {
                desiredCharId = "ye_chengxi";
            }

            if (_followerViewRoot == null || !string.Equals(_followerDisplayedCharId, desiredCharId, StringComparison.Ordinal))
            {
                RebuildCharacterFollowerView(desiredCharId);
            }

            if (_followerViewRoot == null)
            {
                return;
            }

            if (!_followerViewRoot.activeSelf)
            {
                _followerViewRoot.SetActive(true);
                _followerPosInitialized = false;
            }

            float3 rawPos = _encounter.FollowerWorldPosition;
            if (math.lengthsq(rawPos) <= 1e-6f)
            {
                rawPos = PlayerPosition();
            }

            float3 up = _rig.Config.ToDirection(rawPos);
            float groundAlt = _surface != null ? _surface.GroundAltitude(up) : 0f;
            float3 worldPos = _rig.Config.ToWorld(up, groundAlt - 0.03f);

            float3 fwd = _encounter.FollowerWorldForward;
            fwd -= math.dot(fwd, up) * up;
            if (math.lengthsq(fwd) <= 1e-6f)
            {
                float3 refAxis = math.abs(up.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f);
                fwd = math.normalize(math.cross(refAxis, up));
            }
            else
            {
                fwd = math.normalize(fwd);
            }

            _followerViewRoot.transform.SetPositionAndRotation(
                new Vector3(worldPos.x, worldPos.y, worldPos.z),
                quaternion.LookRotationSafe(fwd, up));

            float dt = Time.deltaTime;
            float speedMps = _followerPosInitialized && dt > 1e-5f
                ? math.distance(_followerLastWorldPos, worldPos) / dt
                : 0f;
            _followerLastWorldPos = worldPos;
            _followerPosInitialized = true;

            _followerViewStride?.Tick(speedMps, dt, true);
            if (_followerViewAnimator != null && _followerAnimHasSpeed)
            {
                _followerViewAnimator.SetFloat(FollowerAnimSpeedHash, speedMps);
            }
        }

        private void RebuildCharacterFollowerView(string characterId)
        {
            DisposeCharacterFollowerView();
            _followerDisplayedCharId = characterId;
            string rootName = "CharacterFollower_" + characterId;

            if (_followerToonShader != null)
            {
                StoryCharacterView.Result built = StoryCharacterView.Build(
                    characterId,
                    rootName,
                    _setup.CharacterModels,
                    _followerToonShader,
                    _followerViewOwned);
                _followerViewRoot = built.Root;
                _followerViewStride = built.Stride;
            }
            else
            {
                _followerViewRoot = new GameObject(rootName);
                _followerViewStride = null;
            }

            _followerViewAnimator = _followerViewRoot != null
                ? _followerViewRoot.GetComponentInChildren<Animator>()
                : null;
            _followerAnimHasSpeed = false;
            if (_followerViewAnimator != null && _followerViewAnimator.runtimeAnimatorController != null)
            {
                AnimatorControllerParameter[] parameters = _followerViewAnimator.parameters;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (parameters[i].nameHash == FollowerAnimSpeedHash &&
                        parameters[i].type == AnimatorControllerParameterType.Float)
                    {
                        _followerAnimHasSpeed = true;
                        break;
                    }
                }
            }

            _followerPosInitialized = false;
        }

        private void DisposeCharacterFollowerView()
        {
            if (_followerViewRoot != null)
            {
                Destroy(_followerViewRoot);
                _followerViewRoot = null;
            }

            for (int i = 0; i < _followerViewOwned.Count; i++)
            {
                if (_followerViewOwned[i] != null)
                {
                    Destroy(_followerViewOwned[i]);
                }
            }

            _followerViewOwned.Clear();
            _followerViewStride = null;
            _followerViewAnimator = null;
            _followerAnimHasSpeed = false;
            _followerDisplayedCharId = null;
            _followerPosInitialized = false;
        }
    }
}
