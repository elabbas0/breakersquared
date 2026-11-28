using Breaker.Vehicle.Sim;
using NUnit.Framework;

namespace Breaker.Tests
{
    public class SteeringTests
    {
        [Test]
        public void Ackermann_InnerWheelTurnsMore()
        {
            Steering.Ackermann(0.4f, 2.6f, 1.55f, 1f, out float left, out float right);
            Assert.Greater(right, 0.4f);
            Assert.Less(left, 0.4f);
            Assert.Greater(left, 0f);

            Steering.Ackermann(-0.4f, 2.6f, 1.55f, 1f, out left, out right);
            Assert.Less(left, -0.4f);
            Assert.Greater(right, -0.4f);
        }

        [Test]
        public void Ackermann_ZeroFactorIsParallel()
        {
            Steering.Ackermann(0.3f, 2.6f, 1.55f, 0f, out float left, out float right);
            Assert.AreEqual(0.3f, left);
            Assert.AreEqual(0.3f, right);
        }
    }
}
