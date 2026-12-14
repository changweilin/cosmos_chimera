using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Player.Tests
{
    public sealed class JumpBufferTests
    {
        [Test]
        public void Default_buffer_is_not_pending()
        {
            var buffer = new JumpBuffer();
            Assert.That(buffer.IsPending(0f), Is.False);
            Assert.That(buffer.IsPending(10f), Is.False);
            Assert.That(buffer.IsPending(-1f), Is.False);
        }

        [Test]
        public void Press_is_pending_through_window_inclusive_then_expires()
        {
            var buffer = new JumpBuffer();
            const float pressedAt = 1.0f;
            buffer.Press(pressedAt);

            Assert.That(buffer.IsPending(pressedAt), Is.True, "pending at press time");
            Assert.That(buffer.IsPending(pressedAt + JumpBuffer.WindowSeconds * 0.5f), Is.True, "pending mid-window");
            Assert.That(buffer.IsPending(pressedAt + JumpBuffer.WindowSeconds), Is.True, "pending at inclusive boundary");
            Assert.That(buffer.IsPending(pressedAt + JumpBuffer.WindowSeconds + 0.001f), Is.False, "expired past window");
        }

        [Test]
        public void Consume_clears_pending_until_next_press()
        {
            var buffer = new JumpBuffer();
            buffer.Press(2.0f);
            Assert.That(buffer.IsPending(2.05f), Is.True);

            buffer.Consume();
            Assert.That(buffer.IsPending(2.0f), Is.False);
            Assert.That(buffer.IsPending(2.05f), Is.False);

            // Re-pressing restarts the window cleanly.
            buffer.Press(5.0f);
            Assert.That(buffer.IsPending(5.0f + JumpBuffer.WindowSeconds - 1e-4f), Is.True);
            Assert.That(buffer.IsPending(5.0f + JumpBuffer.WindowSeconds + 0.001f), Is.False);
        }

        [Test]
        public void Later_press_restarts_window_from_new_timestamp()
        {
            var buffer = new JumpBuffer();
            buffer.Press(1.0f);
            buffer.Press(1.1f);

            Assert.That(buffer.IsPending(1.0f + JumpBuffer.WindowSeconds + 0.05f), Is.True,
                "second press extended the window to 1.25s");
            Assert.That(buffer.IsPending(1.1f + JumpBuffer.WindowSeconds + 0.001f), Is.False);
        }

        [Test]
        public void Non_finite_timestamps_violate_contract()
        {
            var buffer = new JumpBuffer();
            Assert.Throws<ContractException>(() => buffer.Press(float.NaN));
            Assert.Throws<ContractException>(() => buffer.Press(float.PositiveInfinity));
            Assert.Throws<ContractException>(() => buffer.Press(float.NegativeInfinity));

            buffer.Press(0f);
            Assert.Throws<ContractException>(() => buffer.IsPending(float.NaN));
            Assert.Throws<ContractException>(() => buffer.IsPending(float.PositiveInfinity));
            Assert.Throws<ContractException>(() => buffer.IsPending(float.NegativeInfinity));
        }
    }
}
