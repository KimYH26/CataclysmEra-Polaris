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
    public class VehicleTests
    {
        FieldTrial field;

        [UnitySetUp]
        public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            field = Object.FindAnyObjectByType<FieldTrial>();
            field.Deploy();
        }

        public static void ReturnToCamp(FieldTrial trial)
        {
            trial.explorer.PlaceAt(trial.transports[0].entry);
            trial.Interact();
            Assert.IsTrue(trial.Aboard);
            trial.ConfirmDeparture();
            trial.AdvanceDeparture(6f);
            Assert.AreEqual(ExpeditionPhase.Extracted, trial.Run.Phase);
        }

        [Test]
        public void EveryRouteBoardsLeavesTravelsAndResets()
        {
            Assert.AreEqual(4, field.transports.Length);
            var ui = field.display.GetComponent<UIDocument>().rootVisualElement;
            foreach (var truck in field.transports)
            {
                field.Deploy();
                var origin = truck.transform.position;
                field.explorer.PlaceAt(truck.entry);
                field.display.Render(field);
                StringAssert.Contains("Board " + truck.direction, ui.Q<Label>("notice").text);
                field.Interact();
                Assert.AreEqual(truck, field.Ride);
                Assert.AreEqual(truck.seats[0], field.explorer.transform.parent);
                Assert.AreEqual(1, truck.Occupancy);
                Assert.IsFalse(field.Weapon.Equipped);
                field.SetInventoryOpen(true);
                Assert.IsFalse(field.InventoryOpen);
                field.AdvanceDeparture(10f);
                Assert.AreEqual(origin, truck.transform.position);
                field.Interact();
                Assert.IsFalse(field.Aboard);
                Assert.IsTrue(field.explorer.GetComponent<CharacterController>().enabled);
                field.Interact();
                field.ConfirmDeparture();
                field.LeaveTransport();
                field.AdvanceDeparture(2f);
                Assert.Greater(Vector3.Distance(origin, truck.transform.position), 1f);
                Assert.AreEqual(ExpeditionPhase.InField, field.Run.Phase);
                field.SetPaused(true);
                field.AdvanceDeparture(8f);
                Assert.IsFalse(truck.Arrived);
                field.SetPaused(false);
                field.AdvanceDeparture(truck.travelSeconds - 2.2f);
                Assert.Greater(truck.Fade, 0f);
                Assert.AreEqual(ExpeditionPhase.InField, field.Run.Phase);
                field.AdvanceDeparture(1f);
                Assert.AreEqual(ExpeditionPhase.Extracted, field.Run.Phase);
                Assert.Greater(Vector3.Dot(truck.transform.position - origin, truck.transform.forward), 15f);
                field.Deploy();
                Assert.AreEqual(origin, truck.transform.position);
                Assert.AreEqual(0, truck.Occupancy);
                Assert.IsFalse(field.explorer.Seated);
            }
        }

        [UnityTest]
        public IEnumerator KeyboardCanCancelThenConfirmAndRideThroughTheFade()
        {
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var background = settings.backgroundBehavior;
            float step = Time.captureDeltaTime;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var ui = field.display.GetComponent<UIDocument>().rootVisualElement;
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                Time.captureDeltaTime = 0.05f;
                field.explorer.PlaceAt(field.transports[1].entry);
                yield return Press(Key.E);
                Assert.IsTrue(field.Aboard);
                Assert.AreEqual(DisplayStyle.Flex, ui.Q("ride").style.display.value);
                yield return Press(Key.E);
                Assert.IsFalse(field.Aboard);
                yield return Press(Key.E);
                yield return Press(Key.Enter);
                Assert.IsTrue(field.Ride.Moving);
                bool faded = false;
                for (int i = 0; i < 120 && field.Run.Phase == ExpeditionPhase.InField; i++)
                {
                    faded |= ui.Q("fade").style.opacity.value > 0.9f;
                    yield return null;
                }
                Assert.IsTrue(faded);
                Assert.AreEqual(ExpeditionPhase.Extracted, field.Run.Phase);
                // The report fades in using real time, independently of the simulated travel step.
                float deadline = Time.realtimeSinceStartup + 3f;
                while (ui.Q("fade").style.display.value != DisplayStyle.None && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.AreEqual(DisplayStyle.None, ui.Q("fade").style.display.value);
                Assert.AreEqual(DisplayStyle.Flex, ui.Q("panel").style.display.value);
                StringAssert.Contains("East transport", ui.Q<Label>("report").text);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                Time.captureDeltaTime = step;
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

        [Test]
        public void NewExposureZoneDamagesCargoWhileTheOuterRoadBypassesIt()
        {
            field.explorer.PlaceAt(field.sampleCanister.transform);
            field.Interact();
            var marker = new GameObject("Route test").transform;
            try
            {
                marker.position = new Vector3(30, 0.1f, 3);
                field.explorer.PlaceAt(marker);
                field.ResolveHazard(10f);
                Assert.AreEqual(100f, field.Run.Inventory.Items[0].Integrity);
                marker.position = new Vector3(23, 0.1f, 3);
                field.explorer.PlaceAt(marker);
                field.ResolveHazard(12f);
                Assert.AreEqual(80f, field.Run.Inventory.Items[0].Integrity);
            }
            finally { Object.Destroy(marker.gameObject); }
        }

        [Test]
        public void FourDistinctSeatsRejectDuplicateAndFifthPassengers()
        {
            var truck = field.transports[0];
            Assert.AreEqual(4, truck.Capacity);
            var riders = new FieldExplorer[5];
            for (int i = 0; i < riders.Length; i++)
            {
                riders[i] = Object.Instantiate(field.explorer);
                Assert.AreEqual(i < 4, truck.Board(riders[i]));
                if (i < 4) Assert.AreSame(truck.seats[i], riders[i].transform.parent);
                Assert.IsFalse(truck.Board(riders[i]));
            }
            Assert.AreEqual(4, truck.Occupancy);
            Assert.IsTrue(truck.Leave(riders[1]));
            Assert.IsTrue(truck.Board(riders[4]));
            Assert.AreSame(truck.seats[1], riders[4].transform.parent);
            foreach (var rider in riders)
            {
                truck.Leave(rider);
                Object.Destroy(rider.gameObject);
            }
        }

        [Test]
        public void SurveyAndCargoSettleOnlyAfterArrival()
        {
            long before = field.Camp.Total.Value;
            field.explorer.PlaceAt(field.surveySites[0]);
            field.Interact();
            field.Interact();
            Assert.AreEqual(1, field.SurveyCount);
            field.explorer.PlaceAt(field.sampleCanister.transform);
            field.Interact();
            field.explorer.PlaceAt(field.transports[2].entry);
            field.Interact();
            field.ConfirmDeparture();
            field.AdvanceDeparture(2f);
            Assert.AreEqual(before, field.Camp.Total);
            field.AdvanceDeparture(5f);
            field.ConfirmDeparture();
            field.AdvanceDeparture(5f);
            Assert.AreEqual(before + 120, field.Camp.Total);
            field.display.Render(field);
            var ui = field.display.GetComponent<UIDocument>().rootVisualElement;
            StringAssert.Contains("Surveys recovered   1/", ui.Q<Label>("report").text);
            field.Deploy();
            Assert.Zero(field.SurveyCount);
        }

        [Test]
        public void ExpandedBasinConnectsAllStopsSurveysAndSamples()
        {
            var bounds = GameObject.Find("Survey terrain").GetComponent<Collider>().bounds;
            Assert.AreEqual(176f, bounds.size.x, 0.01f);
            Assert.AreEqual(208f, bounds.size.z, 0.01f);
            Assert.GreaterOrEqual(field.surveySites.Length, 2);
            Assert.GreaterOrEqual(field.hazards.Length, 2);
            Assert.IsTrue(NavMesh.SamplePosition(field.insertion.position, out var start, 2f, NavMesh.AllAreas));
            void Check(Vector3 destination)
            {
                Assert.IsTrue(NavMesh.SamplePosition(destination, out var end, 1.8f, NavMesh.AllAreas), destination.ToString());
                var path = new NavMeshPath();
                Assert.IsTrue(NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path));
                Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, destination.ToString());
            }
            foreach (var truck in field.transports) Check(truck.entry.position);
            foreach (var site in field.surveySites) Check(site.position);
            foreach (var site in field.rules.additionalSamples) Check(site.position);
            Check(field.sampleCanister.transform.position);
            Check(field.rules.creatureSpawn);
            Check(field.rules.listenerHabitat);
            foreach (var habitat in field.rules.outerHabitats) Check(habitat);
        }

        [Test]
        public void ForestCanopyCoversMostOfTheInteriorAndRoadsStayOutside()
        {
            var basin = field.sampleCanister.transform.parent;
            Assert.IsNull(basin.Find("Access trail"));
            Assert.IsNull(basin.Find("West bypass"));
            var roads = basin.Find("Perimeter road").GetComponent<MeshFilter>().sharedMesh;
            foreach (var v in roads.vertices)
                Assert.IsTrue(Mathf.Abs(v.x) >= 27.99f || Mathf.Abs(v.z - 3f) >= 33.99f);

            // Sample the actual crowns without adding solid foliage to the playable scene.
            var canopy = basin.Find("Basin forest/Canopy");
            var probes = new System.Collections.Generic.List<MeshCollider>();
            try
            {
                foreach (var tree in canopy.GetComponentsInChildren<MeshFilter>())
                {
                    Assert.IsNotNull(tree.GetComponent<CapsuleCollider>());
                    var probe = tree.gameObject.AddComponent<MeshCollider>();
                    probe.sharedMesh = tree.sharedMesh;
                    probes.Add(probe);
                }
                Physics.SyncTransforms();
                int covered = 0, total = 0;
                for (int x = -24; x <= 24; x += 4)
                for (int z = -27; z <= 33; z += 4)
                {
                    total++;
                    var ray = new Ray(new Vector3(x, 40, z), Vector3.down);
                    foreach (var probe in probes)
                    {
                        if (!probe.bounds.IntersectRay(ray) || !probe.Raycast(ray, out _, 34f)) continue;
                        covered++;
                        break;
                    }
                }
                Assert.Greater(covered / (float)total, 0.85f);
            }
            finally
            {
                foreach (var probe in probes) Object.DestroyImmediate(probe);
            }
        }
    }
}
