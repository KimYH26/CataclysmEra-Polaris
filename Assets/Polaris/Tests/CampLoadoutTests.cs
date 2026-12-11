using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Polaris.Tests
{
    public class CampLoadoutTests : IsolatedCampTests
    {
        FieldTrial field;
        VisualElement ui;

        [UnitySetUp]
        public IEnumerator Reload()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            field = Object.FindAnyObjectByType<FieldTrial>();
            field.SetSetupOpen(true);
            ui = field.display.GetComponent<UIDocument>().rootVisualElement;
            field.display.Render(field);
        }

        void Click(string id)
        {
            var button = ui.Q<Button>(id);
            Assert.IsTrue(button.enabledInHierarchy, id);
            using var e = NavigationSubmitEvent.GetPooled();
            e.target = button;
            button.SendEvent(e);
            field.display.Render(field);
        }

        [UnityTest]
        public IEnumerator CasePurchasePersistsAndEquipsForBothRoles()
        {
            Assert.IsFalse(ui.Q<Button>("buy-case").enabledInHierarchy);
            int cost = field.rules.dampingCaseCost;
            Assert.IsTrue(field.Camp.TryCredit(cost));
            field.display.Render(field);
            Click("buy-case");
            Assert.AreEqual(0, field.Camp.Balance);
            Assert.AreEqual(cost, field.Camp.Total);
            yield return Reload();
            Assert.IsTrue(field.Camp.HasDampingCase);
            Assert.IsFalse(ui.Q<Button>("buy-case").enabledInHierarchy);
            Click("mage");
            Click("action");
            Assert.IsTrue(field.CaseEquipped);
            VehicleTests.ReturnToCamp(field);
            field.display.Render(field);
            Click("fighter");
            Click("action");
            Assert.IsTrue(field.CaseEquipped);
        }

        [UnityTest]
        public IEnumerator NightFlashlightFollowsTheViewAndTUpdatesTheHud()
        {
            Click("night");
            field.ToggleFlashlight();
            Assert.IsFalse(field.FlashlightOn);
            Click("action");
            Assert.IsFalse(field.FlashlightOn);
            var label = ui.Q<Label>("flashlight");
            StringAssert.Contains("OFF", label.text);
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var background = settings.backgroundBehavior;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                field.SetPaused(false);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.T));
                yield return null;
                yield return null;
                Assert.IsTrue(field.FlashlightOn);
                StringAssert.Contains("ON", label.text);
                var beam = field.explorer.View.GetComponentInChildren<Light>();
                Assert.AreEqual(LightType.Spot, beam.type);
                Assert.AreEqual(LightShadows.None, beam.shadows);
                Assert.Greater(Vector3.Dot(beam.transform.forward,field.explorer.View.transform.forward),0.999f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.T));
                yield return null;
                yield return null;
                Assert.IsFalse(field.FlashlightOn);
                StringAssert.Contains("OFF", label.text);
                field.ToggleFlashlight();
                Assert.AreSame(beam, field.explorer.View.GetComponentInChildren<Light>());
                field.ApplyExplorerDamage(999, "Return to camp");
                Assert.IsFalse(field.FlashlightOn);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = routing;
                settings.backgroundBehavior = background;
            }
        }

        [Test]
        public void MageCanUseTheLightAtNightAndBoardingTurnsItOff()
        {
            Click("mage");
            Click("night");
            Click("action");
            field.ToggleFlashlight();
            Assert.IsTrue(field.FlashlightOn);
            field.SetPaused(true);
            field.ToggleFlashlight();
            Assert.IsTrue(field.FlashlightOn);
            field.SetPaused(false);
            field.explorer.PlaceAt(field.transports[0].entry);
            field.Interact();
            Assert.IsTrue(field.Aboard);
            Assert.IsFalse(field.FlashlightOn);
            field.ToggleFlashlight();
            Assert.IsFalse(field.FlashlightOn);
            field.ConfirmDeparture();
            field.AdvanceDeparture(6f);
            Assert.AreEqual(ExpeditionPhase.Extracted, field.Run.Phase);
            field.display.Render(field);
            Click("day");
            Click("action");
            field.ToggleFlashlight();
            Assert.IsFalse(field.FlashlightOn);
            Assert.AreEqual(DisplayStyle.None, ui.Q("flashlight").style.display.value);
        }

        [UnityTest]
        public IEnumerator TimeIsRememberedAndLockedUntilTheNextBriefing()
        {
            Assert.AreEqual(ExpeditionTime.Day, field.SelectedTime);
            Assert.IsTrue(ui.Q("day").ClassListContains("selected"));
            var daylight = RenderSettings.sun.color;
            float intensity = RenderSettings.sun.intensity;
            var fog = RenderSettings.fogColor;
            float range = RenderSettings.fogEndDistance;
            var sky = field.explorer.View.backgroundColor;
            var ambient = RenderSettings.ambientSkyColor;
            Click("night");
            Click("mage");
            yield return Reload();
            Assert.AreEqual(ExpeditionTime.Night, field.SelectedTime);
            Assert.IsTrue(ui.Q("night").ClassListContains("selected"));
            StringAssert.Contains("Night", ui.Q<Button>("action").text);
            Click("action");
            Assert.AreEqual(ExpeditionPhase.InField, field.Run.Phase);
            StringAssert.Contains("NIGHT", ui.Q<Label>("field-role").text);
            var basin = field.sampleCanister.transform.parent;
            var shafts = basin.Find("Canopy sun shafts").GetComponent<Renderer>();
            var dust = basin.Find("Sunlit dust").GetComponent<Renderer>();
            Assert.IsFalse(shafts.enabled || dust.enabled);
            Assert.AreEqual(CameraClearFlags.Skybox, field.explorer.View.clearFlags);
            Assert.AreEqual("Polaris/NightSky", RenderSettings.skybox.shader.name);
            Assert.AreEqual(1, Object.FindObjectsByType<Light>().Length);
            Assert.Less(RenderSettings.sun.intensity, intensity);
            Assert.Less(RenderSettings.fogEndDistance, range);
            Assert.AreNotEqual(sky, field.explorer.View.backgroundColor);
            field.SetPaused(true);
            field.display.Render(field);
            Assert.AreEqual(DisplayStyle.None, ui.Q("time-plan").style.display.value);
            field.SelectTime(ExpeditionTime.Day);
            Assert.AreEqual(ExpeditionTime.Night, field.SelectedTime);
            field.SetPaused(false);
            field.ApplyExplorerDamage(999, "Return to camp");
            field.display.Render(field);
            Click("day");
            Click("action");
            Assert.AreEqual(ExpeditionPhase.InField, field.Run.Phase);
            Assert.IsTrue(shafts.enabled && dust.enabled);
            Assert.AreEqual(CameraClearFlags.SolidColor, field.explorer.View.clearFlags);
            Assert.AreEqual(daylight, RenderSettings.sun.color);
            Assert.AreEqual(intensity, RenderSettings.sun.intensity);
            Assert.AreEqual(fog, RenderSettings.fogColor);
            Assert.AreEqual(range, RenderSettings.fogEndDistance);
            Assert.AreEqual(sky, field.explorer.View.backgroundColor);
            Assert.AreEqual(ambient, RenderSettings.ambientSkyColor);
            yield return Reload();
            Assert.AreEqual(ExpeditionTime.Day, field.SelectedTime);
        }

        [UnityTest]
        public IEnumerator DamagedTimeDefaultsToDayAndRetryUpdatesThePreview()
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "expedition-time.txt");
            File.WriteAllText(path, "broken");
            yield return Reload();
            Assert.AreEqual(ExpeditionTime.Day, field.SelectedTime);
            Assert.AreEqual("broken", File.ReadAllText(path));
            StringAssert.Contains("Could not load the time", ui.Q<Label>("loadout-save-status").text);
            File.WriteAllText(path, "v1|night");
            Click("retry-loadout");
            Assert.AreEqual(ExpeditionTime.Night, field.SelectedTime);
            StringAssert.Contains("Night",ui.Q<Button>("action").text);
            // The lobby stays lit. Apply the selected outdoor lighting when departing.
            Click("action");
            Assert.IsFalse(field.sampleCanister.transform.parent.Find("Sunlit dust").GetComponent<Renderer>().enabled);
        }

        [Test]
        public void NumericFieldsAndButtonsPreviewTheExactMageLoad()
        {
            Click("mage");
            Assert.AreEqual(DisplayStyle.Flex, ui.Q("supply-mana").style.display.value);
            Click("health-plus");
            Click("mana-minus");
            ui.Q<IntegerField>("reserve-quantity").value = 18;
            StringAssert.Contains("2.75 /", ui.Q<Label>("departure-weight").text);
            StringAssert.Contains("0.45 kg", ui.Q<Label>("reserve-mass").text);
            StringAssert.Contains($"{field.DepartureLimitKg - 2.75f:0.0##} kg", ui.Q<Label>("departure-room").text);
            float preview = field.DepartureMassKg;
            Click("action");
            Assert.AreEqual(ExpeditionPhase.InField, field.Run.Phase);
            Assert.AreEqual(4, field.Run.Inventory.HealthTonics.Count);
            Assert.AreEqual(2, field.Run.Inventory.ManaTonics.Count);
            Assert.AreEqual(18, field.Weapon.Reserve);
            Assert.AreEqual(preview, field.Run.Inventory.MassKg, 0.00001f);
            Assert.IsFalse(field.SetLoadout(0, 0, 0));
            field.SetPaused(true);
            field.display.Render(field);
            Assert.AreEqual(DisplayStyle.None, ui.Q("loadout").style.display.value);
            Click("action");
            Assert.IsFalse(field.Paused);
        }

        [UnityTest]
        public IEnumerator BothRolesReloadBeforeDeploymentAndResetOnlyTheSelectedRole()
        {
            ui.Q<IntegerField>("health-quantity").value = 0;
            ui.Q<IntegerField>("reserve-quantity").value = 11;
            Click("mage");
            Click("health-plus");
            ui.Q<IntegerField>("mana-quantity").value = 2;
            ui.Q<IntegerField>("reserve-quantity").value = 0;
            StringAssert.Contains("Saved for Mage", ui.Q<Label>("loadout-save-status").text);

            yield return Reload();
            Assert.AreEqual(ExplorerRole.Mage, field.SelectedRole);
            Assert.IsTrue(ui.Q<Button>("mage").ClassListContains("selected"));
            Assert.AreEqual(DisplayStyle.Flex, ui.Q("supply-mana").style.display.value);
            Assert.AreEqual(new CampLoadout(4, 2, 0), field.PlannedLoadout);
            Assert.AreEqual(2, ui.Q<IntegerField>("mana-quantity").value);
            Assert.AreEqual(2.3f, field.DepartureMassKg, 0.00001f);
            Click("fighter");
            Assert.AreEqual(new CampLoadout(0, 0, 11), field.PlannedLoadout);
            Assert.Zero(ui.Q<IntegerField>("health-quantity").value);
            Assert.AreEqual(11, ui.Q<IntegerField>("reserve-quantity").value);
            Click("reset-loadout");

            yield return Reload();
            Assert.AreEqual(ExplorerRole.Fighter, field.SelectedRole);
            Assert.AreEqual(new CampLoadout(3, 0, 24), field.PlannedLoadout);
            Click("mage");
            Click("action");
            Assert.AreEqual(4, field.Run.Inventory.HealthTonics.Count);
            Assert.AreEqual(2, field.Run.Inventory.ManaTonics.Count);
            Assert.Zero(field.Weapon.Reserve);
            field.ApplyExplorerDamage(20, "Test");
            Assert.IsTrue(field.UseHealthTonic());
            field.ApplyExplorerDamage(999, "Test");
            yield return Reload();
            Assert.AreEqual(ExplorerRole.Mage, field.SelectedRole);
            Assert.AreEqual(new CampLoadout(4, 2, 0), field.PlannedLoadout);
        }

        [UnityTest]
        public IEnumerator RoleAlonePersistsAndOnlyCampChangesCanReplaceIt()
        {
            Assert.AreEqual(ExplorerRole.Fighter, field.SelectedRole);
            Click("mage");
            yield return Reload();
            Assert.AreEqual(ExplorerRole.Mage, field.SelectedRole);
            Assert.AreEqual(2.9f, field.DepartureMassKg, 0.00001f);
            field.Deploy();
            field.SelectRole(ExplorerRole.Fighter);
            yield return Reload();
            Assert.AreEqual(ExplorerRole.Mage, field.SelectedRole);
            field.Deploy();
            field.ApplyExplorerDamage(999, "Return to camp");
            field.display.Render(field);
            Click("fighter");
            yield return Reload();
            Assert.AreEqual(ExplorerRole.Fighter, field.SelectedRole);
            Assert.IsTrue(ui.Q<Button>("fighter").ClassListContains("selected"));
            Assert.AreEqual(DisplayStyle.None, ui.Q("supply-mana").style.display.value);
        }

        [UnityTest]
        public IEnumerator DamagedRoleFallsBackWithoutOverwritingOtherCampFiles()
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "selected-role.txt");
            File.WriteAllText(path, "v1|unknown");
            File.WriteAllText(Path.Combine(directory, "camp-research.txt"), "v2|450|330|1");
            File.WriteAllText(Path.Combine(directory, "loadout-mage.txt"), "v1|4|2|18");
            yield return Reload();
            Assert.AreEqual(ExplorerRole.Fighter, field.SelectedRole);
            Assert.AreEqual("v1|unknown", File.ReadAllText(path));
            StringAssert.Contains("Could not load the last role", ui.Q<Label>("loadout-save-status").text);
            Click("mage");
            yield return Reload();
            Assert.AreEqual(ExplorerRole.Mage, field.SelectedRole);
            Assert.AreEqual(new CampLoadout(4, 2, 18), field.PlannedLoadout);
            Assert.AreEqual(450L, field.Camp.Total);
            Assert.AreEqual(330L, field.Camp.Balance);
            Assert.AreEqual(1, field.Camp.PackLevel);
            Assert.AreEqual(5.5f, field.DepartureLimitKg);
        }

        [UnityTest]
        public IEnumerator FailedRoleSaveCanBeRetriedWithoutChangingSupplies()
        {
            Click("fighter");
            string path = Path.Combine(directory, "selected-role.txt");
            using (new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            {
                Click("mage");
                Assert.AreEqual(ExplorerRole.Mage, field.SelectedRole);
                Assert.AreEqual("v1|fighter", File.ReadAllText(path));
                StringAssert.Contains("Role selection is not saved", ui.Q<Label>("loadout-save-status").text);
                Assert.AreEqual(DisplayStyle.Flex, ui.Q("retry-loadout").style.display.value);
            }
            Click("retry-loadout");
            yield return Reload();
            Assert.AreEqual(ExplorerRole.Mage, field.SelectedRole);
            Assert.AreEqual(DisplayStyle.None, ui.Q("retry-loadout").style.display.value);
            Assert.AreEqual(new CampLoadout(3, 3, 24), field.PlannedLoadout);
        }

        [UnityTest]
        public IEnumerator ExistingResearchStaysIntactAndOverweightPlansStillBlockDeparture()
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "camp-research.txt");
            File.WriteAllText(path, "v2|450|330|1");
            yield return Reload();
            Assert.AreEqual(new CampLoadout(3, 0, 24), field.PlannedLoadout);
            Assert.IsTrue(field.SetLoadout(60, 0, 0));
            yield return Reload();
            Assert.AreEqual("v2|450|330|1", File.ReadAllText(path));
            Assert.AreEqual(450L, field.Camp.Total);
            Assert.AreEqual(330L, field.Camp.Balance);
            Assert.AreEqual(1, field.Camp.PackLevel);
            Assert.AreEqual(60, field.PlannedLoadout.HealthTonics);
            Assert.IsFalse(ui.Q<Button>("action").enabledSelf);
            field.Deploy();
            Assert.AreEqual(ExpeditionPhase.Briefing, field.Run.Phase);
        }

        [UnityTest]
        public IEnumerator InvalidLoadoutFallsBackWithoutChangingTheOtherRole()
        {
            Click("mage");
            Assert.IsTrue(field.SetLoadout(1, 0, 5));
            Click("fighter");
            string path = Path.Combine(directory, "loadout-fighter.txt");
            File.WriteAllText(path, "v1|2|1|-3");
            yield return Reload();
            Assert.AreEqual(new CampLoadout(3, 0, 24), field.PlannedLoadout);
            Assert.AreEqual("v1|2|1|-3", File.ReadAllText(path));
            StringAssert.Contains("Could not load", ui.Q<Label>("loadout-save-status").text);
            Click("mage");
            Assert.AreEqual(new CampLoadout(1, 0, 5), field.PlannedLoadout);
            Assert.AreEqual(DisplayStyle.None, ui.Q("retry-loadout").style.display.value);
            Click("fighter");
            File.WriteAllText(path, "v1|2|0|9");
            Click("retry-loadout");
            Assert.AreEqual(new CampLoadout(2, 0, 9), field.PlannedLoadout);
        }

        [UnityTest]
        public IEnumerator FailedWritePreservesThePreviousFileAndCanBeRetried()
        {
            ui.Q<IntegerField>("health-quantity").value = 1;
            ui.Q<IntegerField>("reserve-quantity").value = 3;
            string path = Path.Combine(directory, "loadout-fighter.txt");
            using (new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            {
                Click("health-plus");
                Assert.AreEqual(2, field.PlannedLoadout.HealthTonics);
                Assert.AreEqual("v1|1|0|3", File.ReadAllText(path));
                StringAssert.Contains("not saved", ui.Q<Label>("loadout-save-status").text);
                Assert.AreEqual(DisplayStyle.Flex, ui.Q("retry-loadout").style.display.value);
            }
            Click("retry-loadout");
            yield return Reload();
            Assert.AreEqual(new CampLoadout(2, 0, 3), field.PlannedLoadout);
            Assert.AreEqual(DisplayStyle.None, ui.Q("retry-loadout").style.display.value);
        }

        [Test]
        public void RolesRememberSeparatePlansAndCanResetIndependently()
        {
            Assert.AreEqual(DisplayStyle.None, ui.Q("supply-mana").style.display.value);
            Assert.IsFalse(field.SetLoadout(1, 1, 0));
            Assert.IsFalse(field.SetLoadout(-1, 0, 0));
            Assert.IsFalse(field.SetLoadout(1, 0, -1));
            Assert.IsTrue(field.SetLoadout(0, 0, 0));
            Click("mage");
            Assert.AreEqual(2.9f, field.DepartureMassKg, 0.00001f);
            Assert.IsTrue(field.SetLoadout(1, 5, 12));
            Click("fighter");
            Assert.AreEqual(1.7f, field.DepartureMassKg, 0.00001f);
            Click("mage");
            Assert.AreEqual(5, ui.Q<IntegerField>("mana-quantity").value);
            Click("reset-loadout");
            Assert.AreEqual(3, ui.Q<IntegerField>("mana-quantity").value);
            Assert.AreEqual(24, ui.Q<IntegerField>("reserve-quantity").value);
            Click("fighter");
            field.Deploy();
            Assert.Zero(field.Weapon.Reserve);
            Assert.Zero(field.Run.Inventory.HealthTonics.Count);
            Assert.Zero(field.Run.Inventory.ManaTonics.Count);
            Assert.AreEqual(1.7f, field.Run.Inventory.MassKg, 0.00001f);
        }

        [UnityTest]
        public IEnumerator GearFollowsRoleAndSupplyEditsAcrossCampReload()
        {
            Click("gear-wisp");
            Assert.IsTrue(field.SetLoadout(2,0,9));
            Click("mage");
            Click("gear-nova");
            Assert.IsTrue(field.SetLoadout(1,2,8));
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            field = Object.FindAnyObjectByType<FieldTrial>();
            Assert.AreEqual(new CampLoadout(1,2,8,FieldGear.Nova), field.PlannedLoadout);
            field.SelectRole(ExplorerRole.Fighter);
            Assert.AreEqual(new CampLoadout(2,0,9,FieldGear.Wisp), field.PlannedLoadout);
            field.ResetLoadout();
            Assert.AreEqual(FieldGear.Carbine, field.PlannedLoadout.Gear);
            Assert.IsFalse(field.SelectGear((FieldGear)255));
        }

        [Test]
        public void GearChangesPreviewAndPackTogetherAndCannotChangeInField()
        {
            float original = field.DepartureMassKg;
            Click("gear-nova");
            Assert.AreEqual(original + .4f, field.DepartureMassKg, .0001f);
            Click("gear-wisp");
            float preview = field.DepartureMassKg;
            Assert.AreEqual(original - .8f, preview, .0001f);
            Assert.IsTrue(ui.Q("gear-wisp").ClassListContains("selected"));
            field.Deploy();
            Assert.IsFalse(field.SelectGear(FieldGear.Nova));
            Assert.AreEqual(FieldGear.Wisp, field.Weapon.Gear);
            Assert.AreEqual(preview, field.Run.Inventory.MassKg, .0001f);
            field.display.Render(field);
            Assert.AreEqual(ItemMark.Wisp,ui.Q<ItemIcon>("hud-gear-icon").Mark);
            field.SetInventoryOpen(true,false);
            field.display.Render(field);
            Assert.AreEqual(ItemMark.Wisp,ui.Q<ItemIcon>("pack-gear-icon").Mark);
            Assert.AreEqual(ItemMark.Health,ui.Q<ItemIcon>("health-icon").Mark);
            Assert.AreEqual(ItemMark.Mana,ui.Q<ItemIcon>("mana-icon").Mark);
            Assert.AreEqual(ItemMark.Supply,ui.Q<ItemIcon>("reserve-icon").Mark);
            Assert.AreEqual(ItemMark.Resin,ItemIcon.Sample("rim-6"));
            Assert.AreEqual(ItemMark.Tissue,ItemIcon.Sample("creature-tissue-8"));
            Assert.AreEqual(ItemMark.Stone,ItemIcon.Sample("east-rock"));
        }

        [Test]
        public void EachGearKeepsItsOwnSideIconAcrossCampHudAndPack()
        {
            foreach (var gear in new[] { FieldGear.Carbine, FieldGear.Wisp, FieldGear.Nova })
            {
                var expected = gear == FieldGear.Carbine ? ItemMark.Field :
                    gear == FieldGear.Wisp ? ItemMark.Wisp : ItemMark.Nova;
                var choice = ui.Q<Button>("gear-" + gear.ToString().ToLowerInvariant());
                Assert.AreEqual(expected,choice.Q<ItemIcon>().Mark);
                Assert.IsTrue(choice.Q<ItemIcon>().ClassListContains("gear-icon"));
                Assert.IsTrue(field.SelectGear(gear));
                field.Deploy();
                field.display.Render(field);
                Assert.AreEqual(expected,ui.Q<ItemIcon>("hud-gear-icon").Mark);
                if (gear != FieldGear.Carbine)
                {
                    var visual = field.Weapon.transform.Find("Shell/Field model");
                    Assert.AreEqual(gear.ToString(),visual.GetComponent<MeshFilter>().sharedMesh.name);
                    Assert.IsTrue(visual.GetComponent<MeshRenderer>().sharedMaterial.shader.isSupported);
                }
                field.SetInventoryOpen(true,false);
                field.display.Render(field);
                Assert.AreEqual(expected,ui.Q<ItemIcon>("pack-gear-icon").Mark);
                field.SetInventoryOpen(false,false);
                field.ApplyExplorerDamage(999,"Test");
            }
        }

        [Test]
        public void SleevesFollowEachModelAndHideWhenStowed()
        {
            foreach (var gear in new[] { FieldGear.Carbine, FieldGear.Wisp, FieldGear.Nova, FieldGear.Carbine })
            {
                Assert.IsTrue(field.SelectGear(gear));
                field.Deploy();
                var arms = field.Weapon.transform.Find("Shell/Explorer arms");
                Assert.IsTrue(arms && arms.gameObject.activeInHierarchy);
                Assert.Greater(arms.GetComponent<MeshFilter>().sharedMesh.vertexCount,0);
                Assert.IsTrue(arms.GetComponent<MeshRenderer>().sharedMaterial.shader.isSupported);
                Assert.IsNull(arms.GetComponent<Collider>());
                field.SetInventoryOpen(true,false);
                Assert.IsFalse(arms.gameObject.activeInHierarchy);
                field.SetInventoryOpen(false,false);
                Assert.IsTrue(arms.gameObject.activeInHierarchy);
                field.ApplyExplorerDamage(999,"Test");
                Assert.IsFalse(arms.gameObject.activeInHierarchy);
            }
        }

        [Test]
        public void HeavyGearCanBlockDepartureAndReturningToStandardRestoresTheView()
        {
            field.SetLoadout(0,0,130);
            Assert.IsTrue(field.LoadoutFits);
            Click("gear-nova");
            Assert.IsFalse(field.LoadoutFits);
            Assert.IsFalse(ui.Q<Button>("action").enabledSelf);
            field.SetLoadout(0,0,0);
            field.Deploy();
            var visual = field.Weapon.transform.Find("Shell/Field model");
            Assert.IsTrue(visual && visual.gameObject.activeSelf);
            Assert.AreEqual("Nova", visual.GetComponent<MeshFilter>().sharedMesh.name);
            Assert.IsFalse(visual.parent.GetComponent<MeshRenderer>().enabled);
            field.ApplyExplorerDamage(999,"Test");
            field.SelectGear(FieldGear.Carbine);
            field.Deploy();
            Assert.IsFalse(visual.gameObject.activeSelf);
            Assert.IsTrue(visual.parent.GetComponent<MeshRenderer>().enabled);
        }

        [Test]
        public void OverweightBlocksDeploymentButExactLimitIsAllowed()
        {
            int fits = Mathf.RoundToInt((field.DepartureLimitKg - field.Weapon.FixedIssueMassKg) / field.Weapon.RoundMassKg);
            Assert.IsTrue(field.SetLoadout(0, 0, fits + 1));
            field.display.Render(field);
            Assert.IsFalse(ui.Q<Button>("action").enabledSelf);
            StringAssert.Contains("Over limit by 0.025 kg", ui.Q<Label>("departure-room").text);
            field.Deploy();
            Assert.AreEqual(ExpeditionPhase.Briefing, field.Run.Phase);
            Click("reserve-minus");
            Assert.IsTrue(ui.Q<Button>("action").enabledSelf);
            StringAssert.Contains("Sprint unavailable", ui.Q<Label>("departure-movement").text);
            field.Deploy();
            Assert.AreEqual(ExpeditionPhase.InField, field.Run.Phase);
            Assert.AreEqual(field.Run.Inventory.WeightLimitKg, field.Run.Inventory.MassKg, 0.00001f);
        }

        [Test]
        public void ConsumptionDoesNotChangeNextPlanAndReportEditsApplyOnDeparture()
        {
            field.SelectRole(ExplorerRole.Mage);
            field.SetLoadout(2, 1, 0);
            field.Deploy();
            field.ApplyExplorerDamage(10, "Test");
            Assert.IsTrue(field.UseHealthTonic());
            field.ApplyExplorerDamage(999, "Return to camp");
            field.display.Render(field);
            Assert.AreEqual(2, ui.Q<IntegerField>("health-quantity").value);
            ui.Q<IntegerField>("mana-quantity").value = 0;
            Click("action");
            Assert.AreEqual(2, field.Run.Inventory.HealthTonics.Count);
            Assert.Zero(field.Run.Inventory.ManaTonics.Count);
            Assert.Zero(field.Weapon.Reserve);
            Assert.AreEqual(1.9f, field.Run.Inventory.MassKg, 0.00001f);
        }

        [UnityTest]
        public IEnumerator PackAndMapHaveSeparateKeysAndShareTheSameInventory()
        {
            Click("action");
            Assert.IsNull(ui.Q("instruments"));
            Assert.IsNull(ui.Q("hud").Q("pack-load"));
            foreach (var icon in ui.Q("condition-icons").Children())
                Assert.AreEqual(DisplayStyle.None, icon.style.display.value, icon.name);
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var background = settings.backgroundBehavior;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                yield return Press(Key.I);
                Assert.IsTrue(field.InventoryOpen);
                Assert.IsFalse(field.MapOpen);
                Assert.AreEqual(DisplayStyle.Flex, ui.Q("pack").style.display.value);
                Assert.AreEqual(DisplayStyle.None, ui.Q("atlas").style.display.value);
                Assert.IsTrue(ui.Q("pack").ClassListContains("solo"));
                Assert.IsNotEmpty(ui.Q<Label>("pack-health").text);
                yield return Press(Key.Tab);
                Assert.IsTrue(field.MapOpen);
                Assert.AreEqual(DisplayStyle.Flex, ui.Q("atlas").style.display.value);
                Assert.IsFalse(ui.Q("pack").ClassListContains("solo"));
                yield return Press(Key.Escape);
                Assert.IsFalse(field.InventoryOpen);
                Assert.IsFalse(field.Paused);
                yield return Press(Key.I);
                yield return Press(Key.I);
                Assert.IsFalse(field.InventoryOpen);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = routing;
                settings.backgroundBehavior = background;
            }

            IEnumerator Press(Key key)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator WarningsSitAboveFatigueAndClearIndependently()
        {
            field.SetLoadout(0, 0, 0);
            int count = Mathf.FloorToInt((field.DepartureLimitKg - field.DepartureMassKg) / field.rules.tonicMassKg);
            Assert.IsTrue(field.SetLoadout(count, 0, 0));
            field.Deploy();
            field.ApplyExplorerDamage(80, "Wound", true);
            yield return null;
            yield return null;
            var heavy = ui.Q("condition-heavy");
            var bleed = ui.Q("condition-bleeding");
            Assert.AreEqual(DisplayStyle.Flex, heavy.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, bleed.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, ui.Q("condition-health").style.display.value);
            Assert.Less(heavy.worldBound.yMax, ui.Q("fatigue-panel").worldBound.yMin);
            Assert.Less(heavy.worldBound.xMax, bleed.worldBound.xMin);
            field.SetInventoryOpen(true, false);
            Assert.IsTrue(field.DropTonics(field.Run.Inventory.HealthTonics, count - 1));
            field.display.Render(field);
            Assert.AreEqual(DisplayStyle.None, heavy.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, bleed.style.display.value);
            Assert.IsTrue(field.UseHealthTonic());
            field.SetInventoryOpen(false);
            field.display.Render(field);
            Assert.AreEqual(DisplayStyle.None, bleed.style.display.value);
            Assert.AreEqual(DisplayStyle.None, ui.Q("condition-health").style.display.value);
        }

        [Test]
        public void ExposureTracksLocationAndOnlyWoundsStartTheBleedingTimer()
        {
            field.Deploy();
            field.explorer.transform.position = field.hazards[0].bounds.center - Vector3.up * 0.5f;
            field.ResolveHazard(Time.time);
            field.display.Render(field);
            Assert.AreEqual(DisplayStyle.Flex, ui.Q("condition-exposure").style.display.value);
            Assert.Zero(field.Run.BleedingSeconds);
            field.explorer.PlaceAt(field.insertion);
            field.ApplyExplorerDamage(5, "Wound", true);
            float health = field.Run.Health;
            Assert.AreEqual(8f, field.Run.BleedingSeconds);
            field.Run.AdvanceBleeding(8f);
            field.display.Render(field);
            Assert.AreEqual(health, field.Run.Health);
            Assert.AreEqual(DisplayStyle.None, ui.Q("condition-exposure").style.display.value);
            Assert.AreEqual(DisplayStyle.None, ui.Q("condition-bleeding").style.display.value);
        }

        [UnityTest]
        public IEnumerator EditingNumbersDoesNotSelectARoleOrDeploy()
        {
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var background = settings.backgroundBehavior;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                var input = ui.Q<IntegerField>("health-quantity");
                input.Focus();
                yield return null;
                Assert.IsTrue(field.display.EditingLoadout);
                yield return Press(Key.Digit4);
                Assert.AreEqual(ExpeditionTime.Day, field.SelectedTime);
                yield return Press(Key.Digit2);
                Assert.AreEqual(ExplorerRole.Fighter, field.SelectedRole);
                yield return Press(Key.Enter);
                Assert.AreEqual(ExpeditionPhase.Briefing, field.Run.Phase);
                yield return Reload();
                Assert.AreEqual(ExplorerRole.Fighter, field.SelectedRole);
                yield return Press(Key.Digit4);
                Assert.AreEqual(ExpeditionTime.Night, field.SelectedTime);
                yield return Press(Key.Digit3);
                Assert.AreEqual(ExpeditionTime.Day, field.SelectedTime);
                yield return Press(Key.Digit2);
                yield return Reload();
                Assert.AreEqual(ExplorerRole.Mage, field.SelectedRole);
                yield return Press(Key.Digit1);
                yield return Reload();
                Assert.AreEqual(ExplorerRole.Fighter, field.SelectedRole);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = routing;
                settings.backgroundBehavior = background;
            }

            IEnumerator Press(Key key)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
        }
    }
}
