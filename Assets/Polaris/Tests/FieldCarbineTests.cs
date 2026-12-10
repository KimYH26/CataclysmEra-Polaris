using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;

namespace Polaris.Tests
{
    public class FieldCarbineTests : FixedLoadTests
    {
        FieldTrial trial;
        FieldCarbine gun;

        [UnitySetUp]
        public IEnumerator Deploy()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            trial = Object.FindAnyObjectByType<FieldTrial>();
            gun = trial.Weapon;
            Assert.IsFalse(gun.Equipped);
            SetFixedLoad(trial);
            trial.Deploy();
        }

        void Fire() => gun.Advance(0.25f, false, true, false);
        void Reload() => gun.Advance(0.01f, false, false, true);
        void WaitForReload() => gun.Advance(2f, false, false, false);

        static void Submit(Button button)
        {
            using (var press = NavigationSubmitEvent.GetPooled())
            {
                press.target = button;
                button.SendEvent(press);
            }
        }

        [UnityTest]
        public IEnumerator PackTransfersSelectedQuantitiesAndUpdatesBothWeightLabels()
        {
            var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
            trial.SetInventoryOpen(true);
            trial.display.Render(trial);
            var drop = ui.Q<SliderInt>("drop-count");
            Assert.AreEqual(24, drop.highValue);
            drop.value = 7;
            yield return null;
            StringAssert.Contains("0.175 kg", ui.Q<Button>("drop-ammo").text);
            Submit(ui.Q<Button>("drop-ammo"));
            yield return null;
            Assert.AreEqual(17, gun.Reserve);
            Assert.AreEqual(8, gun.Loaded);
            StringAssert.Contains("1.825 / 5.0 kg", ui.Q<Label>("pack-load").text);
            StringAssert.Contains("1.825 / 5.0 kg", ui.Q<Label>("carry-weight").text);
            var take = ui.Q<SliderInt>("take-count");
            Assert.AreEqual(7, take.highValue);
            take.value = 3;
            Submit(ui.Q<Button>("take-ammo"));
            yield return null;
            Assert.AreEqual(20, gun.Reserve);
            Assert.AreEqual(4, take.highValue);
            Assert.AreEqual(1.9f, trial.Run.Inventory.MassKg, 0.0001f);
            trial.SetInventoryOpen(false);
            trial.display.Render(trial);
            StringAssert.Contains("Take 4", ui.Q<Label>("notice").text);
            trial.Interact();
            trial.Interact();
            Assert.AreEqual(24, gun.Reserve);
            Assert.AreEqual(2f, trial.Run.Inventory.MassKg, 0.0001f);
            Assert.IsEmpty(trial.Run.Inventory.Items);
            Assert.IsNull(GameObject.Find("Reserve ammo"));
        }

        [Test]
        public void DroppingAmmoLetsThePendingSampleInAndOnlyFittingRoundsReturn()
        {
            trial.explorer.PlaceAt(GameObject.Find("Soil core").transform);
            trial.Interact();
            trial.explorer.PlaceAt(GameObject.Find("Rock fragment").transform);
            trial.SetInventoryOpen(true);
            Assert.IsTrue(trial.DropReserve(24));
            trial.display.Render(trial);
            var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
            Assert.IsFalse(ui.Q<Button>("drop-ammo").enabledSelf);
            trial.SetInventoryOpen(false);
            trial.Interact();
            Assert.IsTrue(trial.Run.Inventory.IsFull);
            Assert.AreEqual(4.9f, trial.Run.Inventory.MassKg, 0.0001f);
            trial.display.Render(trial);
            StringAssert.Contains("4 of 24", ui.Q<Label>("notice").text);
            trial.Interact();
            Assert.AreEqual(4, gun.Reserve);
            Assert.AreEqual(5f, trial.Run.Inventory.MassKg, 0.0001f);
            trial.Interact();
            trial.SetInventoryOpen(true);
            trial.display.Render(trial);
            Assert.IsFalse(ui.Q<Button>("take-ammo").enabledSelf);
            Assert.IsFalse(trial.PickUpReserve(1));
            Assert.IsTrue(trial.Drop(trial.Run.Inventory.Items[0]));
            Assert.IsTrue(trial.PickUpReserve(20));
            Assert.AreEqual(24, gun.Reserve);
            Assert.AreEqual(8, gun.Loaded);
        }

        [Test]
        public void InvalidTransfersAndDistantCasesCannotChangeReserve()
        {
            Assert.IsFalse(trial.DropReserve(1));
            trial.SetInventoryOpen(true);
            Assert.IsFalse(trial.DropReserve(0));
            Assert.IsFalse(trial.DropReserve(-1));
            Assert.IsFalse(trial.DropReserve(25));
            Assert.IsTrue(trial.DropReserve(1));
            Assert.IsTrue(trial.DropReserve(2));
            Assert.IsFalse(trial.PickUpReserve(4));
            Assert.IsFalse(trial.PickUpReserve(-1));
            trial.explorer.PlaceAt(trial.transports[0].entry);
            Assert.IsFalse(trial.PickUpReserve(1));
            Assert.IsTrue(trial.DropReserve(5));
            Assert.AreEqual(16, gun.Reserve);
            trial.explorer.PlaceAt(trial.insertion);
            trial.SetInventoryOpen(false);
            trial.Interact();
            Assert.AreEqual(19, gun.Reserve);
            trial.Interact();
            Assert.AreEqual(19, gun.Reserve);
            trial.explorer.PlaceAt(trial.transports[0].entry);
            trial.Interact();
            Assert.AreEqual(24, gun.Reserve);
            Assert.AreEqual(ExpeditionPhase.InField, trial.Run.Phase);
        }

        [Test]
        public void CasesExpireOnRedeploymentAndCannotDuplicateTheNewIssue()
        {
            trial.SetInventoryOpen(true);
            Assert.IsTrue(trial.DropReserve(24));
            Assert.AreEqual(1.4f, trial.Run.Inventory.MassKg, 0.0001f);
            trial.ApplyExplorerDamage(100, "Test loss");
            Assert.IsFalse(trial.PickUpReserve(1));
            trial.Deploy();
            trial.Interact();
            Assert.AreEqual(24, gun.Reserve);
            Assert.IsNull(GameObject.Find("Reserve ammo"));
            trial.SetInventoryOpen(true);
            Assert.IsFalse(trial.PickUpReserve(1));
        }

        [Test]
        public void PackAndHudCountEachRoundOnceEvenWhileEquipmentIsHidden()
        {
            var pack = trial.Run.Inventory;
            var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
            Assert.AreEqual(5f, pack.WeightLimitKg);
            Assert.AreEqual(2f, pack.MassKg, 0.0001f);
            Assert.IsEmpty(pack.Items);
            trial.SetInventoryOpen(true);
            trial.display.Render(trial);
            StringAssert.Contains("Carbine   1.2 kg", ui.Q<Label>("pack-breakdown").text);
            StringAssert.Contains("0.8 kg", ui.Q<Label>("pack-breakdown").text);
            trial.SetInventoryOpen(false);

            Fire();
            gun.Advance(0.01f, false, true, false);
            Assert.AreEqual(1.975f, pack.MassKg, 0.0001f);
            trial.display.Render(trial);
            StringAssert.Contains("1.975 / 5.0 kg", ui.Q<Label>("carry-weight").text);
            Reload();
            Fire();
            Assert.AreEqual(1.975f, pack.MassKg, 0.0001f);
            WaitForReload();
            trial.SetInventoryOpen(true);
            trial.display.Render(trial);
            StringAssert.Contains("8 loaded + 23 reserve", ui.Q<Label>("pack-breakdown").text);
            StringAssert.Contains("0.775 kg", ui.Q<Label>("pack-breakdown").text);
            StringAssert.Contains("1.975 / 5.0 kg", ui.Q<Label>("pack-load").text);
            trial.SetInventoryOpen(false);
            trial.SetPaused(true);
            Assert.AreEqual(1.975f, pack.MassKg, 0.0001f);
            trial.SetPaused(false);
            trial.ApplyExplorerDamage(100, "Test loss");
            Assert.Zero(pack.MassKg);
            trial.Deploy();
            Assert.AreEqual(2f, pack.MassKg, 0.0001f);
        }

        [Test]
        public void SpentAmmunitionFreesEnoughWeightToCollectAnotherSample()
        {
            trial.explorer.PlaceAt(GameObject.Find("Soil core").transform);
            trial.Interact();
            trial.explorer.PlaceAt(GameObject.Find("Rock fragment").transform);
            var rock = trial.NearestPickup();
            for (int i = 0; i < 19; i++)
            {
                if (gun.Loaded == 0)
                {
                    Reload();
                    WaitForReload();
                }
                Fire();
            }
            trial.Interact();
            Assert.IsTrue(rock.Available);
            Assert.AreEqual(2.925f, trial.Run.Inventory.MassKg, 0.0001f);
            Fire();
            trial.Interact();
            Assert.IsFalse(rock.Available);
            Assert.AreEqual(2, trial.Run.Inventory.Items.Count);
            Assert.AreEqual(5f, trial.Run.Inventory.MassKg, 0.0001f);
        }

        [Test]
        public void PartialReloadTransfersOnlyMissingRoundsOnce()
        {
            Assert.AreEqual(8, gun.Loaded);
            Assert.AreEqual(24, gun.Reserve);
            Reload();
            Assert.IsFalse(gun.Reloading);
            Fire();
            gun.Advance(0.01f, false, true, false);
            Assert.AreEqual(7, gun.Loaded, "Rate limit consumed another round.");
            Fire();
            Reload();
            gun.Advance(0.3f, true, true, true);
            Assert.IsTrue(gun.Reloading);
            Assert.IsFalse(gun.Aiming);
            Assert.AreEqual(6, gun.Loaded);
            Assert.AreEqual(24, gun.Reserve);
            WaitForReload();
            Assert.AreEqual(8, gun.Loaded);
            Assert.AreEqual(22, gun.Reserve);
            WaitForReload();
            Assert.AreEqual(22, gun.Reserve);
        }

        [Test]
        public void LastPartialMagazineAndDryFireConserveAmmunition()
        {
            Fire();
            Reload();
            WaitForReload(); // 8 loaded, 23 remaining.
            for (int cycle = 0; cycle < 3; cycle++)
            {
                for (int i = 0; i < 8; i++) Fire();
                Assert.AreEqual(0, gun.Loaded);
                Fire();
                Assert.AreEqual(0, gun.Loaded);
                Reload();
                WaitForReload();
            }
            Assert.AreEqual(7, gun.Loaded);
            Assert.AreEqual(0, gun.Reserve);
            for (int i = 0; i < 8; i++) Fire();
            Reload();
            Assert.IsFalse(gun.Reloading);
            Assert.AreEqual(0, gun.Loaded);
            Assert.AreEqual(1.2f, trial.Run.Inventory.MassKg, 0.0001f);
        }

        [Test]
        public void ShotHitsFirstSolidSurfaceUnderTheReticle()
        {
            var camera = trial.explorer.View;
            float normalFov = camera.fieldOfView;
            gun.Advance(0.2f, true, false, false);
            Assert.Less(camera.fieldOfView, normalFov);
            var ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var trigger = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                panel.transform.position = ray.GetPoint(3f);
                trigger.transform.position = ray.GetPoint(1.5f);
                trigger.GetComponent<Collider>().isTrigger = true;
                Physics.SyncTransforms();
                gun.Advance(0.2f, true, true, false);
                Assert.IsTrue(gun.ShowingImpact);
                var marker = trial.transform.Find("Impact");
                Assert.Less(Vector3.Distance(marker.position, ray.GetPoint(2.5f)), 0.04f);
                camera.transform.rotation = Quaternion.LookRotation(Vector3.up);
                Fire();
                Assert.IsFalse(gun.ShowingImpact, "A miss must clear the old marker.");
                Assert.AreEqual(6, gun.Loaded);
            }
            finally
            {
                Object.Destroy(panel);
                Object.Destroy(trigger);
            }
        }

        [UnityTest]
        public IEnumerator TimerSurroundsReticleAndFollowsActiveProgress()
        {
            var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
            var ring = ui.Q("reload-ring");
            void Expect(bool visible)
            {
                trial.display.Render(trial);
                Assert.AreEqual(visible ? DisplayStyle.Flex : DisplayStyle.None, ring.style.display.value);
            }

            Expect(false);
            Fire();
            Reload();
            Expect(true);
            Assert.Zero(gun.ReloadProgress);
            gun.Advance(gun.ReloadRemaining * 0.5f, false, false, false);
            Assert.AreEqual(0.5f, gun.ReloadProgress, 0.001f);
            trial.SetInventoryOpen(true);
            Expect(false);
            trial.SetInventoryOpen(false);
            trial.SetPaused(true);
            Expect(false);
            trial.SetPaused(false);
            Expect(true);
            Assert.AreEqual(0.5f, gun.ReloadProgress, 0.001f);
            yield return null;
            yield return null;
            var center = ui.Q<Label>("reticle").worldBound;
            Assert.Greater(ring.worldBound.width, center.width);
            Assert.AreEqual(ring.worldBound.width, ring.worldBound.height, 1f);
            Assert.Less(Vector2.Distance(ring.worldBound.center, center.center), 1.5f);
            WaitForReload();
            Expect(false);
        }

        [Test]
        public void PackPauseAndExtractionSuspendWeaponAndNextDeploymentReissuesAmmo()
        {
            float normalFov = trial.explorer.View.fieldOfView;
            gun.Advance(0.25f, true, true, false);
            Reload();
            trial.SetInventoryOpen(true);
            Assert.AreEqual(normalFov, trial.explorer.View.fieldOfView);
            float remaining = gun.ReloadRemaining;
            gun.Advance(5f, true, true, true);
            Assert.IsFalse(gun.Aiming);
            Assert.AreEqual(remaining, gun.ReloadRemaining);
            trial.SetInventoryOpen(false);
            trial.SetPaused(true);
            Fire();
            Assert.AreEqual(7, gun.Loaded);
            Assert.AreEqual(remaining, gun.ReloadRemaining);
            trial.SetPaused(false);
            VehicleTests.ReturnToCamp(trial);
            Assert.AreEqual(ExpeditionPhase.Extracted, trial.Run.Phase);
            Fire();
            Assert.IsFalse(gun.Equipped);
            Assert.AreEqual(7, gun.Loaded);
            trial.Deploy();
            Assert.IsTrue(gun.Equipped);
            Assert.IsFalse(gun.Reloading);
            Assert.AreEqual(8, gun.Loaded);
            Assert.AreEqual(24, gun.Reserve);
        }

        [UnityTest]
        public IEnumerator MouseAimsAndFiresOncePerPressAndRReloads()
        {
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var focus = settings.backgroundBehavior;
            float step = Time.captureDeltaTime;
            var mouse = InputSystem.AddDevice<Mouse>();
            var keys = InputSystem.AddDevice<Keyboard>();
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                Time.captureDeltaTime = 1f / 60f;
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right).WithButton(MouseButton.Left));
                for (int i = 0; i < 20; i++) yield return null;
                Assert.IsTrue(gun.Aiming);
                Assert.AreEqual(7, gun.Loaded);
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.R));
                yield return null;
                yield return null;
                Assert.IsTrue(gun.Reloading);
                Assert.IsFalse(gun.Aiming);
                var hud = trial.display.GetComponent<UIDocument>().rootVisualElement;
                StringAssert.Contains("Reloading", hud.Q<Label>("weapon-state").text);
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                for (int i = 0; i < 92; i++) yield return null;
                Assert.AreEqual(8, gun.Loaded);
                Assert.AreEqual(23, gun.Reserve);
                StringAssert.Contains("23", hud.Q<Label>("ammo-count").text);
            }
            finally
            {
                InputSystem.RemoveDevice(keys);
                InputSystem.RemoveDevice(mouse);
                Time.captureDeltaTime = step;
                settings.editorInputBehaviorInPlayMode = routing;
                settings.backgroundBehavior = focus;
            }
        }
    }
}
