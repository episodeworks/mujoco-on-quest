#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MujocoQuest.Tests
{
    public sealed class MujocoSmokeTests
    {
        [UnityTest]
        public IEnumerator BoxFallsAndSettlesOnNativeGround()
        {
            var scene = EditorSceneManager.LoadSceneAsyncInPlayMode(
                MujocoSmoke.ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            yield return scene;
            var smoke = Object.FindFirstObjectByType<MujocoSmoke>();
            Assert.That(smoke, Is.Not.Null);
            float deadline = Time.realtimeSinceStartup + 15;
            double highestZ = smoke.BoxZ;
            double fastestFall = 0;
            while (smoke.SimulatedSeconds < 2 && Time.realtimeSinceStartup < deadline)
            {
                highestZ = System.Math.Max(highestZ, smoke.BoxZ);
                fastestFall = System.Math.Min(fastestFall, smoke.VerticalVelocity);
                yield return new WaitForFixedUpdate();
            }

            var final = (smoke.SimulatedSeconds, smoke.BoxZ, smoke.VerticalVelocity, smoke.Steps);
            yield return SceneManager.UnloadSceneAsync(smoke.gameObject.scene);
            Assert.That(final.SimulatedSeconds, Is.InRange(2, 2.1));
            Assert.That(final.Steps, Is.GreaterThan(0));
            Assert.That(highestZ, Is.EqualTo(0.5).Within(0.08));
            Assert.That(fastestFall, Is.LessThan(-1), "Box should gain downward velocity.");
            Assert.That(final.BoxZ, Is.EqualTo(MujocoSmoke.BoxHalfSize).Within(0.01));
            Assert.That(final.VerticalVelocity, Is.EqualTo(0).Within(0.02));
        }
    }
}
#endif
