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
    public class ManaTonicTests : IsolatedCampTests
    {
        FieldTrial field;
        FieldRules original;
        VisualElement ui;
        TonicStack Stock => field.Run.Inventory.ManaTonics;
        float oldStep;

        [UnitySetUp]
        public IEnumerator Load()
        {
            oldStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 0.1f;
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            field = Object.FindAnyObjectByType<FieldTrial>();
            ui = field.display.GetComponent<UIDocument>().rootVisualElement;
            original = field.rules;
            field.rules = Object.Instantiate(original);
            // Isolate the amount restored by each dose from passive recovery.
            field.rules.manaPerRestSecond = 0;
            field.SelectRole(ExplorerRole.Mage);
        }

        [TearDown]
        public void Restore()
        {
            Time.captureDeltaTime = oldStep;
            if (field && field.rules != original)
            {
                Object.Destroy(field.rules);
                field.rules = original;
            }
        }

        void PrepareMend(SpellArea area)
        {
            var spells = field.Spells;
            spells.Begin();
            spells.Choose((int)SpellEffect.Mend);
            spells.Choose((int)SpellTarget.Self);
            spells.Choose((int)area);
        }

        void Spend()
        {
            field.ApplyExplorerDamage(20, "Test");
            Assert.IsTrue(field.Spells.Cast(), field.Spells.Message);
        }

        [UnityTest]
        public IEnumerator ThreeDosesCompoundRefreshTheTimerAndReduceWeight()
        {
            field.Deploy();
            PrepareMend(SpellArea.Wide);
            Assert.AreEqual(3, Stock.Count);
            Assert.AreEqual(30, Stock.ResetSeconds);
            var gains = new[] { 40f, 36f, 32.4f };
            for (int i = 0; i < gains.Length; i++)
            {
                if (i > 0)
                    for (int frame = 0; frame < 65; frame++) yield return null;
                Spend();
                float before = field.explorer.Mana;
                Assert.AreEqual(gains[i], Stock.NextRecovery, 0.001f);
                Assert.IsTrue(field.UseManaTonic());
                Assert.AreEqual(before + gains[i], field.explorer.Mana, 0.001f);
                Assert.AreEqual(30, Stock.ResetIn);
                Assert.AreEqual(2 - i, Stock.Count);
                Assert.AreEqual(2.3f + (2 - i) * 0.1f, field.Run.Inventory.MassKg, 0.0001f);
                Assert.IsEmpty(field.Run.Inventory.Items);
                Assert.AreEqual(6, field.Spells.Cooldown);
                Assert.AreEqual(field.Spells.Prepared, field.Spells.LastCast);
            }
            Assert.IsFalse(field.UseManaTonic());
            Assert.AreEqual(70.4f, field.explorer.Mana, 0.001f);
            field.SetInventoryOpen(true, false);
            field.display.Render(field);
            Assert.AreEqual("Empty", ui.Q<Button>("use-tonic").text);
        }

        [UnityTest]
        public IEnumerator FullManaDoesNotWasteADoseAndOnlyActiveTimeResetsStrength()
        {
            field.rules.tonicResetSeconds = 2f;
            field.Deploy();
            Assert.IsFalse(field.UseManaTonic());
            Assert.AreEqual(3, Stock.Count);
            Assert.Zero(Stock.ResetIn);
            PrepareMend(SpellArea.Single);
            Spend();
            Assert.IsTrue(field.UseManaTonic());
            Assert.AreEqual(100, field.explorer.Mana);
            Assert.AreEqual(20, Stock.LastGain);
            Assert.AreEqual(36, Stock.NextRecovery);
            for (int i = 0; i < 8; i++) yield return null;
            float remaining = Stock.ResetIn;
            Assert.IsFalse(field.UseManaTonic());
            Assert.AreEqual(2, Stock.Count);
            Assert.AreEqual(remaining, Stock.ResetIn);
            field.SetPaused(true);
            for (int i = 0; i < 22; i++) yield return null;
            Assert.AreEqual(remaining, Stock.ResetIn);
            field.SetPaused(false);
            field.SetInventoryOpen(true);
            for (int i = 0; i < 16; i++) yield return null;
            Assert.Zero(Stock.ResetIn);
            Assert.AreEqual(40, Stock.NextRecovery);
            Assert.IsFalse(ui.Q<Button>("use-tonic").enabledSelf);
            field.SetInventoryOpen(false);
            PrepareMend(SpellArea.Wide);
            Spend();
            Assert.IsTrue(field.UseManaTonic());
            Assert.AreEqual(40, Stock.LastGain);
        }

        [Test]
        public void OnlyActiveMagesCanDrinkAndEachDeploymentRestocks()
        {
            field.Deploy();
            PrepareMend(SpellArea.Wide);
            Spend();
            field.Spells.Begin();
            Assert.IsFalse(field.UseManaTonic());
            field.Spells.Cancel();
            field.SetPaused(true);
            Assert.IsFalse(field.UseManaTonic());
            field.SetPaused(false);
            field.explorer.PlaceAt(field.transports[0].entry);
            field.Interact();
            Assert.IsTrue(field.Aboard);
            Assert.IsFalse(field.UseManaTonic());
            field.LeaveTransport();
            Assert.IsTrue(field.UseManaTonic());
            field.ApplyExplorerDamage(999, "Redeploy");
            Assert.Zero(Stock.Count);
            Assert.IsFalse(field.UseManaTonic());
            field.Deploy();
            Assert.AreEqual(3, Stock.Count);
            Assert.AreEqual(40, Stock.NextRecovery);
            Assert.Zero(Stock.ResetIn);
            VehicleTests.ReturnToCamp(field);
            Assert.Zero(Stock.Count);
            field.SelectRole(ExplorerRole.Fighter);
            field.Deploy();
            Assert.Zero(Stock.Count);
            Assert.AreEqual(2.3f, field.Run.Inventory.MassKg, 0.0001f);
            Assert.IsFalse(field.UseManaTonic());
            field.SetInventoryOpen(true);
            field.display.Render(field);
            Assert.AreEqual(DisplayStyle.None, ui.Q("tonic-row").style.display.value);
        }

        [UnityTest]
        public IEnumerator ShortcutAndPackButtonShareStockAndWheelKeepsItsNumberKeys()
        {
            field.Deploy();
            PrepareMend(SpellArea.Wide);
            Spend();
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var background = settings.backgroundBehavior;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                field.Spells.Begin();
                yield return PressTwo();
                Assert.AreEqual(SpellStep.Target, field.Spells.Step);
                Assert.AreEqual(3, Stock.Count);
                field.Spells.Cancel();
                yield return PressTwo();
                Assert.AreEqual(2, Stock.Count);
                Assert.AreEqual(94, field.explorer.Mana);
                field.SetInventoryOpen(true);
                field.display.Render(field);
                StringAssert.Contains("36 MP", ui.Q<Label>("tonic-detail").text);
                StringAssert.Contains("0.2 kg", ui.Q<Label>("tonic-count").text);
                var button = ui.Q<Button>("use-tonic");
                Assert.IsTrue(button.enabledSelf);
                using (var press = NavigationSubmitEvent.GetPooled())
                {
                    press.target = button;
                    button.SendEvent(press);
                }
                yield return null;
                Assert.AreEqual(1, Stock.Count);
                Assert.AreEqual(100, field.explorer.Mana);
                Assert.AreEqual(6, Stock.LastGain);
                Assert.IsFalse(button.enabledSelf);
                StringAssert.Contains("32.4 MP", ui.Q<Label>("tonic-detail").text);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = routing;
                settings.backgroundBehavior = background;
            }

            IEnumerator PressTwo()
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit2));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
        }
    }
}
