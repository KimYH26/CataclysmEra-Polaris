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
    public class HealthTonicTests : IsolatedCampTests
    {
        FieldTrial field;
        VisualElement ui;
        float oldStep;
        TonicStack Health => field.Run.Inventory.HealthTonics;
        TonicStack Mana => field.Run.Inventory.ManaTonics;

        [UnitySetUp]
        public IEnumerator Load()
        {
            oldStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 0.1f;
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            field = Object.FindAnyObjectByType<FieldTrial>();
            ui = field.display.GetComponent<UIDocument>().rootVisualElement;
        }

        [TearDown]
        public void RestoreTime() => Time.captureDeltaTime = oldStep;

        [Test]
        public void FighterUsesThreeDosesWithoutRoundingOrRepairingSamples()
        {
            field.Deploy();
            Assert.AreEqual(3, Health.Count);
            Assert.Zero(Mana.Count);
            Assert.AreEqual(2.6f, field.Run.Inventory.MassKg, 0.0001f);
            Assert.IsFalse(field.UseHealthTonic());
            Assert.AreEqual(3, Health.Count);
            Assert.Zero(Health.ResetIn);
            var sample = new FieldSample("test", "Test", 0.2f, 10);
            Assert.IsTrue(field.Run.Collect(sample));
            foreach (float amount in new[] { 40f, 36f, 32.4f })
            {
                field.ApplyExplorerDamage(45, "Test");
                float before = field.Run.Health;
                float integrity = sample.Integrity;
                float mass = field.Run.Inventory.MassKg;
                Assert.IsTrue(field.UseHealthTonic());
                Assert.AreEqual(before + amount, field.Run.Health, 0.0001f);
                Assert.AreEqual(amount, Health.LastGain, 0.0001f);
                Assert.AreEqual(30, Health.ResetIn);
                Assert.AreEqual(integrity, sample.Integrity);
                Assert.AreEqual(mass - 0.1f, field.Run.Inventory.MassKg, 0.0001f);
            }
            Assert.AreEqual(73.4f, field.Run.Health, 0.0001f);
            Assert.Zero(Health.Count);
            Assert.IsFalse(field.UseHealthTonic());
            field.SetInventoryOpen(true, false);
            field.display.Render(field);
            Assert.AreEqual("Empty", ui.Q<Button>("use-health-tonic").text);
        }

        [UnityTest]
        public IEnumerator MageHasIndependentHealthAndManaTimers()
        {
            var original = field.rules;
            field.rules = Object.Instantiate(original);
            try
            {
                field.rules.tonicResetSeconds = 2;
                field.SelectRole(ExplorerRole.Mage);
                field.Deploy();
                Assert.AreEqual(2.9f, field.Run.Inventory.MassKg, 0.0001f);
                field.ApplyExplorerDamage(80, "Test");
                field.Spells.Begin();
                field.Spells.Choose((int)SpellEffect.Mend);
                field.Spells.Choose((int)SpellTarget.Self);
                field.Spells.Choose((int)SpellArea.Wide);
                Assert.IsTrue(field.Spells.Cast());
                float manaBefore = field.explorer.Mana;
                Assert.IsTrue(field.UseHealthTonic());
                Assert.AreEqual(manaBefore, field.explorer.Mana);
                Assert.AreEqual(36, Health.NextRecovery);
                Assert.AreEqual(40, Mana.NextRecovery);
                for (int i = 0; i < 12; i++) yield return null;
                float hp = field.Run.Health;
                Assert.IsTrue(field.UseManaTonic());
                Assert.AreEqual(hp, field.Run.Health);
                field.SetPaused(true);
                float remaining = Health.ResetIn;
                for (int i = 0; i < 22; i++) yield return null;
                Assert.AreEqual(remaining, Health.ResetIn);
                field.SetPaused(false);
                for (int i = 0; i < 11; i++) yield return null;
                Assert.AreEqual(40, Health.NextRecovery);
                Assert.Zero(Health.ResetIn);
                Assert.AreEqual(36, Mana.NextRecovery);
                Assert.Greater(Mana.ResetIn, 0);
                Assert.IsTrue(field.UseHealthTonic());
                Assert.AreEqual(field.Run.MaxHealth, field.Run.Health);
                Assert.AreEqual(36, Health.NextRecovery);
                Assert.AreEqual(1, Health.Count);
                Assert.AreEqual(2, Mana.Count);
            }
            finally
            {
                Object.Destroy(field.rules);
                field.rules = original;
            }
        }

        [Test]
        public void PauseBoardingLossAndExtractionCannotConsumeOrCarryOverDoses()
        {
            field.Deploy();
            field.ApplyExplorerDamage(60, "Test");
            field.SetPaused(true);
            Assert.IsFalse(field.UseHealthTonic());
            field.SetPaused(false);
            field.explorer.PlaceAt(field.transports[0].entry);
            field.Interact();
            Assert.IsTrue(field.Aboard);
            Assert.IsFalse(field.UseHealthTonic());
            field.LeaveTransport();
            Assert.IsTrue(field.UseHealthTonic());
            field.ApplyExplorerDamage(999, "Test");
            Assert.Zero(Health.Count);
            Assert.IsFalse(field.UseHealthTonic());
            Assert.Zero(field.Run.Health);
            field.Deploy();
            Assert.AreEqual(3, Health.Count);
            Assert.Zero(Health.ResetIn);
            Assert.AreEqual(40, Health.NextRecovery);
            VehicleTests.ReturnToCamp(field);
            Assert.Zero(Health.Count);
            Assert.IsFalse(field.UseHealthTonic());
        }

        [UnityTest]
        public IEnumerator PackButtonClampsHealingAndDoesNotWasteAFullHealthDose()
        {
            field.Deploy();
            field.ApplyExplorerDamage(7, "Test");
            field.SetInventoryOpen(true);
            field.display.Render(field);
            var button = ui.Q<Button>("use-health-tonic");
            Assert.IsTrue(button.enabledSelf);
            using (var press = NavigationSubmitEvent.GetPooled())
            {
                press.target = button;
                button.SendEvent(press);
            }
            yield return null;
            Assert.AreEqual(100, field.Run.Health);
            Assert.AreEqual(7, Health.LastGain);
            Assert.IsFalse(button.enabledSelf);
            Assert.IsFalse(field.UseHealthTonic());
            Assert.AreEqual(2, Health.Count);
            StringAssert.Contains("36 HP", ui.Q<Label>("health-tonic-detail").text);
            StringAssert.Contains("0.2 kg", ui.Q<Label>("health-tonic-count").text);
        }

        [UnityTest]
        public IEnumerator ThreeSelectsInWheelAndDrinksInField()
        {
            field.SelectRole(ExplorerRole.Mage);
            field.Deploy();
            field.ApplyExplorerDamage(50, "Test");
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var background = settings.backgroundBehavior;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                field.Spells.Begin();
                yield return PressThree();
                Assert.AreEqual(SpellStep.Target, field.Spells.Step);
                Assert.AreEqual(3, Health.Count);
                field.Spells.Cancel();
                yield return PressThree();
                Assert.AreEqual(90, field.Run.Health);
                Assert.AreEqual(2, Health.Count);
                Assert.AreEqual(3, Mana.Count);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = routing;
                settings.backgroundBehavior = background;
            }

            IEnumerator PressThree()
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit3));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
        }
    }
}
