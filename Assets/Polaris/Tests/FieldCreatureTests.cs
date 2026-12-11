using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Polaris.Tests
{
    public class FieldCreatureTests
    {
        FieldTrial trial;
        FieldCreature creature;
        Transform marker;
        GameObject wall;
        float previousStep;

        [UnitySetUp]
        public IEnumerator LoadField()
        {
            previousStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            trial = Object.FindAnyObjectByType<FieldTrial>();
            trial.Deploy();
            creature = trial.Creature;
            marker = new GameObject("Test player position").transform;
        }

        [TearDown]
        public void CleanUp()
        {
            Time.captureDeltaTime = previousStep;
            if (wall) Object.Destroy(wall);
            if (marker) Object.Destroy(marker.gameObject);
        }

        void MovePlayer(Vector3 position)
        {
            marker.position = position;
            trial.explorer.PlaceAt(marker);
            Physics.SyncTransforms();
        }

        IEnumerator ApproachListenerQuietly()
        {
            var listener = trial.Listener;
            MovePlayer(listener.transform.position + Vector3.right * 3.2f + Vector3.up * 0.5f);
            for (int i = 0; i < 45; ++i)
            {
                trial.explorer.Move(Vector2.zero, Vector2.zero, false, 1f / 60f);
                yield return null;
            }
            Assert.AreEqual(CreatureState.Idle, listener.State);
        }

        IEnumerator WaitForListener(CreatureState state, int frames = 180)
        {
            for (int i = 0; i < frames && trial.Listener.State != state; ++i) yield return null;
            Assert.AreEqual(state, trial.Listener.State);
        }

        [UnityTest]
        public IEnumerator ListenerIgnoresSightWalkingAndStationarySprintButStrikesOneAudibleFootstepOnce()
        {
            yield return ApproachListenerQuietly();
            var player = trial.explorer;
            player.Move(Vector2.left, Vector2.zero, false, 0.05f);
            player.Move(Vector2.zero, Vector2.zero, true, 0.05f);
            for (int i = 0; i < 20; ++i) yield return null;
            Assert.AreEqual(CreatureState.Idle, trial.Listener.State);
            player.Move(Vector2.right, Vector2.zero, true, 0.08f);
            yield return WaitForListener(CreatureState.Windup);
            Assert.AreEqual(100, trial.Run.Health);
            trial.SetPaused(true);
            for (int i = 0; i < 55; ++i) yield return null;
            Assert.AreEqual(100, trial.Run.Health);
            trial.SetPaused(false);
            yield return WaitForListener(CreatureState.Idle, 300);
            Assert.AreEqual(75, trial.Run.Health);
            Assert.Greater(trial.Run.BleedingSeconds, 0f);
        }

        [UnityTest]
        public IEnumerator ListenerAttacksAbandonedSoundAndLocksTheCircleDuringWindup()
        {
            yield return ApproachListenerQuietly();
            trial.explorer.Move(Vector2.up, Vector2.zero, true, 0.05f);
            var origin = trial.explorer.transform.position;
            MovePlayer(trial.rules.listenerHabitat + Vector3.right * 6);
            yield return WaitForListener(CreatureState.Windup);
            var ring = trial.Listener.transform.Find("Listener strike").GetComponent<LineRenderer>();
            Assert.IsTrue(ring.enabled);
            Vector3 center = (ring.GetPosition(0) + ring.GetPosition(ring.positionCount / 2)) * 0.5f;
            Assert.AreEqual(origin.x, center.x, 0.05f);
            Assert.AreEqual(origin.z, center.z, 0.05f);
            trial.explorer.View.transform.forward = Vector3.up;
            trial.Weapon.Advance(0.25f, false, true, false);
            yield return null;
            Assert.AreEqual(CreatureState.Windup, trial.Listener.State);
            Assert.AreEqual(center, (ring.GetPosition(0) + ring.GetPosition(ring.positionCount / 2)) * 0.5f);
            for (int i = 0; i < 52; ++i) yield return null;
            Assert.IsFalse(ring.enabled);
            Assert.AreEqual(100, trial.Run.Health);
        }

        [UnityTest]
        public IEnumerator DistantShotDrawsListenerToSourceAndSilenceDoesNotUpdateDestination()
        {
            var listener = trial.Listener;
            var agent = listener.GetComponent<NavMeshAgent>();
            MovePlayer(new Vector3(-21, 1, -21));
            trial.explorer.View.transform.forward = Vector3.up;
            trial.Weapon.Advance(0.3f, false, true, false);
            yield return null;
            Assert.AreEqual(CreatureState.Idle, listener.State);
            var source = creature.transform.position;
            creature.ResetEncounter(trial, trial.rules.outerHabitats[0]);
            MovePlayer(source);
            for (int i = 0; i < 10; ++i) yield return null;
            trial.explorer.Move(Vector2.right, Vector2.zero, true, 0.04f);
            yield return null;
            Assert.AreEqual(CreatureState.Idle, listener.State);
            source = trial.explorer.transform.position;
            trial.explorer.View.transform.forward = Vector3.up;
            trial.Weapon.Advance(0.3f, false, true, false);
            yield return WaitForListener(CreatureState.Chase);
            Assert.Less(Vector3.Distance(agent.destination, source), 1f);
            MovePlayer(trial.insertion.position);
            for (int i = 0; i < 12; ++i) yield return null;
            Assert.Less(Vector3.Distance(agent.destination, source), 1f);

            var next = trial.rules.listenerHabitat + Vector3.right * 3.2f;
            MovePlayer(next);
            trial.explorer.View.transform.forward = Vector3.up;
            trial.Weapon.Advance(0.3f, false, true, false);
            yield return null;
            yield return null;
            Assert.Less(Vector3.Distance(agent.destination, next), 1f, "A newer sound redirects the pursuit.");
        }

        [UnityTest]
        public IEnumerator DownedListenerCancelsStrikeYieldsOneSampleAndResetsOnDeployment()
        {
            yield return ApproachListenerQuietly();
            var listener = trial.Listener;
            trial.explorer.Move(Vector2.up, Vector2.zero, true, 0.05f);
            yield return WaitForListener(CreatureState.Windup);
            listener.TakeHit(listener.MaxHealth);
            Assert.IsFalse(listener.transform.Find("Listener strike").GetComponent<LineRenderer>().enabled);
            MovePlayer(listener.transform.position + Vector3.back);
            trial.Interact();
            trial.Interact();
            Assert.AreEqual(1, trial.Run.Inventory.Items.Count);
            Assert.AreEqual("Listener tissue", trial.Run.Inventory.Items[0].Name);
            trial.ApplyExplorerDamage(100, "End trial");
            trial.Deploy();
            Assert.AreSame(listener, trial.Listener);
            Assert.AreEqual(CreatureState.Idle, listener.State);
            Assert.AreEqual(listener.MaxHealth, listener.Health);
        }

        void BlockSight()
        {
            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = (trial.explorer.transform.position + creature.transform.position) * 0.5f + Vector3.up;
            wall.transform.localScale = new Vector3(3f, 3f, 0.4f);
            Physics.SyncTransforms();
        }

        void Shoot()
        {
            trial.explorer.View.transform.LookAt(creature.transform.position + Vector3.up * 0.85f);
            trial.Weapon.Advance(0.25f, true, true, false);
        }

        [UnityTest]
        public IEnumerator EHarvestsAtTheFallSiteAndExtractionScoresTheCarriedTissue()
        {
            MovePlayer(new Vector3(0f, 0f, -2.8f));
            trial.Interact();
            var inventory = trial.Run.Inventory;
            Assert.AreEqual(1, inventory.Items.Count);

            var spawn = creature.transform.position;
            Assert.IsTrue(creature.GetComponent<NavMeshAgent>().Warp(spawn + Vector3.back * 4f));
            var fallSite = creature.transform.position;
            MovePlayer(fallSite + Vector3.back * 1.8f);
            trial.Interact();
            Assert.AreEqual(1, inventory.Items.Count);
            MovePlayer(fallSite + Vector3.back * 5f);
            Shoot();
            Shoot();
            Shoot();
            Assert.AreEqual(CreatureState.Down, creature.State);
            MovePlayer(spawn);
            trial.Interact();
            Assert.AreEqual(1, inventory.Items.Count);

            MovePlayer(fallSite + Vector3.back);
            trial.display.Render(trial);
            var hud = trial.display.GetComponent<UIDocument>().rootVisualElement;
            StringAssert.Contains("[E]  Harvest", hud.Q<Label>("notice").text);
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var focus = settings.backgroundBehavior;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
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
            Assert.AreEqual(2, inventory.Items.Count);
            var tissue = inventory.Items[1];
            Assert.AreEqual("Creature tissue", tissue.Name);
            Assert.AreEqual(trial.rules.creatureSampleMassKg, tissue.MassKg);
            Assert.AreEqual(100f, tissue.Integrity);
            Assert.AreEqual(0, trial.Run.ResearchValue);
            Assert.IsNull(trial.NearestPickup());
            trial.Run.ApplyDamage(20);
            Assert.AreEqual(144, tissue.Value);
            VehicleTests.ReturnToCamp(trial);
            trial.Interact();
            Assert.AreEqual(ExpeditionPhase.Extracted, trial.Run.Phase);
            Assert.AreEqual(240, trial.Run.ResearchValue);
            trial.display.Render(trial);
            StringAssert.Contains("240 of 300", hud.Q<Label>("description").text);
            StringAssert.Contains("Creature tissue   80%", hud.Q<Label>("description").text);
        }

        [Test]
        public void FullPackKeepsTissueAvailableAndDroppingItDoesNotRefreshTheCarcass()
        {
            MovePlayer(new Vector3(0f, 0f, -2.8f));
            trial.Interact();
            MovePlayer(trial.rules.additionalSamples[0].position);
            trial.Interact();
            var inventory = trial.Run.Inventory;
            Assert.IsTrue(inventory.IsFull);
            creature.TakeHit(creature.MaxHealth);
            var nearCarcass = creature.transform.position + Vector3.back;
            MovePlayer(nearCarcass);
            trial.Interact();
            Assert.IsTrue(trial.NearestPickup().CanHarvest);
            trial.display.Render(trial);
            var ui = trial.display.GetComponent<UIDocument>().rootVisualElement;
            StringAssert.Contains("Pack full", ui.Q<Label>("notice").text);

            trial.SetInventoryOpen(true);
            Assert.IsTrue(trial.Drop(inventory.Items[0]));
            trial.Interact();
            Assert.AreEqual(1, inventory.Items.Count);
            trial.SetInventoryOpen(false);
            trial.SetPaused(true);
            trial.Interact();
            Assert.AreEqual(1, inventory.Items.Count);
            trial.SetPaused(false);
            trial.Interact();
            var tissue = inventory.Items[1];
            Assert.AreEqual("creature-tissue", tissue.Id);
            trial.Run.ApplyDamage(20);
            var dropPoint = trial.insertion.position;
            MovePlayer(dropPoint);
            trial.SetInventoryOpen(true);
            Assert.IsTrue(trial.Drop(tissue));
            trial.SetInventoryOpen(false);
            MovePlayer(nearCarcass);
            Assert.IsFalse(trial.NearestPickup().CanHarvest);
            MovePlayer(dropPoint);
            Assert.AreSame(tissue, trial.NearestPickup().Sample);
            trial.Interact();
            Assert.AreSame(tissue, inventory.Items[1]);
            Assert.AreEqual(80f, tissue.Integrity);
        }

        [Test]
        public void UnreturnedTissueEarnsNothingAndEachDeploymentHasOneFreshSample()
        {
            creature.TakeHit(creature.MaxHealth);
            MovePlayer(creature.transform.position);
            trial.Interact();
            trial.Interact();
            var inventory = trial.Run.Inventory;
            Assert.AreEqual(1, inventory.Items.Count);
            var first = inventory.Items[0];
            MovePlayer(trial.insertion.position);
            trial.SetInventoryOpen(true);
            Assert.IsTrue(trial.Drop(first));
            trial.SetInventoryOpen(false);
            VehicleTests.ReturnToCamp(trial);
            Assert.AreEqual(ExpeditionPhase.Extracted, trial.Run.Phase);
            Assert.AreEqual(0, trial.Run.ResearchValue);

            trial.Deploy();
            Assert.IsNull(trial.NearestPickup(), "A dropped sample remained at the insertion point.");
            MovePlayer(creature.transform.position);
            trial.Interact();
            Assert.IsEmpty(inventory.Items);
            creature.TakeHit(creature.MaxHealth);
            trial.Interact();
            Assert.AreEqual(1, inventory.Items.Count);
            Assert.AreNotSame(first, inventory.Items[0]);
            Assert.AreEqual(180, inventory.Items[0].Value);
            trial.ApplyExplorerDamage(100, "Test loss");
            Assert.AreEqual(ExpeditionPhase.Lost, trial.Run.Phase);
            Assert.IsEmpty(inventory.Items);
            Assert.AreEqual(0, trial.Run.ResearchValue);
        }

        [UnityTest]
        public IEnumerator PursuitClosesDistanceAndStrikeDamagesExplorerAndCarriedSample()
        {
            Assert.AreEqual(2 + trial.rules.outerHabitats.Length, Object.FindObjectsByType<FieldCreature>(FindObjectsSortMode.None).Length);
            Assert.AreEqual(CreatureState.Idle, creature.State);
            MovePlayer(new Vector3(0f, 0f, -2.8f));
            trial.Interact();
            Assert.IsTrue(trial.Run.CarriesSample);
            Vector3 start = creature.transform.position;
            MovePlayer(start + Vector3.back * 7f);
            trial.SetInventoryOpen(true);
            for (int i = 0; i < 45; i++) yield return null;
            Assert.AreEqual(CreatureState.Chase, creature.State);
            Assert.Greater(Vector3.Distance(start, creature.transform.position), 0.5f);
            for (int i = 0; i < 230 && trial.Run.Health == 100; i++) yield return null;
            var agent = creature.GetComponent<NavMeshAgent>();
            Assert.AreEqual(85, trial.Run.Health,
                $"State {creature.State}, creature {creature.transform.position}, player {trial.explorer.transform.position}, path {agent.pathStatus}, remaining {agent.remainingDistance}");
            Assert.AreEqual(85, trial.Run.Inventory.Items[0].Integrity);
            StringAssert.Contains("Creature", trial.DamageNotice);
            Assert.Greater(trial.Run.BleedingSeconds, 0f);
            for (int i = 0; i < 12; i++) yield return null;
            Assert.AreEqual(85, trial.Run.Health);
            trial.Run.ApplyDamage(70);
            for (int i = 0; i < 170 && trial.Run.Health > 0; i++) yield return null;
            Assert.AreEqual(ExpeditionPhase.Lost, trial.Run.Phase);
            Assert.IsFalse(trial.InventoryOpen);
            Assert.IsEmpty(trial.Run.Inventory.Items);
        }

        [UnityTest]
        public IEnumerator CoverBlocksDetectionAndSteppingAwayAvoidsTheStrike()
        {
            Vector3 start = creature.transform.position;
            MovePlayer(start + Vector3.back * 4f);
            BlockSight();
            for (int i = 0; i < 18; i++) yield return null;
            Assert.AreEqual(CreatureState.Idle, creature.State);
            wall.SetActive(false);
            MovePlayer(start + Vector3.back * 1.55f);
            for (int i = 0; i < 12 && creature.State != CreatureState.Windup; i++) yield return null;
            Assert.AreEqual(CreatureState.Windup, creature.State);
            trial.SetPaused(true);
            for (int i = 0; i < 34; i++) yield return null;
            Assert.AreEqual(CreatureState.Windup, creature.State);
            Assert.AreEqual(100, trial.Run.Health);
            MovePlayer(start + Vector3.back * 7f);
            trial.SetPaused(false);
            for (int i = 0; i < 34; i++) yield return null;
            Assert.AreEqual(CreatureState.Chase, creature.State);
            Assert.AreEqual(100, trial.Run.Health);
            MovePlayer(new Vector3(-8f, 0f, 17f));
            for (int i = 0; i < 540 && creature.State != CreatureState.Idle; i++) yield return null;
            Assert.AreEqual(CreatureState.Idle, creature.State);
            Assert.Less(Vector3.Distance(start, creature.transform.position), 0.5f);
        }

        [UnityTest]
        public IEnumerator ThreeUnobstructedCarbineHitsDropCreatureUntilRedeployment()
        {
            MovePlayer(creature.transform.position + Vector3.back * 7f);
            BlockSight();
            Shoot();
            Assert.AreEqual(60, creature.Health);
            Assert.AreEqual(19, trial.Weapon.Loaded);
            wall.SetActive(false);
            Physics.SyncTransforms();
            var body = creature.transform.Find("Body");
            Shoot();
            Assert.AreEqual(40, creature.Health);
            trial.display.Render(trial);
            var feedback = trial.display.GetComponent<UIDocument>().rootVisualElement.Q<Label>("creature-hit");
            StringAssert.Contains("40 / 60", feedback.text);
            Shoot();
            Assert.AreEqual(20, creature.Health);
            Shoot();
            Assert.AreEqual(0, creature.Health);
            Assert.AreEqual(CreatureState.Down, creature.State);
            Assert.IsFalse(creature.GetComponent<NavMeshAgent>().enabled);
            foreach (var hitbox in creature.GetComponentsInChildren<Collider>()) Assert.IsFalse(hitbox.enabled);
            MovePlayer(creature.transform.position + Vector3.back);
            for (int i = 0; i < 35; i++) yield return null;
            Assert.Greater(Quaternion.Angle(body.localRotation, Quaternion.identity), 70f);
            Assert.AreEqual("Creature down", feedback.text);
            Assert.AreEqual(100, trial.Run.Health);
            Assert.AreEqual(0, trial.Run.ResearchValue);
            VehicleTests.ReturnToCamp(trial);
            trial.Deploy();
            Assert.AreSame(creature, trial.Creature);
            Assert.AreEqual(60, creature.Health);
            Assert.AreEqual(CreatureState.Idle, creature.State);
            Assert.IsTrue(creature.GetComponent<NavMeshAgent>().isOnNavMesh);
            Assert.Less(Quaternion.Angle(body.localRotation, Quaternion.identity), 0.1f);
            foreach (var hitbox in creature.GetComponentsInChildren<Collider>()) Assert.IsTrue(hitbox.enabled);
        }
    }
}
