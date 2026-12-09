using NUnit.Framework;

namespace MujocoQuest.Tests
{
    public sealed class MujocoVersionTests
    {
        [Test]
        public void NativeVersionMatchesMujoco410() =>
            Assert.That(MujocoSmoke.NativeVersion, Is.EqualTo(4_001_000));
    }
}
