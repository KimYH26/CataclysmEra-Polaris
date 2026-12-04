using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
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
        public void OverweightSampleStaysAtItsSiteWhileThePlayerMakesRoom()
        {
            var pack = trial.Run.Inventory;
            var soil = GameObject.Find("Soil core");
            var rock = GameObject.Find("Rock fragment");
            trial.explorer.PlaceAt(soil.transform);
            trial.Interact();
            trial.explorer.PlaceAt(rock.transform);
            trial.explorer.Move(Vector2.right, Vector2.zero, false, 0.15f);
            var target = trial.NearestPickup();
            int revision = pack.Revision;
            trial.Interact();
            Assert.IsFalse(pack.IsFull);
            Assert.AreEqual(revision, pack.Revision);
            Assert.IsTrue(target.Available);
            Assert.AreEqual(1.4f, pack.SampleMassKg, 0.001f);
            Assert.AreEqual(3.4f, pack.MassKg, 0.001f);
            trial.display.Render(trial);
            var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
            StringAssert.Contains("Too heavy", ui.Q<Label>("notice").text);
            StringAssert.Contains("1.6 kg free", ui.Q<Label>("notice").text);
            trial.SetInventoryOpen(true);
            Assert.IsTrue(trial.Drop(pack.Items[0]));
            trial.SetInventoryOpen(false);
            Assert.AreSame(target, trial.NearestPickup());
            trial.Interact();
            Assert.IsFalse(target.Available);
            Assert.AreEqual("Rock fragment", pack.Items[0].Name);
            Assert.AreEqual(2.1f, pack.SampleMassKg, 0.001f);
            Assert.AreEqual(4.1f, pack.MassKg, 0.001f);
            Assert.IsTrue(soil.activeSelf);
        }

        [Test]
        public void ExactWeightLimitIsAllowedAndLossClearsTheLoad()
        {
            var run = new Expedition(100, 2, 1);
            run.Deploy();
            var light = new FieldSample("light", "Light", 0.9f, 10);
            Assert.IsTrue(run.Collect(light));
            Assert.IsFalse(run.Collect(new FieldSample("over", "Over", 2.11f, 20)));
            Assert.IsTrue(run.Collect(new FieldSample("rock", "Rock", 2.1f, 20)));
            Assert.AreEqual(3f, run.Inventory.WeightLimitKg);
            Assert.AreEqual(3f, run.Inventory.MassKg, 0.0001f);
            run.ApplyDamage(20);
            Assert.AreEqual(3f, run.Inventory.MassKg, 0.0001f);
            Assert.IsTrue(run.Drop(light));
            Assert.IsTrue(run.Collect(light));
            Assert.AreEqual(80f, light.Integrity);
            run.ApplyDamage(80);
            Assert.Zero(run.Inventory.MassKg);
            Assert.IsTrue(run.Deploy(3));
            Assert.AreEqual(4.5f, run.Inventory.WeightLimitKg);
            Assert.Zero(run.Inventory.LoadFraction);
        }

        [Test]
        public void SampleLoadScalesActualTravelAndDroppingItRestoresMovement()
        {
            float emptyWalk = Stride(false), emptySprint = Stride(true), emptyJump = JumpPeak();
            var pack = trial.Run.Inventory;
            trial.explorer.PlaceAt(GameObject.Find("Rock fragment").transform);
            trial.Interact();
            Assert.AreEqual(0.82f, pack.LoadFraction, 0.001f);
            float loadedWalk = Stride(false);
            Assert.That(loadedWalk / emptyWalk, Is.InRange(0.79f, 0.83f));
            Assert.Greater(Stride(true), loadedWalk * 1.4f);
            float loadedJump = JumpPeak();
            Assert.Less(loadedJump, emptyJump);
            trial.explorer.PlaceAt(trial.sampleCanister.transform);
            trial.Interact();
            Assert.AreEqual(2.9f, pack.SampleMassKg, 0.001f);
            Assert.AreEqual(4.9f, pack.MassKg, 0.001f);
            float heavyWalk = Stride(false);
            Assert.Less(heavyWalk, loadedWalk);
            Assert.AreEqual(heavyWalk, Stride(true), 0.01f);
            Assert.Less(JumpPeak(), loadedJump);
            trial.SetInventoryOpen(true);
            trial.display.Render(trial);
            var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
            StringAssert.Contains("Heavy (no sprint)", ui.Q<Label>("carry-weight").text);
            StringAssert.Contains("4.9 / 5.0 kg", ui.Q<Label>("pack-load").text);
            Assert.IsTrue(trial.Drop(pack.Items[0]));
            Assert.AreEqual(2.8f, pack.MassKg, 0.001f);
            Assert.IsTrue(trial.Drop(pack.Items[0]));
            trial.SetInventoryOpen(false);
            Assert.AreEqual(emptySprint, Stride(true), 0.01f);
            Assert.AreEqual(emptyJump, JumpPeak(), 0.02f);
        }

        void GroundAtInsertion()
        {
            trial.explorer.PlaceAt(trial.insertion);
            for (int i = 0; i < 24; i++) trial.explorer.Move(Vector2.zero, Vector2.zero, false, 0.02f);
        }

        [Test]
        public void HalfLoadKeepsNormalMovementAndNinetyPercentStopsSprinting()
        {
            float sprint = Stride(true), jump = JumpPeak();
            Assert.AreEqual(2f, trial.Run.Inventory.MassKg, 0.001f);
            Assert.IsTrue(trial.Run.Collect(new FieldSample("half", "Half load", 0.5f, 10)));
            Assert.AreEqual(sprint, Stride(true), 0.01f);
            Assert.AreEqual(jump, JumpPeak(), 0.02f);
            var below = new FieldSample("below", "Below threshold", 1.99f, 10);
            Assert.IsTrue(trial.Run.Collect(below));
            Assert.Greater(Stride(true), Stride(false) * 1.4f);
            Assert.IsTrue(trial.Run.Drop(below));
            Assert.IsTrue(trial.Run.Collect(new FieldSample("threshold", "At threshold", 2f, 10)));
            Assert.AreEqual(Stride(false), Stride(true), 0.01f);
            trial.Weapon.Advance(0.25f, false, true, false);
            Assert.AreEqual(4.475f, trial.Run.Inventory.MassKg, 0.001f);
            Assert.Greater(Stride(true), Stride(false) * 1.4f);
        }

        float Stride(bool sprint)
        {
            GroundAtInsertion();
            var start = trial.explorer.transform.position;
            for (int i = 0; i < 8; i++) trial.explorer.Move(Vector2.right, Vector2.zero, sprint, 0.02f);
            return Vector3.ProjectOnPlane(trial.explorer.transform.position - start, Vector3.up).magnitude;
        }

        float JumpPeak()
        {
            GroundAtInsertion();
            float floor = trial.explorer.transform.position.y, peak = floor;
            for (int i = 0; i < 65; i++)
            {
                trial.explorer.Move(Vector2.zero, Vector2.zero, false, 0.02f, i == 0);
                peak = Mathf.Max(peak, trial.explorer.transform.position.y);
            }
            return peak - floor;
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
            Assert.AreEqual(80,trial.Run.Inventory.Items[0].Integrity);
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
            Assert.AreEqual(100,trial.Run.Inventory.Items[0].Integrity);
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

        [Test]
        public void PackCapacityProtectsThirdPickupAndReportTotalsTwoSamples()
        {
            TakeSample();
            WalkTo(-6,-2.8f);
            WalkTo(-6,7);
            trial.Interact();
            var pack = trial.Run.Inventory;
            Assert.AreEqual(2, pack.Items.Count);
            Assert.AreEqual(2.2f, pack.SampleMassKg, 0.01f);
            Assert.AreEqual(4.2f, pack.MassKg, 0.01f);
            WalkTo(-6,12.2f);
            WalkTo(4.8f,12.2f);
            var third = trial.NearestPickup();
            trial.Interact();
            Assert.IsTrue(third.Available);
            Assert.AreEqual(2, pack.Items.Count);
            trial.Run.ApplyDamage(20);
            Assert.AreEqual(80, pack.Items[0].Integrity);
            Assert.AreEqual(80, pack.Items[1].Integrity);
            Assert.AreEqual(100, third.Sample.Integrity);
            WalkTo(4.8f,16);
            WalkTo(0,17);
            trial.Interact();
            Assert.AreEqual(168,trial.Run.ResearchValue);
        }

        [Test]
        public void DroppingAndRecoveringPreservesTheSameDamagedSample()
        {
            TakeSample();
            WalkTo(-3,-2.8f);
            trial.Run.ApplyDamage(20);
            var item = trial.Run.Inventory.Items[0];
            trial.SetInventoryOpen(true);
            trial.display.Render(trial);
            var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
            StringAssert.Contains("Integrity 80%", ui.Q<Label>(className: "pack-details").text);
            Assert.IsTrue(trial.Drop(item));
            Assert.IsFalse(trial.Drop(item));
            Assert.AreSame(item, trial.NearestPickup().Sample);
            trial.Interact();
            Assert.IsEmpty(trial.Run.Inventory.Items);
            trial.Run.ApplyDamage(20);
            trial.SetInventoryOpen(false);
            trial.Interact();
            Assert.AreSame(item, trial.Run.Inventory.Items[0]);
            Assert.AreEqual(80, item.Integrity);
        }

        [Test]
        public void ExposureContinuesInPackAndLossResetsItForTheNextRun()
        {
            TakeSample();
            WalkTo(-1.7f,-2.8f);
            WalkTo(-1.7f,5);
            trial.SetInventoryOpen(true);
            for (int i = 0; i < 5; i++) trial.ResolveHazard(i * 2f);
            Assert.AreEqual(ExpeditionPhase.Lost, trial.Run.Phase);
            Assert.IsFalse(trial.InventoryOpen);
            Assert.IsEmpty(trial.Run.Inventory.Items);
            trial.Deploy();
            TakeSample();
            Assert.AreEqual(100, trial.Run.Inventory.Items[0].Integrity);
        }

        [Test]
        public void GroundedJumpLandsAndIgnoresAnotherPressInMidair()
        {
            var explorer = trial.explorer;
            var body = explorer.GetComponent<CharacterController>();
            for (int i = 0; i < 30; i++) explorer.Move(Vector2.zero, Vector2.zero, false, 0.02f);
            Assert.IsTrue(body.isGrounded);
            float floor = explorer.transform.position.y;
            float peak = floor;
            for (int i = 0; i < 65; i++)
            {
                explorer.Move(Vector2.zero, Vector2.zero, false, 0.02f, i == 0 || i == 14);
                peak = Mathf.Max(peak, explorer.transform.position.y);
            }
            Assert.That(peak - floor, Is.InRange(0.9f, 1.3f));
            Assert.IsTrue(body.isGrounded);
            Assert.AreEqual(floor, explorer.transform.position.y, 0.03f);
            explorer.Move(Vector2.right, Vector2.zero, true, 0.02f, true);
            Assert.Greater(explorer.transform.position.y, floor + 0.05f);
        }

        [UnityTest]
        public IEnumerator TabOpensPackAndSpaceJumpsOnlyAfterClosingIt()
        {
            // Batch-mode runs have no focused Game view to receive the synthetic keyboard.
            var settings = InputSystem.settings;
            var previousRouting = settings.editorInputBehaviorInPlayMode;
            var previousFocus = settings.backgroundBehavior;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            float previousStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                var explorer = trial.explorer;
                for (int i = 0; i < 30; i++) explorer.Move(Vector2.zero, Vector2.zero, false, 0.02f);
                float floor = explorer.transform.position.y;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
                yield return null;
                yield return null;
                Assert.IsTrue(trial.InventoryOpen);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return null;
                yield return null;
                Assert.AreEqual(floor, explorer.transform.position.y, 0.03f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                yield return null;
                yield return null;
                Assert.IsFalse(trial.InventoryOpen);
                Assert.IsFalse(trial.Paused);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return null;
                yield return null;
                Assert.Greater(explorer.transform.position.y, floor + 0.01f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                Time.captureDeltaTime = previousStep;
                settings.editorInputBehaviorInPlayMode = previousRouting;
                settings.backgroundBehavior = previousFocus;
            }
        }
    }
}
