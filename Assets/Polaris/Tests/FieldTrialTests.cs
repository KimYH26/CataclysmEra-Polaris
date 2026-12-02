using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Polaris.Tests
{
    public class FieldTrialTests
    {
        FieldTrial trial;

        [UnitySetUp]
        public IEnumerator LoadMap()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            trial = Object.FindAnyObjectByType<FieldTrial>();
            Assert.AreEqual(ExpeditionPhase.Briefing, trial.Run.Phase);
            trial.Deploy();
        }

        void WalkTo(float x, float z)
        {
            var target = new Vector2(x,z);
            var player = trial.explorer;
            for (int step = 0; step < 450; ++step)
            {
                var p = player.transform.position;
                var delta = target - new Vector2(p.x,p.z);
                if (delta.magnitude < 0.12f) return;
                player.Move(delta.normalized, Vector2.zero, false, 0.02f);
            }
            Assert.Fail($"Route blocked before reaching ({x},{z}), at {player.transform.position}");
        }

        void TakeSample()
        {
            trial.Interact();
            Assert.IsFalse(trial.Run.CarriesSample, "Too far from the sample");
            WalkTo(0,-2.8f);
            trial.Interact();
            trial.Interact();
            Assert.IsTrue(trial.Run.CarriesSample);
            Assert.IsFalse(trial.sampleCanister.activeSelf);
        }

        [Test]
        public void DamagedSampleScoresOnceAndReportMatches()
        {
            TakeSample();
            WalkTo(-1.7f,-2.8f);
            WalkTo(-1.7f,5);
            trial.ResolveHazard(5f);
            trial.ResolveHazard(5.1f);
            Assert.AreEqual(80,trial.Run.Health);
            Assert.AreEqual(80,trial.Run.Integrity);
            WalkTo(-1.7f,16.8f);
            WalkTo(0,17);
            trial.Interact();
            trial.Interact();
            Assert.AreEqual(ExpeditionPhase.Extracted,trial.Run.Phase);
            Assert.AreEqual(96,trial.Run.ResearchValue);
            Assert.IsFalse(trial.Run.ApplyDamage(20));
            trial.display.Render(trial);
            var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
            StringAssert.Contains("96 of 120",ui.Q<Label>("description").text);
        }

        [Test]
        public void WestBypassPreservesIntegrity()
        {
            TakeSample();
            WalkTo(-6,-2.8f);
            for (int z = -2; z <= 15; ++z)
            {
                WalkTo(-6,z);
                trial.ResolveHazard(z+3);
            }
            WalkTo(0,15);
            WalkTo(0,17);
            trial.Interact();
            Assert.AreEqual(ExpeditionPhase.Extracted,trial.Run.Phase);
            Assert.AreEqual(100,trial.Run.Integrity);
            Assert.AreEqual(120,trial.Run.ResearchValue);
        }

        [Test]
        public void RepeatedExposureEndsRunAndNewTrialResetsIt()
        {
            TakeSample();
            WalkTo(-1.7f,-2.8f);
            WalkTo(-1.7f,5);
            for (int i=0; i<5; ++i) trial.ResolveHazard(i*2);
            Assert.AreEqual(ExpeditionPhase.Lost,trial.Run.Phase);
            Assert.AreEqual(0,trial.Run.Health);
            Assert.AreEqual(0,trial.Run.ResearchValue);
            Assert.IsFalse(trial.Run.Extract());
            trial.Deploy();
            Assert.IsTrue(trial.sampleCanister.activeSelf);
            Assert.IsFalse(trial.Run.CarriesSample);
            Assert.AreEqual(100,trial.Run.Health);
        }

        [Test]
        public void EmptyExtractionAwardsNoResearch()
        {
            WalkTo(-6,-8);
            WalkTo(-6,16);
            WalkTo(0,17);
            trial.Interact();
            Assert.AreEqual(ExpeditionPhase.Extracted,trial.Run.Phase);
            Assert.AreEqual(0,trial.Run.ResearchValue);
        }
    }
}
