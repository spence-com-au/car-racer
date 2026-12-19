using System.Collections;
using CarRacer.Core.Driving;
using CarRacer.Game.Driving;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CarRacer.Tests
{
    /// <summary>The Settings choice of steering sensitivity reaches the touch controls of a car already on the track.</summary>
    public class PlayerCarInputTests
    {
        private int _sensitivity;
        private GameObject _input;

        [SetUp]
        public void SetUp() => _sensitivity = PlayerCarInput.SteeringSensitivityStep;

        [TearDown]
        public void TearDown()
        {
            CycleTo(_sensitivity);
            if (_input != null)
            {
                Object.Destroy(_input);
            }
        }

        [UnityTest]
        public IEnumerator TheSteeringSensitivityScalesTheDragForFullLock()
        {
            CycleTo(SteeringSensitivity.DefaultStep);
            _input = new GameObject("Player input", typeof(PlayerCarInput));
            var input = _input.GetComponent<PlayerCarInput>();
            yield return null;
            float normal = input.Layout.SteerRange;

            PlayerCarInput.CycleSteeringSensitivity();
            yield return null;
            Assert.AreEqual("Steering sensitivity: High", PlayerCarInput.SteeringSensitivityLabel);
            Assert.AreEqual(normal * SteeringSensitivity.FullLockScale(PlayerCarInput.SteeringSensitivityStep), input.Layout.SteerRange, 0.01f);

            PlayerCarInput.CycleSteeringSensitivity();
            yield return null;
            Assert.AreEqual("Steering sensitivity: Low", PlayerCarInput.SteeringSensitivityLabel);
            Assert.Greater(input.Layout.SteerRange, normal);
        }

        private static void CycleTo(int step)
        {
            while (PlayerCarInput.SteeringSensitivityStep != step)
            {
                PlayerCarInput.CycleSteeringSensitivity();
            }
        }
    }
}
