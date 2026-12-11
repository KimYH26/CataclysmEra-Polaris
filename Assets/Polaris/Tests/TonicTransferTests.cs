using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Polaris.Tests
{
    public class TonicTransferTests : IsolatedCampTests
    {
        FieldTrial field;
        VisualElement ui;
        FieldInventory Pack => field.Run.Inventory;
        TonicStack Health => Pack.HealthTonics;
        TonicStack Mana => Pack.ManaTonics;

        [UnitySetUp]
        public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            field = Object.FindAnyObjectByType<FieldTrial>();
            ui = field.display.GetComponent<UIDocument>().rootVisualElement;
        }

        void Deploy(ExplorerRole role)
        {
            field.SelectRole(role);
            field.Deploy();
            field.SetInventoryOpen(true);
            field.display.Render(field);
        }

        void Submit(string id, int quantity)
        {
            ui.Q<SliderInt>(id + "-count").value = quantity;
            field.display.Render(field);
            var button = ui.Q<Button>(id);
            Assert.IsTrue(button.enabledInHierarchy, id);
            StringAssert.Contains(quantity.ToString(), button.text);
            using var press = NavigationSubmitEvent.GetPooled();
            press.target = button;
            button.SendEvent(press);
        }

        [UnityTest]
        public IEnumerator BothPackRowsMoveExactAmountsAndRefreshWeightWhileFull()
        {
            Deploy(ExplorerRole.Mage);
            yield return null;
            float initial = Pack.MassKg;
            Submit("health-tonic-drop", 2);
            yield return null;
            Assert.AreEqual(1, Health.Count);
            Assert.AreEqual(2, field.NearbyTonicCount(Health));
            StringAssert.Contains("2.7 /", ui.Q<Label>("pack-load").text);
            Submit("tonic-drop", 3);
            yield return null;
            Assert.Zero(Mana.Count);
            Assert.AreEqual(3, field.NearbyTonicCount(Mana));
            Assert.AreEqual(initial - 0.5f, Pack.MassKg, 0.0001f);
            Assert.AreEqual(DisplayStyle.None, ui.Q("tonic-drop-row").style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, ui.Q("tonic-take-row").style.display.value);
            Submit("tonic-take", 2);
            yield return null;
            Submit("health-tonic-take", 1);
            yield return null;
            Assert.AreEqual(2, Health.Count);
            Assert.AreEqual(2, Mana.Count);
            Assert.AreEqual("Ground ×1", ui.Q<Label>("health-tonic-ground").text);
            Assert.AreEqual("Ground ×1", ui.Q<Label>("tonic-ground").text);
            StringAssert.Contains("2.7 /", ui.Q<Label>("pack-load").text);
            Assert.AreEqual(initial - 0.2f, Pack.MassKg, 0.0001f);
            Assert.IsEmpty(Pack.Items);
        }

        [Test]
        public void WeightLimitsPartialRecoveryAndInteractionLeavesTheRemainder()
        {
            Deploy(ExplorerRole.Fighter);
            Assert.IsTrue(field.DropTonics(Health, 3));
            var ballast = new FieldSample("ballast", "Ballast", Pack.WeightLimitKg - Pack.MassKg - 0.15f, 0);
            Assert.IsTrue(field.Run.Collect(ballast));
            while (!Pack.IsFull)
                Assert.IsTrue(field.Run.Collect(new FieldSample("filler" + Pack.Items.Count, "Filler", 0, 0)));
            Assert.IsFalse(field.PickUpTonics(Health, 2));
            Assert.AreEqual(3, field.NearbyTonicCount(Health));
            field.SetInventoryOpen(false);
            field.display.Render(field);
            StringAssert.Contains("Take 1 of 3", ui.Q<Label>("notice").text);
            field.Interact();
            Assert.AreEqual(1, Health.Count);
            Assert.AreEqual(2, field.NearbyTonicCount(Health));
            Assert.AreEqual(Pack.WeightLimitKg - 0.05f, Pack.MassKg, 0.0001f);
            field.SetInventoryOpen(true);
            field.display.Render(field);
            Assert.IsFalse(ui.Q<Button>("health-tonic-take").enabledSelf);
            Assert.IsTrue(field.Run.Drop(ballast));
            Assert.IsTrue(field.PickUpTonics(Health, 2));
            Assert.AreEqual(3, Health.Count);
            Assert.Zero(field.NearbyTonicCount(Health));
            Assert.IsNull(GameObject.Find("Dropped health tonic"));
        }

        [Test]
        public void InvalidTransfersAndDistantPilesCannotChangeThePack()
        {
            Deploy(ExplorerRole.Fighter);
            Assert.IsFalse(field.DropTonics(Health, 0));
            Assert.IsFalse(field.DropTonics(Health, -1));
            Assert.IsFalse(field.DropTonics(Health, 4));
            Assert.IsFalse(field.DropTonics(Mana, 1));
            Assert.IsFalse(field.DropTonics(new TonicStack(), 1));
            Assert.IsTrue(field.DropTonics(Health, 1));
            Assert.IsTrue(field.DropTonics(Health, 2));
            Assert.AreEqual(3, field.NearbyTonicCount(Health));
            Assert.IsFalse(field.PickUpTonics(Health, 0));
            Assert.IsFalse(field.PickUpTonics(Health, -1));
            Assert.IsFalse(field.PickUpTonics(Health, 4));
            field.explorer.PlaceAt(field.transports[0].entry);
            Assert.Zero(field.NearbyTonicCount(Health));
            Assert.IsFalse(field.PickUpTonics(Health, 1));
            field.explorer.PlaceAt(field.insertion);
            field.SetInventoryOpen(false);
            Assert.IsFalse(field.PickUpTonics(Health, 1));
            field.SetPaused(true);
            Assert.IsFalse(field.PickUpTonics(Health, 1));
            field.SetPaused(false);
            field.Interact();
            Assert.AreEqual(3, Health.Count);
            Assert.Zero(field.NearbyTonicCount(Health));
        }

        [UnityTest]
        public IEnumerator EmptyingBothStacksDoesNotResetOrStopTheirRecoveryTimers()
        {
            Deploy(ExplorerRole.Mage);
            field.SetInventoryOpen(false);
            field.ApplyExplorerDamage(80, "Test");
            field.Spells.Begin();
            field.Spells.Choose((int)SpellEffect.Mend);
            field.Spells.Choose((int)SpellTarget.Self);
            field.Spells.Choose((int)SpellArea.Wide);
            Assert.IsTrue(field.Spells.Cast());
            Assert.IsTrue(field.UseHealthTonic());
            Assert.IsTrue(field.UseManaTonic());
            field.SetInventoryOpen(true);
            Assert.IsTrue(field.DropTonics(Health, 2));
            Assert.IsTrue(field.DropTonics(Mana, 2));
            yield return null;
            yield return null;
            Assert.Less(Health.ResetIn, Health.ResetSeconds);
            float timer = Mana.ResetIn;
            Assert.IsTrue(field.PickUpTonics(Health, 1));
            Assert.IsTrue(field.PickUpTonics(Mana, 2));
            Assert.AreEqual(timer, Mana.ResetIn);
            Assert.AreEqual(36, Health.NextRecovery);
            Assert.AreEqual(36, Mana.NextRecovery);
            Assert.IsTrue(field.UseHealthTonic());
            Assert.AreEqual(32.4f, Health.NextRecovery, 0.001f);
            Assert.IsTrue(field.PickUpTonics(Health, 1));
            Assert.AreEqual(32.4f, Health.NextRecovery, 0.001f);
            Assert.AreEqual(36, Mana.NextRecovery);
        }

        [Test]
        public void ARequestedSampleKeepsPriorityAfterDroppingEnoughWeight()
        {
            Deploy(ExplorerRole.Fighter);
            field.SetInventoryOpen(false);
            field.explorer.PlaceAt(field.sampleCanister.transform);
            float ballast = Pack.WeightLimitKg - Pack.MassKg - field.rules.stationSampleMassKg + 0.1f;
            Assert.IsTrue(field.Run.Collect(new FieldSample("ballast", "Ballast", ballast, 0)));
            field.SetInventoryOpen(true);
            Assert.IsTrue(field.DropTonics(Health, 2));
            field.SetInventoryOpen(false);
            field.display.Render(field);
            StringAssert.Contains("Collect Station specimen", ui.Q<Label>("notice").text);
            field.Interact();
            Assert.AreEqual(2, Pack.Items.Count);
            Assert.AreEqual(2, field.NearbyTonicCount(Health));
        }

        [Test]
        public void OneChoiceCanCollectFromTwoNearbyPilesWithoutDuplicatingBottles()
        {
            Deploy(ExplorerRole.Mage);
            Assert.IsTrue(field.DropTonics(Mana, 1));
            var marker = new GameObject("Second drop position").transform;
            try
            {
                marker.SetPositionAndRotation(field.insertion.position + Vector3.right, field.insertion.rotation);
                field.explorer.PlaceAt(marker);
                Physics.SyncTransforms();
                Assert.IsTrue(field.DropTonics(Mana, 2));
                Assert.AreEqual(3, field.NearbyTonicCount(Mana));
                Assert.IsTrue(field.PickUpTonics(Mana, 3));
                Assert.AreEqual(3, Mana.Count);
                Assert.IsFalse(field.PickUpTonics(Mana, 1));
                Assert.IsNull(GameObject.Find("Dropped mana tonic"));
            }
            finally
            {
                Object.Destroy(marker.gameObject);
            }
        }

        [Test]
        public void BothTypesDisappearOnLossAndTransportDeparture()
        {
            Deploy(ExplorerRole.Mage);
            Assert.IsTrue(field.DropTonics(Health, 3));
            Assert.IsTrue(field.DropTonics(Mana, 2));
            field.ApplyExplorerDamage(999, "Test");
            Assert.IsNull(GameObject.Find("Dropped health tonic"));
            Assert.IsNull(GameObject.Find("Dropped mana tonic"));
            field.Deploy();
            Assert.AreEqual(3, Health.Count);
            Assert.AreEqual(3, Mana.Count);
            Assert.Zero(field.NearbyTonicCount(Health));
            field.explorer.PlaceAt(field.transports[0].entry);
            field.SetInventoryOpen(true);
            Assert.IsTrue(field.DropTonics(Health, 1));
            Assert.IsTrue(field.DropTonics(Mana, 1));
            field.SetInventoryOpen(false);
            field.Interact();
            Assert.IsTrue(field.Aboard);
            field.ConfirmDeparture();
            field.AdvanceDeparture(6f);
            Assert.AreEqual(ExpeditionPhase.Extracted, field.Run.Phase);
            Assert.IsNull(GameObject.Find("Dropped health tonic"));
            Assert.IsNull(GameObject.Find("Dropped mana tonic"));
        }
    }
}
