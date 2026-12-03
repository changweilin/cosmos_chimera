using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // The mesh moves on a 13-bone visual skeleton beneath the simulation root that owns the collision capsule.
    internal sealed class ResidentStride
    {
        internal const int BoneCount = 13;

        internal readonly Transform[] Bones;
        internal readonly float LegLength;
        internal float3 PreviousDirection;

        private readonly float3 _leftShin, _rightShin, _leftThigh, _rightThigh;
        private readonly float _swing, _strideLength, _vigor;
        private readonly NpcMeshes.ArmPose _leftPose, _rightPose;
        private readonly bool _hasCane, _isChild;
        private readonly NpcRace _race;

        private NpcRole _role;
        private float _phase;
        private float _amplitude;
        private float _workBlend;
        private float _idleTime;
        private Vector3 _visualLagLocal;
        private bool _resting = true;

        internal ResidentStride(Transform root, Mesh mesh, in NpcMeshes.Rig rig, in NpcSpec spec, bool hasCane)
        {
            LegLength = rig.HipL.y;
            _role = spec.Role;
            _leftPose = rig.Left;
            _rightPose = rig.Right;
            _hasCane = hasCane;
            _isChild = spec.Age01 < 0.16f;
            _race = spec.Race;

            float ageWear = math.lerp(1f, 0.84f, math.smoothstep(0.62f, 0.92f, spec.Age01));
            float roleSwing = _role switch
            {
                NpcRole.Guard => 1.06f,
                NpcRole.Laborer => 0.85f,
                NpcRole.Scholar or NpcRole.Cleric => 0.9f,
                _ => 1f,
            };
            _swing = math.lerp(12f, 26f, spec.Health01) * ageWear * roleSwing;
            _strideLength = math.max(0.25f, 4f * LegLength * math.sin(math.radians(_swing)));
            _vigor = math.lerp(0.55f, 1f, spec.Health01) * math.lerp(1f, 0.72f, math.smoothstep(0.65f, 0.95f, spec.Age01));
            _phase = (spec.Seed & 0xffff) * (2f * math.PI / 65536f);
            _idleTime = ((spec.Seed >> 16) & 0xffff) * (12f / 65536f);

            _leftShin = rig.AnkleL - rig.KneeL;
            _rightShin = rig.AnkleR - rig.KneeR;
            _leftThigh = rig.KneeL - rig.HipL;
            _rightThigh = rig.KneeR - rig.HipR;

            // Indices 0..6 keep the legacy leg contract expected by EditMode/PlayMode stride assertions.
            Bones = new Transform[BoneCount];
            Bones[0] = Joint(root, "Body", float3.zero);
            Bones[1] = Joint(Bones[0], "HipL", rig.HipL);
            Bones[2] = Joint(Bones[1], "KneeL", rig.KneeL - rig.HipL);
            Bones[3] = Joint(Bones[0], "HipR", rig.HipR);
            Bones[4] = Joint(Bones[3], "KneeR", rig.KneeR - rig.HipR);
            Bones[5] = Joint(Bones[2], "AnkleL", _leftShin);
            Bones[6] = Joint(Bones[4], "AnkleR", _rightShin);
            Bones[7] = Joint(Bones[0], "Spine", rig.Waist);
            Bones[8] = Joint(Bones[7], "Head", rig.Neck - rig.Waist);
            Bones[9] = Joint(Bones[7], "ShoulderL", rig.ShoulderL - rig.Waist);
            Bones[10] = Joint(Bones[9], "ElbowL", rig.ElbowL - rig.ShoulderL);
            Bones[11] = Joint(Bones[7], "ShoulderR", rig.ShoulderR - rig.Waist);
            Bones[12] = Joint(Bones[11], "ElbowR", rig.ElbowR - rig.ShoulderR);

            BuildBoneWeights(mesh, in rig);

            mesh.bindposes = new[]
            {
                Matrix4x4.identity,
                Matrix4x4.Translate(-rig.HipL),
                Matrix4x4.Translate(-rig.KneeL),
                Matrix4x4.Translate(-rig.HipR),
                Matrix4x4.Translate(-rig.KneeR),
                Matrix4x4.Translate(-rig.AnkleL),
                Matrix4x4.Translate(-rig.AnkleR),
                Matrix4x4.Translate(-rig.Waist),
                Matrix4x4.Translate(-rig.Neck),
                Matrix4x4.Translate(-rig.ShoulderL),
                Matrix4x4.Translate(-rig.ElbowL),
                Matrix4x4.Translate(-rig.ShoulderR),
                Matrix4x4.Translate(-rig.ElbowR),
            };
        }

        internal void SetRole(NpcRole role) => _role = role;

        // Legacy step-based interface used by unit tests; zero idle motion keeps rest pose exact.
        internal void Advance(float distance, bool visible)
        {
            _phase = (_phase + distance * (2f * math.PI / _strideLength)) % (2f * math.PI);
            _amplitude = distance > 0f ? math.min(1f, _amplitude + distance * 8f / _strideLength) : math.max(0f, _amplitude - 0.25f);
            _workBlend = 0f;
            _visualLagLocal = Vector3.zero;
            if (!visible || (_amplitude == 0f && _resting))
            {
                return;
            }

            Pose(_phase, _amplitude, 0f);
            _resting = _amplitude == 0f;
        }

        // Frame-rate-independent update for live views: blends smooth walking gait with profession idle/work motion.
        internal void Tick(float distance, float dt, bool visible, Vector3 visualLagLocal = default)
        {
            if (dt > 0f)
            {
                _idleTime += dt;
            }

            if (distance > 0f)
            {
                _phase = (_phase + distance * (2f * math.PI / _strideLength)) % (2f * math.PI);
            }

            float safeDt = math.max(dt, 1e-4f);
            float speed = distance / safeDt;
            float targetAmp = distance > 1e-4f ? math.clamp(speed / 1.1f, 0.4f, 1f) : 0f;
            float ampRate = 1f - math.exp(-safeDt * 9f);
            _amplitude = math.lerp(_amplitude, targetAmp, ampRate);
            if (_amplitude < 1e-3f && targetAmp == 0f)
            {
                _amplitude = 0f;
            }

            float targetWork = 1f - _amplitude;
            float workRate = 1f - math.exp(-safeDt * 5f);
            _workBlend = math.lerp(_workBlend, targetWork, workRate);
            _visualLagLocal = visualLagLocal;

            if (!visible)
            {
                return;
            }

            Pose(_phase, _amplitude, _workBlend);
            _resting = _amplitude == 0f && _workBlend == 0f && _visualLagLocal == Vector3.zero;
        }

        internal void Pose(float phase, float amplitude) => Pose(phase, amplitude, 0f);

        private void Pose(float phase, float amplitude, float workBlend)
        {
            math.sincos(phase, out float reach, out float passing);
            float lowestRise = float.MaxValue;
            for (int leg = 0; leg < 2; leg++)
            {
                float side = leg == 0 ? 1f : -1f;
                float lift = math.max(0f, side * passing);
                // Mild non-linear knee bend gives a crisp toe-off and softer foot plant.
                float bend = (lift > 0f ? math.pow(lift, 0.85f) * 1.18f : 0f) * _swing * amplitude;
                int thigh = 1 + 2 * leg;
                Quaternion hip = Quaternion.Euler(-side * reach * _swing * amplitude - bend * 0.5f, 0f, 0f);
                Bones[thigh].localRotation = hip;
                Bones[thigh + 1].localRotation = Quaternion.Euler(bend, 0f, 0f);
                Quaternion shin = hip * Bones[thigh + 1].localRotation;
                Bones[5 + leg].localRotation = Quaternion.Inverse(shin);
                Vector3 upper = leg == 0 ? _leftThigh : _rightThigh;
                Vector3 lower = leg == 0 ? _leftShin : _rightShin;
                float rise = (hip * upper + shin * lower).y - upper.y - lower.y;
                lowestRise = math.min(lowestRise, rise);
            }

            // Only the visible skeleton dips and absorbs sub-tick lag; the simulation capsule stays locked to rule truth.
            Bones[0].localPosition = new Vector3(_visualLagLocal.x, -lowestRise + _visualLagLocal.y, _visualLagLocal.z);

            if (amplitude <= 0f && workBlend <= 0f)
            {
                for (int b = 7; b < BoneCount; b++)
                {
                    Bones[b].localRotation = Quaternion.identity;
                }

                return;
            }

            PoseUpperBody(reach, phase, amplitude, workBlend);
        }

        private void PoseUpperBody(float reach, float phase, float amplitude, float workBlend)
        {
            // Walk biomechanics: counter-rotating spine, gaze-stabilizing head, opposite-arm swing.
            float walkYaw = _role == NpcRole.Guard ? 4f : _role == NpcRole.Scholar || _role == NpcRole.Cleric ? 4.5f : 6.5f;
            float walkRoll = _isChild ? 3.5f : 2.2f;
            float walkLean = _role == NpcRole.Guard ? 1.5f : _role == NpcRole.Laborer ? 5f : 3f;

            float spPitch = (walkLean + math.cos(phase * 2f) * 1.4f) * amplitude;
            float spYaw = -reach * walkYaw * amplitude;
            float spRoll = reach * walkRoll * amplitude;

            float hdPitch = -1.2f * amplitude;
            float hdYaw = -0.65f * spYaw;
            float hdRoll = -0.5f * spRoll;

            float swingL = ArmWalkScale(_leftPose, true);
            float swingR = ArmWalkScale(_rightPose, false);
            // Left arm swings forward (-X) with right leg (reach < 0 -> +reach); right arm with left leg (-reach).
            float shPitchL = reach * 21f * swingL * amplitude;
            float elPitchL = -math.max(0f, -reach) * 14f * swingL * amplitude - 3f * swingL * amplitude;
            float shRollL = -2f * amplitude * swingL;

            float shPitchR = -reach * 21f * swingR * amplitude;
            float elPitchR = -math.max(0f, reach) * 14f * swingR * amplitude - 3f * swingR * amplitude;
            float shRollR = 2f * amplitude * swingR;

            if (workBlend > 1e-4f)
            {
                ComputeIdleWork(out float wSpPitch, out float wSpYaw, out float wSpRoll,
                    out float wHdPitch, out float wHdYaw, out float wHdRoll,
                    out float wShPitchL, out float wShRollL, out float wElPitchL,
                    out float wShPitchR, out float wShRollR, out float wElPitchR);

                float w = workBlend;
                spPitch += wSpPitch * w;
                spYaw += wSpYaw * w;
                spRoll += wSpRoll * w;
                hdPitch += wHdPitch * w;
                hdYaw += wHdYaw * w;
                hdRoll += wHdRoll * w;
                shPitchL += wShPitchL * w;
                shRollL += wShRollL * w;
                elPitchL += wElPitchL * w;
                shPitchR += wShPitchR * w;
                shRollR += wShRollR * w;
                elPitchR += wElPitchR * w;
            }

            Bones[7].localRotation = Quaternion.Euler(math.clamp(spPitch, -14f, 14f), math.clamp(spYaw, -14f, 14f), math.clamp(spRoll, -10f, 10f));
            Bones[8].localRotation = Quaternion.Euler(math.clamp(hdPitch, -18f, 18f), math.clamp(hdYaw, -28f, 28f), math.clamp(hdRoll, -14f, 14f));
            Bones[9].localRotation = Quaternion.Euler(math.clamp(shPitchL, -34f, 34f), 0f, math.clamp(shRollL, -24f, 16f));
            Bones[10].localRotation = Quaternion.Euler(math.clamp(elPitchL, -45f, 20f), 0f, 0f);
            Bones[11].localRotation = Quaternion.Euler(math.clamp(shPitchR, -34f, 34f), 0f, math.clamp(shRollR, -16f, 24f));
            Bones[12].localRotation = Quaternion.Euler(math.clamp(elPitchR, -45f, 20f), 0f, 0f);
        }

        private float ArmWalkScale(NpcMeshes.ArmPose pose, bool isLeft)
        {
            if (isLeft && _hasCane)
            {
                return 0.3f;
            }

            return pose switch
            {
                NpcMeshes.ArmPose.Hang => 1f,
                NpcMeshes.ArmPose.Hold => 0.32f,
                NpcMeshes.ArmPose.Raise => 0.08f,
                NpcMeshes.ArmPose.Lean => 0.35f,
                NpcMeshes.ArmPose.Reach => 0.4f,
                _ => 0.5f,
            };
        }

        // Multi-harmonic idle and profession work motions; uses continuous time so every NPC animates smoothly at 60+ fps.
        private void ComputeIdleWork(
            out float spPitch, out float spYaw, out float spRoll,
            out float hdPitch, out float hdYaw, out float hdRoll,
            out float shPitchL, out float shRollL, out float elPitchL,
            out float shPitchR, out float shRollR, out float elPitchR)
        {
            float t = _idleTime;
            float v = _vigor;
            // Base organic breathing shared by every living or synthetic resident.
            float breath = math.sin(t * 1.7f) * 1.3f;
            spPitch = breath;
            spYaw = math.sin(t * 0.55f) * 1.5f * v;
            spRoll = math.sin(t * 0.42f + 0.7f) * 1.2f * v;
            hdPitch = -breath * 0.5f + math.sin(t * 0.8f) * 1.5f * v;
            hdYaw = math.sin(t * 0.48f + 1.1f) * 6f * v;
            hdRoll = math.sin(t * 0.37f) * 2.2f * v;

            shPitchL = math.sin(t * 0.9f) * 2.5f * v;
            shRollL = -1.5f;
            elPitchL = -4f + math.sin(t * 0.9f - 0.5f) * 3f * v;

            shPitchR = math.sin(t * 0.9f + 2.6f) * 2.5f * v;
            shRollR = 1.5f;
            elPitchR = -4f + math.sin(t * 0.9f + 2.1f) * 3f * v;

            switch (_role)
            {
                case NpcRole.None:
                    if (_isChild)
                    {
                        spRoll += math.sin(t * 1.5f) * 2.5f * v;
                        hdYaw = math.sin(t * 0.95f) * 14f * v;
                        hdRoll = math.sin(t * 1.3f) * 6f * v;
                        shPitchL = math.sin(t * 1.9f) * 8f * v;
                        shPitchR = -math.sin(t * 1.9f) * 8f * v;
                        shRollL = -4f - math.abs(math.sin(t * 1.1f)) * 4f * v;
                        shRollR = 4f + math.abs(math.cos(t * 1.1f)) * 4f * v;
                    }
                    else if (_race == NpcRace.Zombie)
                    {
                        spPitch += 3f + math.sin(t * 1.2f) * 3.5f;
                        spRoll += math.sin(t * 0.7f) * 4.5f;
                        hdRoll += 8f + math.sin(t * 0.6f) * 5f;
                        shPitchL = math.sin(t * 1.1f) * 7f;
                        shPitchR = math.sin(t * 1.1f + 0.9f) * 7f;
                    }
                    else
                    {
                        hdYaw = math.sin(t * 0.52f) * 10f * v;
                    }
                    break;

                case NpcRole.Farmer:
                {
                    // Rhythmic hoeing/tending stroke with a natural brief inspection pause.
                    float cycle = PulseWave(t * 0.42f, 0.72f);
                    float stroke = math.sin(cycle * math.PI * 2f);
                    spPitch += (4f + 4.5f * math.max(0f, stroke)) * v;
                    spYaw = stroke * 4f * v;
                    hdPitch = (6f + 5f * stroke) * v;
                    hdYaw = math.sin(t * 0.35f) * 6f * v;
                    shPitchR = (-10f + 16f * stroke) * v;
                    elPitchR = (-14f + 16f * stroke) * v;
                    shPitchL = (-6f + 6f * stroke) * v;
                    elPitchL = -10f * v;
                    break;
                }

                case NpcRole.Forager:
                {
                    // Alert hunter stance: slight crouch and crisp periodic horizon scan.
                    float scan = math.sin(t * 0.75f) + 0.35f * math.sin(t * 1.5f);
                    spPitch += 3.5f * v;
                    spYaw = scan * 4f * v;
                    hdPitch = -2f + math.sin(t * 1.1f) * 2.5f * v;
                    hdYaw = math.clamp(scan * 15f * v, -24f, 24f);
                    shPitchL = (-4f + math.sin(t * 1.4f) * 4f) * v;
                    elPitchL = (-12f + math.cos(t * 1.4f) * 6f) * v;
                    shPitchR = (-5f - math.sin(t * 1.4f) * 4f) * v;
                    elPitchR = (-10f + math.sin(t * 2.1f) * 5f) * v;
                    break;
                }

                case NpcRole.Fisher:
                {
                    // Calm rod-tending sway with gentle line tug.
                    float sway = math.sin(t * 0.65f);
                    float tug = math.pow(math.max(0f, math.sin(t * 1.4f)), 3f);
                    spPitch = breath + sway * 2f * v - tug * 2.5f * v;
                    spRoll = sway * 2.2f * v;
                    hdPitch = (-2f + sway * 2f - tug * 3f) * v;
                    hdYaw = math.sin(t * 0.38f) * 7f * v;
                    shPitchR = (-8f - tug * 12f + sway * 4f) * v;
                    elPitchR = (-14f - tug * 15f) * v;
                    break;
                }

                case NpcRole.Miner:
                {
                    // Heavy pickaxe wind-up and strike beat with rest between swings.
                    float cycle = PulseWave(t * 0.45f, 0.65f);
                    float wind = math.sin(cycle * math.PI * 2f);
                    spPitch += (4.5f + 6f * wind) * v;
                    spYaw = -wind * 7f * v;
                    hdPitch = (5f + 5f * wind) * v;
                    shPitchR = (-16f + 22f * wind) * v;
                    shRollR = 4f * v;
                    elPitchR = (-22f + 24f * wind) * v;
                    shPitchL = -6f * v;
                    elPitchL = (-10f + 5f * wind) * v;
                    break;
                }

                case NpcRole.Artisan:
                {
                    // Crisp workshop hammer double-tap: forearm strikes while left arm steadies work.
                    float beat = math.sin(t * 4.4f) * 0.7f + math.sin(t * 2.2f) * 0.3f;
                    spPitch += (3f + 2f * beat) * v;
                    spYaw = -3f * v;
                    hdPitch = (7f + 3f * beat) * v;
                    hdYaw = -4f * v;
                    shPitchR = (-8f + 9f * beat) * v;
                    elPitchR = (-18f + 18f * beat) * v;
                    shPitchL = -10f * v;
                    elPitchL = (-16f + math.sin(t * 1.1f) * 4f) * v;
                    break;
                }

                case NpcRole.Merchant:
                {
                    // Welcoming hawking gestures: alternating expressive hand waves & friendly nods.
                    float g = math.sin(t * 1.9f);
                    float nod = math.sin(t * 2.6f) * 3f;
                    spPitch += (1.5f + math.sin(t * 1.3f) * 2f) * v;
                    spYaw = math.sin(t * 0.85f) * 6f * v;
                    hdPitch = nod * v;
                    hdYaw = math.sin(t * 0.9f) * 13f * v;
                    shPitchL = (-10f + g * 10f) * v;
                    shRollL = (-6f - math.max(0f, g) * 8f) * v;
                    elPitchL = (-18f - math.max(0f, g) * 12f) * v;
                    shPitchR = (-10f - g * 10f) * v;
                    shRollR = (6f + math.max(0f, -g) * 8f) * v;
                    elPitchR = (-18f - math.max(0f, -g) * 12f) * v;
                    break;
                }

                case NpcRole.Guard:
                {
                    // Disciplined upright sentry: slow perimeter scan and minimal torso sway.
                    float lookSweep = math.sin(t * 0.42f);
                    spPitch = breath * 0.5f - 1.5f * v;
                    spYaw = lookSweep * 3f * v;
                    spRoll = 0f;
                    hdPitch = -1.5f * v;
                    hdYaw = lookSweep * 18f * v;
                    hdRoll = 0f;
                    float brace = math.pow(math.max(0f, math.sin(t * 0.6f)), 6f);
                    shPitchR = -brace * 6f * v;
                    elPitchR = -brace * 8f * v;
                    shPitchL = -4f * v;
                    elPitchL = -8f * v;
                    break;
                }

                case NpcRole.Scholar:
                {
                    // Calm book study: head tilted down scanning pages left-right with thoughtful nods.
                    float scan = math.sin(t * 1.15f);
                    float page = math.pow(math.max(0f, math.sin(t * 0.45f)), 8f);
                    spPitch = breath * 0.7f + 2f * v;
                    spYaw = math.sin(t * 0.3f) * 2f * v;
                    hdPitch = (11f + math.sin(t * 0.9f) * 2.5f) * v;
                    hdYaw = scan * 7f * v;
                    hdRoll = math.sin(t * 0.5f) * 2.5f * v;
                    shPitchR = (-6f - page * 4f) * v;
                    elPitchR = (-14f - page * 6f) * v;
                    shPitchL = (-5f - page * 12f) * v;
                    elPitchL = (-12f - page * 16f) * v;
                    break;
                }

                case NpcRole.Cleric:
                {
                    // Serene prayer/blessing: slow ceremonial lift of staff arm and reverent head bow.
                    float prayer = 0.5f - 0.5f * math.cos(t * 0.75f);
                    spPitch = breath * 0.8f + math.sin(t * 0.5f) * 2.5f * v;
                    spRoll = math.sin(t * 0.35f) * 1.8f * v;
                    hdPitch = (6f - 10f * prayer) * v;
                    hdYaw = math.sin(t * 0.32f) * 5f * v;
                    shPitchR = (-4f - 10f * prayer) * v;
                    elPitchR = (-6f - 12f * prayer) * v;
                    shPitchL = (-6f - 6f * prayer) * v;
                    elPitchL = (-14f - 8f * prayer) * v;
                    break;
                }

                case NpcRole.Healer:
                {
                    // Attentive herb triage: gentle alternating mixing motions at chest height.
                    float mix = math.sin(t * 2.1f);
                    spPitch += 2.5f * v;
                    hdPitch = (6f + math.sin(t * 1.2f) * 2.5f) * v;
                    hdRoll = math.sin(t * 0.8f) * 4.5f * v;
                    hdYaw = math.sin(t * 0.7f) * 8f * v;
                    shPitchL = (-10f + mix * 6f) * v;
                    elPitchL = (-18f + math.cos(t * 2.1f) * 9f) * v;
                    shPitchR = (-10f - mix * 6f) * v;
                    elPitchR = (-18f - math.cos(t * 2.1f) * 9f) * v;
                    break;
                }

                case NpcRole.Laborer:
                {
                    // Heavy load poise: deep breath, weight shift, free left arm occasionally wipes brow.
                    float shift = math.sin(t * 0.7f);
                    float wipe = math.pow(math.max(0f, math.sin(t * 0.38f)), 10f);
                    spPitch = breath * 1.6f + 2f * v;
                    spRoll = shift * 2.8f * v;
                    hdPitch = (-1f + math.sin(t * 0.9f) * 2.5f) * v;
                    hdYaw = math.sin(t * 0.45f) * 7f * v;
                    shPitchL = (-3f - wipe * 24f) * v;
                    elPitchL = (-5f - wipe * 32f) * v;
                    shPitchR = 0f;
                    elPitchR = 0f;
                    break;
                }

                case NpcRole.Performer:
                {
                    // Upbeat lute strumming with rhythmic torso & head sway on the beat.
                    float beat = math.sin(t * 3.1f);
                    float strum = math.sin(t * 6.8f);
                    spPitch = breath + math.abs(beat) * 2.5f * v;
                    spYaw = beat * 6f * v;
                    spRoll = beat * 4.5f * v;
                    hdPitch = (3f + math.sin(t * 6.2f) * 3f) * v;
                    hdYaw = beat * 8f * v;
                    hdRoll = -beat * 4f * v;
                    shPitchR = (-6f + strum * 5f) * v;
                    elPitchR = (-14f + strum * 14f) * v;
                    shPitchL = (-8f + beat * 3f) * v;
                    elPitchL = (-14f + beat * 4f) * v;
                    break;
                }

                case NpcRole.Leader:
                {
                    // Dignified civic inspection: slow authoritative survey and measured left-hand gesture.
                    float survey = math.sin(t * 0.45f);
                    float gesture = math.pow(math.max(0f, math.sin(t * 0.55f + 1.2f)), 4f);
                    spPitch = breath * 0.7f - 1.5f * v;
                    spYaw = survey * 5f * v;
                    hdPitch = -1.5f * v;
                    hdYaw = survey * 16f * v;
                    shPitchL = (-4f - gesture * 16f) * v;
                    shRollL = -gesture * 7f * v;
                    elPitchL = (-8f - gesture * 16f) * v;
                    shPitchR = -gesture * 4f * v;
                    elPitchR = -gesture * 5f * v;
                    break;
                }
            }

            // Safety restraints so props attached to raised shoulders or grounded canes never clip or float awkwardly.
            if (_hasCane)
            {
                shPitchL *= 0.25f;
                shRollL *= 0.25f;
                elPitchL *= 0.25f;
            }

            if (_rightPose == NpcMeshes.ArmPose.Raise)
            {
                shPitchR *= 0.12f;
                shRollR = 0f;
                elPitchR *= 0.12f;
            }
        }

        // Maps [0, 1) cycle into an active work stroke during [0, activeFraction) and a calm pause afterwards.
        private static float PulseWave(float cycles, float activeFraction)
        {
            float f = math.frac(cycles);
            return f < activeFraction ? f / activeFraction : 0f;
        }

        private void BuildBoneWeights(Mesh mesh, in NpcMeshes.Rig rig)
        {
            Vector2[] tags = mesh.uv2;
            Vector3[] points = mesh.vertices;
            var weights = new BoneWeight[points.Length];
            float h = math.max(0.4f, rig.H);
            float waistY = rig.Waist.y;
            float chestY = rig.Chest.y;
            float neckY = rig.Neck.y;
            float kneeLY = rig.KneeL.y;
            float kneeRY = rig.KneeR.y;

            float3 shL = rig.ShoulderL, elL = rig.ElbowL, hdL = rig.HandL;
            float3 shR = rig.ShoulderR, elR = rig.ElbowR, hdR = rig.HandR;

            for (int i = 0; i < weights.Length; i++)
            {
                float tag = tags[i].x;
                float clothScale = tags[i].y;
                float3 p = points[i];

                if (clothScale < 0.9f)
                {
                    float knee = tag < 0f ? kneeLY : kneeRY;
                    int thigh = tag < 0f ? 1 : 3;
                    float limb = math.abs(tag) * clothScale * (1f - math.smoothstep(0.84f * LegLength, LegLength, p.y));
                    float shin = limb * (1f - math.smoothstep(knee - 0.09f * LegLength, knee + 0.09f * LegLength, p.y));
                    float bodyAndSpine = 1f - limb;
                    float spineShare = math.smoothstep(LegLength - 0.02f * h, waistY + 0.06f * h, p.y);
                    weights[i] = limb > 0.01f
                        ? MakeWeight(0, bodyAndSpine * (1f - spineShare) + bodyAndSpine * spineShare * 0.25f,
                            thigh, limb - shin,
                            thigh + 1, shin)
                        : MakeWeight(0, 1f - spineShare, 7, spineShare);
                    continue;
                }

                if (math.abs(tag) == 2f)
                {
                    weights[i] = new BoneWeight { boneIndex0 = tag < 0f ? 5 : 6, weight0 = 1f };
                    continue;
                }

                if (math.abs(tag) == 1f)
                {
                    float knee = tag < 0f ? kneeLY : kneeRY;
                    int thigh = tag < 0f ? 1 : 3;
                    float limb = 1f - math.smoothstep(0.84f * LegLength, LegLength, p.y);
                    float shin = limb * (1f - math.smoothstep(knee - 0.09f * LegLength, knee + 0.09f * LegLength, p.y));
                    weights[i] = MakeWeight(0, 1f - limb, thigh, limb - shin, thigh + 1, shin);
                    continue;
                }

                if (math.abs(tag) == math.abs(NpcMeshes.ZoneHandR))
                {
                    weights[i] = new BoneWeight { boneIndex0 = tag < 0f ? 10 : 12, weight0 = 1f };
                    continue;
                }

                if (math.abs(tag) == math.abs(NpcMeshes.ZoneArmR))
                {
                    bool left = tag < 0f;
                    int shBone = left ? 9 : 11;
                    int elBone = left ? 10 : 12;
                    float3 sh = left ? shL : shR;
                    float3 el = left ? elL : elR;
                    float3 hd = left ? hdL : hdR;

                    float3 uDir = el - sh;
                    float uLenSq = math.max(1e-6f, math.lengthsq(uDir));
                    float tU = math.dot(p - sh, uDir) / uLenSq;

                    float3 fDir = hd - el;
                    float fLenSq = math.max(1e-6f, math.lengthsq(fDir));
                    float tF = math.dot(p - el, fDir) / fLenSq;

                    // Vertices past the elbow onto the forearm/hand belong cleanly to the elbow joint.
                    float elbowW = tU > 0.65f ? math.smoothstep(-0.18f, 0.18f, tF) : 0f;
                    float shoulderRootW = 1f - math.smoothstep(-0.08f, 0.22f, tU);
                    float shW = (1f - shoulderRootW) * (1f - elbowW);
                    weights[i] = MakeWeight(7, shoulderRootW, shBone, shW, elBone, elbowW);
                    continue;
                }

                if (tag == NpcMeshes.ZoneHead)
                {
                    float headW = math.smoothstep(chestY, neckY + 0.04f * h, p.y);
                    weights[i] = MakeWeight(7, 1f - headW, 8, headW);
                    continue;
                }

                // ZoneSpine and ZoneDefault: smooth transition from pelvis (Body) to upper torso (Spine).
                float spW = math.smoothstep(LegLength, waistY + 0.06f * h, p.y);
                weights[i] = MakeWeight(0, 1f - spW, 7, spW);
            }

            mesh.boneWeights = weights;
        }

        private static BoneWeight MakeWeight(int b0, float w0, int b1 = 0, float w1 = 0f, int b2 = 0, float w2 = 0f)
        {
            w0 = math.max(0f, w0);
            w1 = math.max(0f, w1);
            w2 = math.max(0f, w2);
            float sum = w0 + w1 + w2;
            if (sum <= 1e-6f)
            {
                return new BoneWeight { boneIndex0 = b0, weight0 = 1f };
            }

            w0 /= sum;
            w1 /= sum;
            w2 /= sum;

            var w = new BoneWeight
            {
                boneIndex0 = b0,
                weight0 = w0,
                boneIndex1 = b1,
                weight1 = w1,
                boneIndex2 = b2,
                weight2 = w2,
            };

            // Unity expects decreasing weights, including for renderers limited to fewer influences.
            if (w.weight2 > w.weight1) SwapLastTwo(ref w);
            if (w.weight1 > w.weight0)
            {
                (w.weight0, w.weight1) = (w.weight1, w.weight0);
                (w.boneIndex0, w.boneIndex1) = (w.boneIndex1, w.boneIndex0);
            }
            if (w.weight2 > w.weight1) SwapLastTwo(ref w);
            return w;
        }

        private static void SwapLastTwo(ref BoneWeight weights)
        {
            (weights.weight1, weights.weight2) = (weights.weight2, weights.weight1);
            (weights.boneIndex1, weights.boneIndex2) = (weights.boneIndex2, weights.boneIndex1);
        }

        private static Transform Joint(Transform parent, string name, float3 offset)
        {
            Transform joint = new GameObject(name).transform;
            joint.SetParent(parent, false);
            joint.localPosition = offset;
            return joint;
        }
    }
}
