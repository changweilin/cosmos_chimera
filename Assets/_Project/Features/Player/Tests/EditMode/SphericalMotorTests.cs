using Cosmimera.Core.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Player.Tests
{
    public sealed class SphericalMotorTests
    {
        private const float R = 640f;
        private const float Dt = 1f / 50f;

        private static GroundContact FlatGround(float3 up) => new GroundContact { Hit = true, Normal = up, Distance = 0f };

        private static MotorInput Forward(float3 view, bool sprint = false) =>
            new MotorInput { Move = new float2(0f, 1f), ViewForward = view, Sprint = sprint };

        /// <summary>Kinematic walk on an ideal sphere: the motor's tangential velocity moves the point along the surface.</summary>
        private static float3 Advance(float3 dir, float3 velocity)
        {
            float3 p = dir * R + velocity * Dt;
            return math.normalize(p);
        }

        [Test]
        public void Initial_projects_facing_onto_the_tangent_plane()
        {
            MotorState s = SphericalMotor.Initial(new float3(0f, 1f, 0f), new float3(1f, 5f, 0f));
            Assert.AreEqual(1f, math.length(s.Facing), 1e-5f);
            Assert.AreEqual(0f, math.dot(s.Facing, s.Up), 1e-5f);
            Assert.AreEqual(1f, s.Facing.x, 1e-5f);
            Assert.IsFalse(s.Grounded);
        }

        [Test]
        public void Walking_reaches_walk_speed_and_sprint_reaches_sprint_speed()
        {
            float3 up = new float3(0f, 0f, 1f);
            MotorSettings settings = MotorSettings.Default;
            MotorState s = SphericalMotor.Initial(up, new float3(1f, 0f, 0f));
            for (int i = 0; i < 50; i++)
            {
                s = SphericalMotor.Step(settings, s, Forward(new float3(1f, 0f, 0f)), FlatGround(up), up, Dt);
            }

            float3 tangential = s.Velocity - up * math.dot(s.Velocity, up);
            Assert.AreEqual(settings.WalkSpeed, math.length(tangential), 1e-3f);
            Assert.IsTrue(s.Grounded);

            for (int i = 0; i < 50; i++)
            {
                s = SphericalMotor.Step(settings, s, Forward(new float3(1f, 0f, 0f), sprint: true), FlatGround(up), up, Dt);
            }

            tangential = s.Velocity - up * math.dot(s.Velocity, up);
            Assert.AreEqual(settings.SprintSpeed, math.length(tangential), 1e-3f);
        }

        // Acceptance P1-05: no flip at the poles. The camera heading is carried, so the motor must keep going straight
        // over the pole (a great circle) and the facing must change smoothly, never by a sudden half turn.
        [TestCase(0f, 1f, 0f, TestName = "Walk_over_north_pole_stays_on_great_circle")]
        [TestCase(0f, -1f, 0f, TestName = "Walk_over_south_pole_stays_on_great_circle")]
        [TestCase(1f, 1f, 1f, TestName = "Walk_over_cube_corner_stays_on_great_circle")]
        [TestCase(1f, 1f, 0f, TestName = "Walk_over_cube_edge_stays_on_great_circle")]
        public void Walk_over_point_stays_on_great_circle(float x, float y, float z)
        {
            float3 target = math.normalize(new float3(x, y, z));
            float3 side = math.normalize(math.cross(target, math.abs(target.z) < 0.9f ? new float3(0f, 0f, 1f) : new float3(1f, 0f, 0f)));
            // Start 20 m before the target on the great circle through it, heading towards it.
            float startAngle = -20f / R;
            float3 dir = math.mul(quaternion.AxisAngle(side, startAngle), target);
            float3 heading = math.normalize(target - dir * math.dot(target, dir));
            MotorSettings settings = MotorSettings.Default;
            MotorState s = SphericalMotor.Initial(dir, heading);
            var orbit = ViewOrbit.Create(dir, heading);

            float maxFacingStep = 0f;
            float maxOffPlane = 0f;
            for (int i = 0; i < 400; i++)
            {
                float3 prevFacing = s.Facing;
                orbit.Advance(dir, 0f, 0f);
                s = SphericalMotor.Step(settings, s, Forward(orbit.Heading, sprint: true), FlatGround(dir), dir, Dt);
                Assert.IsTrue(math.all(math.isfinite(s.Velocity)) && math.all(math.isfinite(s.Facing)), $"non-finite at step {i}");
                maxFacingStep = math.max(maxFacingStep, math.degrees(math.acos(math.clamp(math.dot(prevFacing, s.Facing), -1f, 1f))));
                float3 tangential = s.Velocity - dir * math.dot(s.Velocity, dir);
                dir = Advance(dir, tangential);
                maxOffPlane = math.max(maxOffPlane, math.abs(math.dot(dir, side)));
            }

            // 400 steps × up to 8 m/s × 0.02 s ≈ 60 m: well past the target.
            Assert.Greater(math.dot(dir, math.mul(quaternion.AxisAngle(side, 20f / R), target)), math.cos(30f / R),
                "did not pass the target along the great circle");
            Assert.Less(maxOffPlane, 1e-3f, "drifted off the great circle");
            // Transport alone turns facing by the arc per step (0.16 m / 640 m ≈ 0.014°).
            Assert.Less(maxFacingStep, 0.1f, "facing jumped");
        }

        [Test]
        public void Strafe_right_moves_towards_unity_screen_right()
        {
            float3 up = new float3(0f, 1f, 0f);
            MotorState s = SphericalMotor.Initial(up, new float3(0f, 0f, 1f));
            var strafe = new MotorInput { Move = new float2(1f, 0f), ViewForward = new float3(0f, 0f, 1f) };
            s = SphericalMotor.Step(MotorSettings.Default, s, strafe, FlatGround(up), up, Dt);
            Assert.Greater(s.Velocity.x, 0f, "Vector3.right is +X when looking along +Z with +Y up");
        }

        [Test]
        public void Jump_apex_matches_jump_height()
        {
            float3 up = new float3(0f, 1f, 0f);
            MotorSettings settings = MotorSettings.Default;
            MotorState s = SphericalMotor.Initial(up, new float3(0f, 0f, 1f));
            s = SphericalMotor.Step(settings, s, default(MotorInput), FlatGround(up), up, Dt);
            Assert.IsTrue(s.Grounded);

            var jump = new MotorInput { Jump = true, ViewForward = new float3(0f, 0f, 1f) };
            s = SphericalMotor.Step(settings, s, jump, FlatGround(up), up, Dt);
            Assert.IsFalse(s.Grounded);

            float height = 0f;
            float apex = 0f;
            for (int i = 0; i < 100 && math.dot(s.Velocity, up) > 0f; i++)
            {
                height += math.dot(s.Velocity, up) * Dt;
                apex = math.max(apex, height);
                s = SphericalMotor.Step(settings, s, default(MotorInput), default(GroundContact), up, Dt);
            }

            // Explicit Euler over 0.02 s steps overshoots by about v·dt/2 ≈ 0.05 m.
            Assert.AreEqual(settings.JumpHeight, apex, 0.1f);
        }

        [Test]
        public void Jump_is_ignored_while_airborne()
        {
            float3 up = new float3(0f, 1f, 0f);
            MotorState s = SphericalMotor.Initial(up, new float3(0f, 0f, 1f));
            var jump = new MotorInput { Jump = true };
            s = SphericalMotor.Step(MotorSettings.Default, s, jump, default(GroundContact), up, Dt);
            Assert.Less(math.dot(s.Velocity, up), 0f);
        }

        [Test]
        public void Too_steep_ground_is_not_walkable_and_cannot_be_climbed()
        {
            float3 up = new float3(0f, 1f, 0f);
            MotorSettings settings = MotorSettings.Default;
            // 60° wall facing -z (its normal points back towards the walker coming from -z).
            float a = math.radians(60f);
            float3 normal = new float3(0f, math.cos(a), -math.sin(a));
            var wall = new GroundContact { Hit = true, Normal = normal, Distance = 0f };
            MotorState s = SphericalMotor.Initial(up, new float3(0f, 0f, 1f));
            for (int i = 0; i < 50; i++)
            {
                s = SphericalMotor.Step(settings, s, Forward(new float3(0f, 0f, 1f)), wall, up, Dt);
                Assert.IsFalse(s.Grounded);
                Assert.LessOrEqual(s.Velocity.z, 1e-4f, "pushed into the steep slope");
            }
        }

        [Test]
        public void Walkable_slope_is_followed_at_full_speed()
        {
            float3 up = new float3(0f, 1f, 0f);
            MotorSettings settings = MotorSettings.Default;
            float a = math.radians(30f);
            float3 normal = new float3(0f, math.cos(a), -math.sin(a));
            var slope = new GroundContact { Hit = true, Normal = normal, Distance = 0.05f };
            MotorState s = SphericalMotor.Initial(up, new float3(0f, 0f, 1f));
            for (int i = 0; i < 50; i++)
            {
                s = SphericalMotor.Step(settings, s, Forward(new float3(0f, 0f, 1f)), slope, up, Dt);
            }

            Assert.IsTrue(s.Grounded);
            float3 along = s.Velocity + normal * settings.StickSpeed;
            Assert.AreEqual(0f, math.dot(along, normal), 1e-4f);
            Assert.AreEqual(settings.WalkSpeed, math.length(along), 1e-3f);
            Assert.Greater(along.y, 0f, "uphill velocity must rise");
        }

        // Regression: re-deriving the planar velocity from the slope-following velocity lost cos(slope) per step and
        // the stick push added an uphill component, so walking downhill a 25° slope decayed to ~2.5 m/s.
        [TestCase(25f, TestName = "Downhill_slope_keeps_walk_speed")]
        [TestCase(-25f, TestName = "Uphill_slope_keeps_walk_speed")]
        public void Slope_keeps_walk_speed(float downhillDegrees)
        {
            float3 up = new float3(0f, 1f, 0f);
            MotorSettings settings = MotorSettings.Default;
            float a = math.radians(downhillDegrees);
            // Walking +z; a positive tilt of the normal towards +z means the ground falls away ahead.
            float3 normal = new float3(0f, math.cos(a), math.sin(a));
            var slope = new GroundContact { Hit = true, Normal = normal, Distance = 0f };
            MotorState s = SphericalMotor.Initial(up, new float3(0f, 0f, 1f));
            for (int i = 0; i < 100; i++)
            {
                s = SphericalMotor.Step(settings, s, Forward(new float3(0f, 0f, 1f)), slope, up, Dt);
            }

            Assert.AreEqual(settings.WalkSpeed, math.length(s.PlanarVelocity), 1e-3f);
            float3 along = s.Velocity + normal * settings.StickSpeed;
            Assert.AreEqual(settings.WalkSpeed, math.length(along), 1e-3f);
        }

        [Test]
        public void Facing_turns_at_most_turn_rate()
        {
            float3 up = new float3(0f, 1f, 0f);
            MotorSettings settings = MotorSettings.Default;
            MotorState s = SphericalMotor.Initial(up, new float3(0f, 0f, 1f));
            var back = new MotorInput { Move = new float2(0f, 1f), ViewForward = new float3(0f, 0f, -1f) };
            s = SphericalMotor.Step(settings, s, back, FlatGround(up), up, Dt);
            float turned = math.degrees(math.acos(math.clamp(s.Facing.z, -1f, 1f)));
            Assert.AreEqual(settings.TurnRateDegrees * Dt, turned, 0.01f);
        }

        [Test]
        public void Initial_rejects_bad_input()
        {
            Assert.Throws<ContractException>(() => SphericalMotor.Initial(new float3(0f, 2f, 0f), new float3(1f, 0f, 0f)));
            Assert.Throws<ContractException>(() => SphericalMotor.Initial(new float3(0f, 1f, 0f), new float3(0f, 3f, 0f)));
            Assert.Throws<ContractException>(() => SphericalMotor.Initial(new float3(0f, 1f, 0f), new float3(float.NaN, 0f, 0f)));
        }

        [Test]
        public void Step_rejects_contract_violations()
        {
            float3 up = new float3(0f, 1f, 0f);
            MotorSettings ok = MotorSettings.Default;
            MotorState s = SphericalMotor.Initial(up, new float3(1f, 0f, 0f));
            GroundContact g = FlatGround(up);
            var input = new MotorInput();
            MotorSettings bad = ok;
            bad.MaxSlopeDegrees = 90f;

            Assert.Throws<ContractException>(() => SphericalMotor.Step(bad, s, input, g, up, Dt));
            Assert.Throws<ContractException>(() => SphericalMotor.Step(ok, s, input, g, up, 0f));
            Assert.Throws<ContractException>(() => SphericalMotor.Step(ok, s, input, g, up, 0.2f));
            Assert.Throws<ContractException>(() => SphericalMotor.Step(ok, s, input, g, up * 2f, Dt));
            Assert.Throws<ContractException>(() => SphericalMotor.Step(ok, s, input, g, -up, Dt));
            Assert.Throws<ContractException>(() => SphericalMotor.Step(ok, default(MotorState), input, g, up, Dt));
            Assert.Throws<ContractException>(() => SphericalMotor.Step(ok, s, new MotorInput { Move = new float2(1f, 1f) }, g, up, Dt));
            Assert.Throws<ContractException>(() =>
                SphericalMotor.Step(ok, s, new MotorInput { ViewForward = new float3(float.PositiveInfinity, 0f, 0f) }, g, up, Dt));
            Assert.Throws<ContractException>(() =>
                SphericalMotor.Step(ok, s, input, new GroundContact { Hit = true, Normal = up * 3f }, up, Dt));
            Assert.Throws<ContractException>(() =>
                SphericalMotor.Step(ok, s, input, new GroundContact { Hit = true, Normal = up, Distance = -1f }, up, Dt));
        }

        [TestCase(0f, 1f, false, TestName = "Directional_jump_forward_launches_at_walk_speed")]
        [TestCase(0f, -1f, false, TestName = "Directional_jump_backward_launches_at_walk_speed")]
        [TestCase(-1f, 0f, false, TestName = "Directional_jump_left_launches_at_walk_speed")]
        [TestCase(1f, 0f, false, TestName = "Directional_jump_right_launches_at_walk_speed")]
        [TestCase(0f, -1f, true, TestName = "Directional_jump_backward_sprint_launches_at_sprint_speed")]
        public void Directional_jump_from_rest_launches_in_requested_direction(float moveX, float moveY, bool sprint)
        {
            float3 up = new float3(0f, 1f, 0f);
            float3 viewForward = new float3(0f, 0f, 1f);
            float3 viewRight = new float3(1f, 0f, 0f);
            MotorSettings settings = MotorSettings.Default;
            MotorState s = SphericalMotor.Initial(up, viewForward);
            s = SphericalMotor.Step(settings, s, new MotorInput { ViewForward = viewForward }, FlatGround(up), up, Dt);
            Assert.IsTrue(s.Grounded);

            var jump = new MotorInput
            {
                Move = new float2(moveX, moveY),
                ViewForward = viewForward,
                Sprint = sprint,
                Jump = true,
            };
            s = SphericalMotor.Step(settings, s, jump, FlatGround(up), up, Dt);
            Assert.IsTrue(s.JumpStarted);
            Assert.IsFalse(s.Grounded);

            float expectedSpeed = sprint ? settings.SprintSpeed : settings.WalkSpeed;
            float3 expectedDir = math.normalize(viewRight * moveX + viewForward * moveY);
            Assert.AreEqual(expectedSpeed, math.length(s.PlanarVelocity), 1e-4f);
            Assert.AreEqual(1f, math.dot(math.normalize(s.PlanarVelocity), expectedDir), 1e-5f);
            Assert.Greater(s.VerticalSpeed, 0f);
        }

        [TestCase(0f, 1f, 0f, 0f, 1f, TestName = "DodgeRoll_forward_moves_along_view_forward")]
        [TestCase(0f, -1f, 0f, 0f, -1f, TestName = "DodgeRoll_backward_moves_along_negative_view_forward")]
        [TestCase(-1f, 0f, -1f, 0f, 0f, TestName = "DodgeRoll_left_moves_along_negative_view_right")]
        [TestCase(1f, 0f, 1f, 0f, 0f, TestName = "DodgeRoll_right_moves_along_view_right")]
        [TestCase(0f, 0f, 0f, 0f, -1f, TestName = "DodgeRoll_idle_moves_backward_from_facing")]
        public void DodgeRoll_moves_in_four_directions_and_backward_when_idle_without_turning(
            float moveX, float moveY, float expX, float expY, float expZ)
        {
            float3 up = new float3(0f, 1f, 0f);
            float3 viewForward = new float3(0f, 0f, 1f);
            MotorSettings settings = MotorSettings.Default;
            MotorState s = SphericalMotor.Initial(up, viewForward);
            s = SphericalMotor.Step(settings, s, new MotorInput { ViewForward = viewForward }, FlatGround(up), up, Dt);

            float distanceM = 2.55f;
            float durationS = 0.6f;
            DodgeRoll roll = DodgeRoll.Start(new float2(moveX, moveY), viewForward, s.Facing, up, distanceM, durationS);
            float3 expectedDir = new float3(expX, expY, expZ);
            float expectedSpeed = distanceM / durationS;

            int steps = 30;
            for (int i = 0; i < steps; i++)
            {
                bool active = roll.Step(up, Dt, out float3 rollVel);
                Assert.IsTrue(active, $"step {i}");
                s = SphericalMotor.Step(settings, s, new MotorInput { Move = new float2(moveX, moveY), ViewForward = viewForward, Jump = true },
                    FlatGround(up), up, Dt, active, rollVel);
                Assert.IsFalse(s.JumpStarted, "jump must not start during roll");
                Assert.AreEqual(expectedSpeed, math.length(s.PlanarVelocity), 1e-4f);
                Assert.AreEqual(1f, math.dot(math.normalize(s.PlanarVelocity), expectedDir), 1e-5f);
                Assert.AreEqual(1f, math.dot(s.Facing, viewForward), 1e-5f, "facing must not turn during roll");
            }

            Assert.IsFalse(roll.Step(up, Dt, out float3 doneVel));
            Assert.AreEqual(float3.zero, doneVel);
        }

        [Test]
        public void DodgeRoll_rejects_contract_violations()
        {
            float3 up = new float3(0f, 1f, 0f);
            float3 fwd = new float3(0f, 0f, 1f);
            Assert.Throws<ContractException>(() => DodgeRoll.Start(float2.zero, fwd, fwd, up * 2f, 2f, 0.5f));
            Assert.Throws<ContractException>(() => DodgeRoll.Start(float2.zero, fwd, up, up, 2f, 0.5f));
            Assert.Throws<ContractException>(() => DodgeRoll.Start(float2.zero, fwd, fwd, up, 0f, 0.5f));
            Assert.Throws<ContractException>(() => DodgeRoll.Start(float2.zero, fwd, fwd, up, 2f, 0f));
            Assert.Throws<ContractException>(() => DodgeRoll.Start(float2.zero, fwd, fwd, up, 1000f, 0.01f));

            DodgeRoll r = DodgeRoll.Start(new float2(1f, 0f), fwd, fwd, up, 2f, 0.5f);
            Assert.Throws<ContractException>(() => r.Step(up, 0f, out _));
            Assert.Throws<ContractException>(() => r.Step(-up, Dt, out _));
        }

        [Test]
        public void CliffClimb_allows_climbing_steep_wall_when_enabled_and_cancels_when_revoked_or_jumped()
        {
            float3 up = new float3(0f, 1f, 0f);
            float3 viewForward = new float3(0f, 0f, 1f);
            float3 wallNormal = math.normalize(new float3(0f, 0.1f, -1f)); // nearly vertical wall facing -Z
            MotorSettings settings = MotorSettings.Default;
            MotorState s = SphericalMotor.Initial(up, viewForward);
            s = SphericalMotor.Step(settings, s, new MotorInput { ViewForward = viewForward }, FlatGround(up), up, Dt);

            var wallClimbDisabled = new ClimbInput { CanClimb = false, WallHit = true, WallNormal = wallNormal };
            MotorState blocked = SphericalMotor.Step(settings, s, Forward(viewForward), FlatGround(up), up, Dt,
                false, float3.zero, default, wallClimbDisabled);
            Assert.IsFalse(blocked.Climbing);
            Assert.LessOrEqual(blocked.VerticalSpeed, 0f);

            var wallClimbEnabled = new ClimbInput { CanClimb = true, WallHit = true, WallNormal = wallNormal };
            MotorState climbing = SphericalMotor.Step(settings, s, Forward(viewForward), FlatGround(up), up, Dt,
                false, float3.zero, default, wallClimbEnabled);
            Assert.IsTrue(climbing.Climbing);
            Assert.IsFalse(climbing.Grounded);
            Assert.Greater(climbing.VerticalSpeed, 2f);

            // Jump hops off the wall.
            MotorState hopped = SphericalMotor.Step(settings, climbing, new MotorInput { ViewForward = viewForward, Jump = true },
                default, up, Dt, false, float3.zero, default, wallClimbEnabled);
            Assert.IsFalse(hopped.Climbing);
            Assert.IsTrue(hopped.JumpStarted);
            Assert.Greater(hopped.VerticalSpeed, 0f);

            // Revoking CanClimb cancels climbing.
            MotorState revoked = SphericalMotor.Step(settings, climbing, Forward(viewForward), default, up, Dt,
                false, float3.zero, default, wallClimbDisabled);
            Assert.IsFalse(revoked.Climbing);
        }
    }
}
