using Cosmimera.Core.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Player.Tests
{
    public sealed class GliderMotorTests
    {
        private const float R = 640f;
        private const float Dt = 1f / 50f;

        private static GroundContact Airborne() => new GroundContact { Hit = false, Normal = new float3(0f, 1f, 0f), Distance = 10f };
        private static GroundContact FlatGround(float3 up) => new GroundContact { Hit = true, Normal = up, Distance = 0f };

        private static MotorInput MoveForward(float3 view) =>
            new MotorInput { Move = new float2(0f, 1f), ViewForward = view, Sprint = false };

        [Test]
        public void Glider_descends_slowly_and_is_carried_by_wind()
        {
            float3 up = new float3(0f, 1f, 0f);
            float3 facing = new float3(0f, 0f, 1f);
            float3 windVel = new float3(8f, 0f, 0f);
            MotorSettings settings = MotorSettings.Default;

            MotorState falling = SphericalMotor.Initial(up, facing);
            MotorState gliding = SphericalMotor.Initial(up, facing);
            var idle = new MotorInput { Move = float2.zero, ViewForward = facing };
            var glideInput = new GlideInput { Gliding = true, WindVelocity = windVel, UpdraftLiftSpeed = 0f };

            for (int i = 0; i < 120; i++)
            {
                falling = SphericalMotor.Step(settings, falling, idle, Airborne(), up, Dt);
                gliding = SphericalMotor.Step(settings, gliding, idle, Airborne(), up, Dt, false, float3.zero, in glideInput);
            }

            Assert.That(gliding.Gliding, Is.True);
            Assert.That(gliding.VerticalSpeed, Is.GreaterThanOrEqualTo(-GlideSettings.GlideSinkSpeed - 1e-4f));
            Assert.That(gliding.VerticalSpeed, Is.GreaterThan(falling.VerticalSpeed), "glider must fall much slower than freefall");
            Assert.That(gliding.PlanarVelocity.x, Is.EqualTo(windVel.x * GlideSettings.WindCarryFactor).Within(0.25f));
        }

        [Test]
        public void Glider_climbs_in_updraft_and_clamps_to_max_climb_speed()
        {
            float3 up = new float3(0f, 1f, 0f);
            MotorSettings settings = MotorSettings.Default;
            MotorState state = SphericalMotor.Initial(up, new float3(0f, 0f, 1f));
            var idle = new MotorInput { Move = float2.zero, ViewForward = new float3(0f, 0f, 1f) };
            var strongUpdraft = new GlideInput { Gliding = true, WindVelocity = float3.zero, UpdraftLiftSpeed = 12f };

            for (int i = 0; i < 60; i++)
            {
                state = SphericalMotor.Step(settings, state, idle, Airborne(), up, Dt, false, float3.zero, in strongUpdraft);
            }

            Assert.That(state.Gliding, Is.True);
            Assert.That(state.VerticalSpeed, Is.GreaterThan(0f));
            Assert.That(state.VerticalSpeed, Is.LessThanOrEqualTo(GlideSettings.MaxUpdraftClimbSpeed + 1e-4f));
        }

        [Test]
        public void Glider_cancels_when_touching_ground_or_rolling()
        {
            float3 up = new float3(0f, 1f, 0f);
            float3 fwd = new float3(0f, 0f, 1f);
            MotorSettings settings = MotorSettings.Default;
            MotorState airborne = SphericalMotor.Initial(up, fwd);
            var glide = new GlideInput { Gliding = true, WindVelocity = new float3(3f, 0f, 0f), UpdraftLiftSpeed = 0f };

            MotorState landed = SphericalMotor.Step(settings, airborne, MoveForward(fwd), FlatGround(up), up, Dt,
                false, float3.zero, in glide);
            Assert.That(landed.Grounded, Is.True);
            Assert.That(landed.Gliding, Is.False);

            MotorState rolled = SphericalMotor.Step(settings, airborne, MoveForward(fwd), Airborne(), up, Dt,
                isRolling: true, rollVelocity: fwd * 8f, in glide);
            Assert.That(rolled.Gliding, Is.False);
        }

        [Test]
        public void Glider_transports_facing_over_curved_planet_surface()
        {
            float3 dir = new float3(0f, 1f, 0f);
            float3 facing = new float3(0f, 0f, 1f);
            MotorSettings settings = MotorSettings.Default;
            MotorState state = SphericalMotor.Initial(dir, facing);
            var glide = new GlideInput { Gliding = true, WindVelocity = float3.zero, UpdraftLiftSpeed = 2f };

            float prevDot = 1f;
            for (int i = 0; i < 120; i++)
            {
                state = SphericalMotor.Step(settings, state, MoveForward(state.Facing), Airborne(), dir, Dt,
                    false, float3.zero, in glide);
                float3 nextDir = math.normalize(dir * R + state.PlanarVelocity * Dt);
                Assert.That(math.length(state.Facing), Is.EqualTo(1f).Within(1e-4f));
                Assert.That(math.abs(math.dot(state.Facing, state.Up)), Is.LessThan(1e-4f));
                Assert.That(math.dot(dir, nextDir), Is.GreaterThan(0.99f));
                prevDot = math.min(prevDot, math.dot(state.Facing, facing));
                facing = state.Facing;
                dir = nextDir;
            }

            Assert.That(prevDot, Is.GreaterThan(0.9f), "glide steering across curvature must never flip");
        }

        [Test]
        public void Legacy_Step_overloads_remain_backward_compatible()
        {
            float3 up = new float3(0f, 1f, 0f);
            float3 fwd = new float3(0f, 0f, 1f);
            MotorState initial = SphericalMotor.Initial(up, fwd);
            MotorState s6 = SphericalMotor.Step(MotorSettings.Default, initial, MoveForward(fwd), Airborne(), up, Dt);
            MotorState s8 = SphericalMotor.Step(MotorSettings.Default, initial, MoveForward(fwd), Airborne(), up, Dt, false, float3.zero);
            Assert.That(s6.Gliding, Is.False);
            Assert.That(s8.Gliding, Is.False);
        }

        [Test]
        public void Glide_enforces_contracts()
        {
            float3 up = new float3(0f, 1f, 0f);
            MotorState initial = SphericalMotor.Initial(up, new float3(0f, 0f, 1f));
            var input = new MotorInput { Move = float2.zero, ViewForward = new float3(0f, 0f, 1f) };

            var negUpdraft = new GlideInput { Gliding = true, WindVelocity = float3.zero, UpdraftLiftSpeed = -1f };
            Assert.Throws<ContractException>(() =>
                SphericalMotor.Step(MotorSettings.Default, initial, input, Airborne(), up, Dt, false, float3.zero, in negUpdraft));

            var nanWind = new GlideInput { Gliding = true, WindVelocity = new float3(float.NaN, 0f, 0f), UpdraftLiftSpeed = 0f };
            Assert.Throws<ContractException>(() =>
                SphericalMotor.Step(MotorSettings.Default, initial, input, Airborne(), up, Dt, false, float3.zero, in nanWind));
        }
    }
}
