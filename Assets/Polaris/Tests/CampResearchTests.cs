using System;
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
    // Scene tests exercise real extraction. Keep their saves out of the player's camp.
    [SetUpFixture]
    public class PlayTestSaveDirectory
    {
        const string Variable = "POLARIS_SAVE_DIRECTORY";
        string previous;
        string directory;

        [OneTimeSetUp]
        public void Open()
        {
            previous = Environment.GetEnvironmentVariable(Variable);
            directory = Path.Combine(Application.temporaryCachePath, "polaris-tests-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable(Variable, directory);
        }

        [OneTimeTearDown]
        public void Close()
        {
            Environment.SetEnvironmentVariable(Variable, previous);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    // A role selected by one test must not become the starting role of another test.
    // The suite fixture removes these subdirectories after all scenes have finished.
    public abstract class IsolatedCampTests
    {
        const string SaveVariable = "POLARIS_SAVE_DIRECTORY";
        string previous;
        protected string directory;

        [UnitySetUp]
        public IEnumerator IsolateCamp()
        {
            previous = Environment.GetEnvironmentVariable(SaveVariable);
            directory = Path.Combine(previous, "camp-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable(SaveVariable, directory);
            yield break;
        }

        [TearDown]
        public void RestoreDirectory() => Environment.SetEnvironmentVariable(SaveVariable, previous);
    }

    public class CampResearchTests
    {
        [TestCase("400", 400, 0)]
        [TestCase("v2|600|400|2", 600, 2)]
        public void CaseMigratesOnceAndSurvivesOtherPurchases(string oldSave, int earned, int level)
        {
            string folder = Path.Combine(Application.temporaryCachePath, "case-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, "camp-research.txt"), oldSave);
                var camp = new CampResearch(folder);
                var stale = new CampResearch(folder);
                Assert.IsFalse(camp.HasDampingCase);
                Assert.IsFalse(camp.TryBuyDampingCase(401));
                Assert.IsTrue(camp.TryBuyDampingCase(180));
                Assert.IsFalse(stale.TryBuyDampingCase(180));
                Assert.IsTrue(stale.TryCredit(10));
                Assert.IsTrue(camp.TryBuyPackSlot(level, 50));
                var saved = new CampResearch(folder);
                Assert.IsTrue(saved.HasDampingCase);
                Assert.AreEqual(earned + 10, saved.Total);
                Assert.AreEqual(180, saved.Balance);
                Assert.AreEqual(level + 1, saved.PackLevel);

                string path = Path.Combine(folder, "camp-research.txt");
                const string invalid = "v3|400|220|0|2";
                File.WriteAllText(path, invalid);
                Assert.IsFalse(saved.TryBuyDampingCase(180));
                Assert.IsTrue(saved.SaveFailed);
                Assert.AreEqual(invalid, File.ReadAllText(path));
            }
            finally { Directory.Delete(folder, true); }
        }

        [UnityTest]
        public IEnumerator FailedArrivalCanRetryWithoutAnotherTripOrDoubleCredit()
        {
            const string variable = "POLARIS_SAVE_DIRECTORY";
            string previous = Environment.GetEnvironmentVariable(variable);
            string folder = Path.Combine(Application.temporaryCachePath, "arrival-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            Environment.SetEnvironmentVariable(variable, folder);
            try
            {
                yield return SceneManager.LoadSceneAsync("FieldTrial");
                var trial = UnityEngine.Object.FindAnyObjectByType<FieldTrial>();
                trial.Deploy();
                CollectAt(trial, trial.sampleCanister.transform);
                CollectAt(trial, trial.transports[3].entry);
                trial.ConfirmDeparture();
                string path = Path.Combine(folder, "camp-research.txt");
                File.WriteAllText(path, "invalid");
                trial.AdvanceDeparture(6f);
                trial.display.Render(trial);
                Assert.IsTrue(trial.Ride.Arrived);
                Assert.AreEqual(ExpeditionPhase.InField, trial.Run.Phase);
                Assert.AreEqual("invalid", File.ReadAllText(path));
                var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
                StringAssert.Contains("Retry", ui.Q<Button>("depart").text);
                Assert.AreEqual(DisplayStyle.None, ui.Q("fade").style.display.value);
                File.WriteAllText(path, "20");
                trial.ConfirmDeparture();
                trial.ConfirmDeparture();
                Assert.AreEqual(ExpeditionPhase.Extracted, trial.Run.Phase);
                Assert.AreEqual(140L, new CampResearch(folder).Total);
            }
            finally
            {
                Environment.SetEnvironmentVariable(variable, previous);
                Directory.Delete(folder, true);
            }
        }

        [UnityTest]
        public IEnumerator RecoveredResearchSurvivesReturningToCampAndReloadingTheScene()
        {
            Assert.That(Path.GetFileName(Environment.GetEnvironmentVariable("POLARIS_SAVE_DIRECTORY")),
                Does.StartWith("polaris-tests-"));
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            var trial = UnityEngine.Object.FindAnyObjectByType<FieldTrial>();
            long startingTotal = trial.Camp.Total.Value;
            trial.Deploy();
            trial.explorer.PlaceAt(trial.sampleCanister.transform);
            trial.Interact();
            trial.Run.ApplyDamage(20);
            VehicleTests.ReturnToCamp(trial);
            trial.Interact();
            Assert.AreEqual(96, trial.Run.ResearchValue);
            Assert.AreEqual(startingTotal + 96, trial.Camp.Total);
            CheckCampLabel(trial, startingTotal + 96);

            trial.Deploy();
            trial.Creature.TakeHit(trial.Creature.MaxHealth);
            trial.explorer.PlaceAt(trial.Creature.transform);
            trial.Interact();
            VehicleTests.ReturnToCamp(trial);
            Assert.AreEqual(180, trial.Run.ResearchValue);
            long expected = startingTotal + 276;
            CheckCampLabel(trial, expected);
            trial.Deploy();
            VehicleTests.ReturnToCamp(trial);
            Assert.AreEqual(0, trial.Run.ResearchValue);
            CheckCampLabel(trial, expected);
            trial.Deploy();
            trial.ApplyExplorerDamage(100, "Test loss");
            CheckCampLabel(trial, expected);
            trial.Deploy();
            trial.explorer.PlaceAt(trial.sampleCanister.transform);
            trial.Interact();
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            trial = UnityEngine.Object.FindAnyObjectByType<FieldTrial>();
            Assert.AreEqual(ExpeditionPhase.Briefing, trial.Run.Phase);
            Assert.AreEqual(expected, trial.Camp.Total);
            CheckCampLabel(trial, expected);
        }

        static void CheckCampLabel(FieldTrial trial, long total)
        {
            trial.SetSetupOpen(true);
            trial.display.Render(trial);
            var label = trial.display.GetComponent<UIDocument>().rootVisualElement.Q<Label>("camp-research");
            Assert.AreEqual(DisplayStyle.Flex, label.style.display.value);
            Assert.AreEqual("Camp research total   " + total.ToString("N0"), label.text);
        }

        [Test]
        public void FailedCreditPreservesTheSaveAndRetriesTheSameExtractionOnce()
        {
            var folder = Path.Combine(Application.temporaryCachePath, "camp-save-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var path = Path.Combine(folder, "camp-research.txt");
                File.WriteAllText(path, "invalid");
                var camp = new CampResearch(folder);
                Assert.IsNull(camp.Total);
                var run = new Expedition(100, 2, 1, camp.TryCredit);
                run.Deploy();
                run.Collect(new FieldSample("station", "Station specimen", 0.8f, 120));
                Assert.IsFalse(run.Extract());
                Assert.IsTrue(camp.SaveFailed);
                Assert.AreEqual("invalid", File.ReadAllText(path));
                Assert.AreEqual(ExpeditionPhase.InField, run.Phase);
                Assert.AreEqual(0, run.ResearchValue);
                // Simulate storage becoming available again, including a total beyond a 32-bit int.
                File.WriteAllText(path, "3000000000");
                Assert.IsTrue(run.Extract());
                Assert.IsFalse(run.Extract());
                Assert.IsFalse(camp.SaveFailed);
                Assert.AreEqual(3000000120L, new CampResearch(folder).Total);
            }
            finally { Directory.Delete(folder, true); }
        }

        [Test]
        public void TwoOpenCampsAddToTheLatestSavedTotal()
        {
            var folder = Path.Combine(Application.temporaryCachePath, "camp-save-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var first = new CampResearch(folder);
                var second = new CampResearch(folder);
                Assert.AreEqual(0L, first.Total);
                Assert.IsTrue(first.TryCredit(120));
                Assert.IsTrue(second.TryCredit(144));
                Assert.IsTrue(first.TryCredit(96));
                Assert.AreEqual(360L, new CampResearch(folder).Total);
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        [Test]
        public void LegacyFundsAndPurchasesRemainConsistentAcrossOpenCamps()
        {
            var folder = Path.Combine(Application.temporaryCachePath, "pack-save-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "camp-research.txt");
                File.WriteAllText(path, "300");
                var first = new CampResearch(folder);
                var other = new CampResearch(folder);
                Assert.AreEqual(300L, first.Balance);
                Assert.AreEqual(0, first.PackLevel);
                using (new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
                {
                    Assert.IsFalse(first.TryBuyPackSlot(0, 120));
                    Assert.IsTrue(first.SaveFailed);
                    Assert.AreEqual("300", File.ReadAllText(path));
                }
                Assert.IsTrue(first.TryBuyPackSlot(0, 120));
                Assert.IsFalse(other.TryBuyPackSlot(0, 120), "A stale offer charged twice.");
                Assert.AreEqual(180L, other.Balance);
                Assert.IsFalse(other.TryBuyPackSlot(1, 240));
                Assert.IsTrue(other.TryCredit(60));
                Assert.IsTrue(first.TryBuyPackSlot(1, 240));
                var reopened = new CampResearch(folder);
                Assert.AreEqual(360L, reopened.Total);
                Assert.AreEqual(0L, reopened.Balance);
                Assert.AreEqual(2, reopened.PackLevel);

                File.WriteAllText(path, "v2|360|400|2");
                Assert.IsFalse(reopened.TryBuyPackSlot(2, 120));
                Assert.AreEqual("v2|360|400|2", File.ReadAllText(path));
            }
            finally { Directory.Delete(folder, true); }
        }

        [UnityTest]
        public IEnumerator CampButtonBuysNextDeploymentSpaceAndMaxPackSurvivesReload()
        {
            const string variable = "POLARIS_SAVE_DIRECTORY";
            string previous = Environment.GetEnvironmentVariable(variable);
            var folder = Path.Combine(Application.temporaryCachePath, "pack-scene-test-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable(variable, folder);
            try
            {
                yield return SceneManager.LoadSceneAsync("FieldTrial");
                yield return null;
                var trial = UnityEngine.Object.FindAnyObjectByType<FieldTrial>();
                var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
                var button = ui.Q<Button>("upgrade-pack");
                trial.SetSetupOpen(true);
                trial.display.Render(trial);
                Assert.IsFalse(button.enabledSelf);
                Assert.IsFalse(trial.TryUpgradePack(0));
                trial.Deploy();
                CollectAt(trial, trial.sampleCanister.transform);
                VehicleTests.ReturnToCamp(trial);
                trial.display.Render(trial);
                Assert.IsTrue(button.enabledSelf);
                StringAssert.Contains("120 RP", button.text);
                Assert.IsTrue(trial.SetLoadout(35, 0, 24));
                trial.display.Render(trial);
                Assert.IsFalse(ui.Q<Button>("action").enabledSelf);
                using (var press = NavigationSubmitEvent.GetPooled())
                {
                    press.target = button;
                    button.SendEvent(press);
                }
                yield return null;
                Assert.AreEqual(0L, trial.Camp.Balance);
                Assert.AreEqual(120L, trial.Camp.Total);
                Assert.AreEqual(2, trial.Run.Inventory.Capacity, "The report must retain the finished expedition's pack.");
                Assert.AreEqual(3, trial.NextPackCapacity);
                Assert.AreEqual(5.5f, trial.PreviewLimitKg(ExplorerRole.Mage, trial.NextPackCapacity));
                trial.display.Render(trial);
                StringAssert.Contains("5.8 / 6.5 kg", ui.Q<Label>("departure-weight").text);
                Assert.IsTrue(ui.Q<Button>("action").enabledSelf);
                trial.ResetLoadout();
                trial.Deploy();
                Assert.AreEqual(3, trial.Run.Inventory.Capacity);
                Assert.AreEqual(6.5f, trial.Run.Inventory.WeightLimitKg);
                Assert.IsFalse(trial.TryUpgradePack(1));
                trial.SetPaused(true);
                trial.display.Render(trial);
                Assert.AreEqual(DisplayStyle.None, ui.Q("camp-pack").style.display.value);
                Assert.IsFalse(trial.TryUpgradePack(1));
                trial.SetPaused(false);
                // Spend twelve rounds and one tonic to leave exactly 4.3 kg for three samples.
                for (int i = 0; i < 12; i++) trial.Weapon.Advance(.2f,false,true,false);
                trial.ApplyExplorerDamage(10, "Test");
                Assert.IsTrue(trial.UseHealthTonic());
                CollectMapSamples(trial);
                Assert.AreEqual(3, trial.Run.Inventory.Items.Count);
                Assert.AreEqual(6.5f, trial.Run.Inventory.MassKg, 0.0001f);
                Assert.IsTrue(trial.Run.Inventory.IsFull);
                VehicleTests.ReturnToCamp(trial);
                trial.display.Render(trial);
                yield return PressUpgradeKey();
                Assert.AreEqual(2, trial.Camp.PackLevel);
                Assert.AreEqual(3, trial.Run.Inventory.Capacity);
                Assert.IsFalse(trial.TryUpgradePack(2));

                yield return SceneManager.LoadSceneAsync("FieldTrial");
                trial = UnityEngine.Object.FindAnyObjectByType<FieldTrial>();
                trial.SetSetupOpen(true);
                trial.display.Render(trial);
                ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
                Assert.AreEqual(120L, trial.Camp.Balance);
                Assert.AreEqual(480L, trial.Camp.Total);
                StringAssert.Contains("4 slots (max)", ui.Q<Label>("camp-pack-status").text);
                Assert.AreEqual(DisplayStyle.None, ui.Q<Button>("upgrade-pack").style.display.value);
                StringAssert.Contains("7.0 kg", ui.Q<Button>("mage").text);
                trial.SelectRole(ExplorerRole.Mage);
                trial.Deploy();
                Assert.AreEqual(7f, trial.Run.Inventory.WeightLimitKg);
                trial.ApplyExplorerDamage(100, "Return to camp");
                trial.SelectRole(ExplorerRole.Fighter);
                trial.Deploy();
                CollectMapSamples(trial);
                trial.Creature.TakeHit(trial.Creature.MaxHealth);
                CollectAt(trial, trial.Creature.transform);
                Assert.AreEqual(4, trial.Run.Inventory.Items.Count);
                Assert.AreEqual(8f, trial.Run.Inventory.WeightLimitKg);
                Assert.IsTrue(trial.Run.Inventory.IsFull);
            }
            finally
            {
                Environment.SetEnvironmentVariable(variable, previous);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        static void CollectAt(FieldTrial trial, Transform site)
        {
            trial.explorer.PlaceAt(site);
            trial.Interact();
        }

        static IEnumerator PressUpgradeKey()
        {
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var focus = settings.backgroundBehavior;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.U));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = routing;
                settings.backgroundBehavior = focus;
            }
        }

        static void CollectMapSamples(FieldTrial trial)
        {
            CollectAt(trial, trial.sampleCanister.transform);
            CollectAt(trial, GameObject.Find("Soil core").transform);
            CollectAt(trial, GameObject.Find("Rock fragment").transform);
        }
    }
}
