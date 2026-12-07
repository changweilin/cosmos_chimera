using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private bool AnyEngaged()
        {
            if (_encounter.HasActiveTrainerBattle)
            {
                return true;
            }

            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (_encounter.Units[kv.Key].Engaged && _encounter.Units[kv.Key].IsActive)
                {
                    return true;
                }
            }

            return false;
        }

        // REQ: combat.md#指定目標 (D0-W4) — Focus attacks the locked target when there is one, else the nearest candidate
        // (which then becomes the lock). The nearest fallback stays wild-only: destructibles.md#誰能打 lets the player
        // pick an object, never the AI.
        private void FocusNearest()
        {
            float3 player = PlayerPosition();
            if (_lockedObjectId >= 0 && IsObjectCandidate(_lockedObject, player))
            {
                FocusOnObject();
                return;
            }

            int target = IsFocusCandidate(_lockedTarget, player) ? _lockedTarget : NearestFocusTarget(player);
            if (target < 0)
            {
                return;
            }

            _lockedTarget = target;
            _lockedObjectId = -1;
            FocusOn(target);
        }

        private void FocusOn(int target)
        {
            if (!_encounter.Units[target].Engaged)
            {
                // Focusing a wild that has not noticed you starts the fight: the only way to battle a timid one.
                _encounter.Provoke(target);
            }

            _encounter.ClearObjectFocus();
            _command = new AiCommand(AiCommandKind.Focus, target);
            _characterAnimDriver?.TriggerCommandPoint();
        }

        // REQ: destructibles.md#誰能打 — hitting an object provokes nobody.
        private void FocusOnObject()
        {
            _characterAnimDriver?.TriggerCommandPoint();
            _encounter.FocusObject(_lockedObject);
            _command = new AiCommand(AiCommandKind.Focus, Encounter.ObjectTargetId);
        }

        // A CycleTarget candidate: a wild unit (Unit >= 0) or _objectCandidates[ObjectIndex].
        private readonly struct LockOption
        {
            internal LockOption(int unit, int objectIndex, float distance, long id)
            {
                Unit = unit;
                ObjectIndex = objectIndex;
                Distance = distance;
                Id = id;
            }

            internal readonly int Unit;
            internal readonly int ObjectIndex;
            internal readonly float Distance;
            internal readonly long Id;

            // (distance, wild before object, id): unit and object ids come from different spaces, so the kind breaks
            // ties before the id does.
            internal bool Before(in LockOption other)
            {
                if (Distance != other.Distance)
                {
                    return Distance < other.Distance;
                }

                bool wild = Unit >= 0;
                bool otherWild = other.Unit >= 0;
                return wild != otherWild ? wild : Id < other.Id;
            }
        }

        // Locks the next candidate by (distance, id) after the current lock, wrapping. Candidates are focusable wilds and
        // intact scene objects whose surface lies within ProvokeRadiusM (destructibles.md#誰能打); objects count from
        // their hit-sphere surface so a large building next to the player is not out of reach by its centre. While the
        // main is already under a Focus command the new lock is attacked at once, so cycling mid-fight retargets without
        // a second key press; otherwise it only marks the target and nothing is provoked.
        private void CycleTarget()
        {
            float3 player = PlayerPosition();
            _lockOptions.Clear();
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (IsFocusCandidate(kv.Key, player))
                {
                    _lockOptions.Add(new LockOption(kv.Key, -1,
                        math.distance(_encounter.Units[kv.Key].Position, player), kv.Key));
                }
            }

            _objectCandidates.Clear();
            if (_worldObjects != null)
            {
                _worldObjects.Query(player, Encounter.ProvokeRadiusM + _worldObjects.MaxHitRadiusM, _objectCandidates);
                for (int i = 0; i < _objectCandidates.Count; i++)
                {
                    DestructibleCandidate c = _objectCandidates[i];
                    if (IsObjectCandidate(c, player))
                    {
                        _lockOptions.Add(new LockOption(-1, i, ObjectDistance(c, player), c.Id));
                    }
                }
            }

            if (_lockOptions.Count == 0)
            {
                _lockedTarget = -1;
                _lockedObjectId = -1;
                return;
            }

            // Insertion sort: a few dozen candidates at most, and no allocation (List.Sort with a lambda would allocate).
            for (int i = 1; i < _lockOptions.Count; i++)
            {
                LockOption o = _lockOptions[i];
                int j = i - 1;
                while (j >= 0 && o.Before(_lockOptions[j]))
                {
                    _lockOptions[j + 1] = _lockOptions[j];
                    j--;
                }

                _lockOptions[j + 1] = o;
            }

            int at = -1;
            for (int i = 0; i < _lockOptions.Count; i++)
            {
                LockOption o = _lockOptions[i];
                if (o.Unit >= 0 ? o.Unit == _lockedTarget : o.Id == _lockedObjectId)
                {
                    at = i;
                    break;
                }
            }

            LockOption next = _lockOptions[(at + 1) % _lockOptions.Count];
            if (next.Unit >= 0)
            {
                _lockedTarget = next.Unit;
                _lockedObjectId = -1;
            }
            else
            {
                _lockedTarget = -1;
                _lockedObject = _objectCandidates[next.ObjectIndex];
                _lockedObjectId = _lockedObject.Id;
                _lockedObjectNameKey = _worldObjects.NameKey(_lockedObject);
            }

            if (_command.Kind == AiCommandKind.Focus)
            {
                if (_lockedTarget >= 0)
                {
                    FocusOn(_lockedTarget);
                }
                else
                {
                    FocusOnObject();
                }
            }
        }

        private static float ObjectDistance(in DestructibleCandidate c, float3 player) =>
            math.max(0f, math.distance(c.Center, player) - c.HitRadiusM);

        private bool IsObjectCandidate(in DestructibleCandidate c, float3 player) =>
            !_objectTable.IsDestroyed(c.Id) && ObjectDistance(c, player) <= Encounter.ProvokeRadiusM;

        // Active wild that is already fighting, or close enough (Encounter.ProvokeRadiusM) to start a fight with.
        private bool IsFocusCandidate(int id, float3 player)
        {
            if (id < 0 || !_wild.TryGetValue(id, out WildInfo info) || info.Gone)
            {
                return false;
            }

            EncounterUnit u = _encounter.Units[id];
            return u.IsActive && (u.Engaged || math.distance(u.Position, player) <= Encounter.ProvokeRadiusM);
        }

        // A lock that stops being a candidate (knocked out, captured, destroyed, or out of reach) is dropped, so the
        // marker never points at something Focus would refuse. An object has no fight to keep the main on it once the
        // player walks off, so its Focus ends with the lock (a wild's Focus outlives the lock while the wild is engaged).
        private void ValidateLock(float3 player)
        {
            if (_lockedTarget >= 0 && !IsFocusCandidate(_lockedTarget, player))
            {
                _lockedTarget = -1;
            }

            if (_lockedObjectId >= 0 && !IsObjectCandidate(_lockedObject, player))
            {
                _lockedObjectId = -1;
                _encounter.ClearObjectFocus();
            }
        }

        private int NearestFocusTarget(float3 player)
        {
            int best = -1;
            float bestDist = float.MaxValue;
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (!IsFocusCandidate(kv.Key, player))
                {
                    continue;
                }

                float d = math.distance(_encounter.Units[kv.Key].Position, player);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = kv.Key;
                }
            }

            return best;
        }

        private int BossUnit()
        {
            int inRegion = -1;
            int first = -1;
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (RoleOf(kv.Value) != SpawnRole.Boss)
                {
                    continue;
                }

                if (first < 0) first = kv.Key;
                if (kv.Value.Gone) continue;
                EncounterUnit u = _encounter.Units[kv.Key];
                if (u.Engaged)
                {
                    return kv.Key;
                }

                if (inRegion < 0 && RegionOf(kv.Value) == _region)
                {
                    inRegion = kv.Key;
                }
            }

            return inRegion >= 0 ? inRegion : first;
        }
    }
}
