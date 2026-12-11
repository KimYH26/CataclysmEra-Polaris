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
    // Exclude default tonics when testing exact carry thresholds.
    public abstract class FixedLoadTests
    {
        FieldRules testRules;
        FieldRules original;
        FieldTrial field;

        protected void SetFixedLoad(FieldTrial trial)
        {
            field = trial;
            original = trial.rules;
            testRules = Object.Instantiate(original);
            testRules.startingHealthTonics = 0;
            trial.rules = testRules;
        }

        [TearDown]
        public void RestoreLoad()
        {
            if (field) field.rules = original;
            if (testRules) Object.Destroy(testRules);
        }
    }

    public class FieldTrialTests : FixedLoadTests
    {
        FieldTrial trial;

        [UnitySetUp]
        public IEnumerator LoadMap()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            trial = Object.FindAnyObjectByType<FieldTrial>();
            Assert.AreEqual(ExpeditionPhase.Briefing, trial.Run.Phase);
            SetFixedLoad(trial);
            trial.Deploy();
            Assert.IsTrue(trial.Weapon.ChangeReserve(-12)); // Start these movement and sample tests at exactly 2 kg.
        }

        [Test]
        public void ForestUsesOneSunWithAPrecomputedLightPattern()
        {
            var sun = RenderSettings.sun;
            Assert.IsTrue(sun && sun.isActiveAndEnabled);
            Assert.AreEqual(LightType.Directional, sun.type);
            Assert.AreEqual(LightShadows.None, sun.shadows);
            Assert.AreEqual(1, Object.FindObjectsByType<Light>().Length);
            var mask = sun.cookie as Texture2D;
            Assert.IsNotNull(mask);
            Assert.LessOrEqual(mask.width, 1024);
            Assert.AreEqual(mask.width, mask.height);
            Assert.Greater(mask.mipmapCount, 1);
            Assert.AreEqual(TextureWrapMode.Clamp, mask.wrapMode);
        }

        [Test]
        public void CanopyShaftsShareOneUnlitMeshAndFollowTheSun()
        {
            var shafts = trial.sampleCanister.transform.parent.Find("Canopy sun shafts");
            Assert.IsNotNull(shafts);
            var renderer = shafts.GetComponent<MeshRenderer>();
            Assert.AreEqual(trial.SelectedTime == ExpeditionTime.Day, renderer.enabled);
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, renderer.shadowCastingMode);
            var material = renderer.sharedMaterial;
            Assert.AreEqual("Polaris/CanopySunShafts", material.shader.name);
            Assert.AreEqual(1, material.passCount);
            Vector3 toSun = -RenderSettings.sun.transform.forward;
            Assert.Greater(Vector3.Dot(toSun, (Vector3)material.GetVector("_ToSun")), 0.999f);

            var mesh = shafts.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(1, mesh.subMeshCount);
            Assert.That(mesh.vertexCount, Is.InRange(4, 128 * 4));
            Assert.AreEqual(0, mesh.vertexCount % 4);
            Assert.AreEqual(mesh.vertexCount / 4 * 6, mesh.GetIndexCount(0));
            var vertices = mesh.vertices;
            var shapes = new System.Collections.Generic.List<Vector4>();
            mesh.GetUVs(0, shapes);
            for (int i = 0; i < vertices.Length; i += 4)
            {
                var axis = shafts.TransformVector(vertices[i+2] - vertices[i]);
                Assert.Greater(Vector3.Dot(axis.normalized, toSun), 0.999f);
                Assert.Greater(Mathf.Abs(shapes[i].z), 0f);
                Assert.Greater(shapes[i].w, 0f);
            }
        }

        [Test]
        public void DustIsBatchedAndAnchoredInsideTheSunShafts()
        {
            var basin = trial.sampleCanister.transform.parent;
            var shafts = basin.Find("Canopy sun shafts").GetComponent<MeshFilter>().sharedMesh;
            var dust = basin.Find("Sunlit dust");
            Assert.IsNotNull(dust);
            var renderer = dust.GetComponent<MeshRenderer>();
            Assert.AreEqual(trial.SelectedTime == ExpeditionTime.Day, renderer.enabled);
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, renderer.shadowCastingMode);
            var material = renderer.sharedMaterial;
            Assert.AreEqual("Polaris/SunlitDust", material.shader.name);
            Assert.AreEqual(1, material.passCount);
            Assert.Greater(Vector3.Dot(-RenderSettings.sun.transform.forward,
                (Vector3)material.GetVector("_ToSun")), 0.999f);

            var mesh = dust.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(1, mesh.subMeshCount);
            Assert.AreEqual(0, mesh.vertexCount % shafts.vertexCount);
            int count = mesh.vertexCount / shafts.vertexCount;
            Assert.That(count, Is.InRange(1, 40));
            Assert.AreEqual(mesh.vertexCount / 4 * 6, mesh.GetIndexCount(0));
            var axes = shafts.vertices;
            var points = mesh.vertices;
            var colors = mesh.colors;
            var shapes = new System.Collections.Generic.List<Vector4>();
            mesh.GetUVs(0, shapes);
            for (int i = 0; i < points.Length; i += 4)
            {
                int j = i / (4 * count) * 4;
                var axis = axes[j+2] - axes[j];
                float t = Vector3.Dot(points[i] - axes[j], axis) / axis.sqrMagnitude;
                Assert.That(t, Is.InRange(0.06f, 0.9f));
                Assert.Less((points[i] - (axes[j] + t * axis)).sqrMagnitude, 0.00001f);
                Assert.Greater(shapes[i].z, 0f);
                Assert.Greater(colors[i].a, 0f);
                Assert.Less(new Vector2(colors[i].r - 0.5f, colors[i].g - 0.5f).magnitude, 0.4f);
            }
        }

        [Test]
        public void ForestWindSharesOneMaterialAndKeepsWoodAndRootsFixed()
        {
            var forest = trial.sampleCanister.transform.parent.Find("Basin forest");
            var material = forest.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            Assert.AreEqual("Polaris/ForestWind", material.shader.name);
            Assert.IsTrue(material.enableInstancing);
            Assert.AreEqual(1, material.GetTexture("_BaseMap").height);
            var checkedMeshes = new System.Collections.Generic.HashSet<Mesh>();
            foreach (var filter in forest.GetComponentsInChildren<MeshFilter>())
            {
                Assert.AreSame(material, filter.GetComponent<MeshRenderer>().sharedMaterial);
                var mesh = filter.sharedMesh;
                if (!checkedMeshes.Add(mesh)) continue;
                var points = mesh.vertices;
                var uv = mesh.uv;
                bool fern = mesh.name.StartsWith("Fern");
                float maxTravel = 0;
                for (int i=0; i<points.Length; i++)
                {
                    float travel = uv[i].y;
                    if ((uv[i].x < 0.2f || points[i].y <= 0f) && travel != 0f)
                        Assert.Fail(mesh.name + " has moving wood or roots.");
                    if (fern ? travel > 0f : travel < 0f)
                        Assert.Fail(mesh.name + " uses the wrong flutter speed.");
                    maxTravel = Mathf.Max(maxTravel, Mathf.Abs(travel));
                }
                Assert.That(maxTravel, Is.InRange(0.025f, 0.21f), mesh.name);
            }
            Assert.IsNotEmpty(checkedMeshes);
        }

        void WalkTo(float x, float z, bool checkExposure = false)
        {
            var target = new Vector2(x,z);
            var player = trial.explorer;
            for (int step = 0; step < 1800; ++step)
            {
                var p = player.transform.position;
                var delta = target - new Vector2(p.x,p.z);
                if (delta.magnitude < 0.12f) return;
                player.Move(delta.normalized, Vector2.zero, false, 0.02f);
                if (checkExposure) trial.ResolveHazard(step * 0.02f);
            }
            Assert.Fail($"Route blocked before reaching ({x},{z}), at {player.transform.position}");
        }

        void WalkToNorthTransport()
        {
            WalkTo(0, 17);
            trial.Interact();
            Assert.IsFalse(trial.Aboard);
            Assert.AreEqual(ExpeditionPhase.InField, trial.Run.Phase);
            WalkTo(0, 29);
            WalkTo(0, 39);
            // Continue through the new outer forest to the relocated northern stop.
            var north = trial.transports[0];
            foreach (var truck in trial.transports)
                if (truck.entry.position.z > north.entry.position.z) north = truck;
            Assert.IsTrue(NavMesh.SamplePosition(trial.explorer.transform.position, out var start, 2f, NavMesh.AllAreas));
            Assert.IsTrue(NavMesh.SamplePosition(north.entry.position, out var end, 2f, NavMesh.AllAreas));
            var path = new NavMeshPath();
            Assert.IsTrue(NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path));
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status);
            foreach (var corner in path.corners) WalkTo(corner.x, corner.z);
            trial.Interact();
            Assert.IsTrue(trial.Aboard);
            Assert.AreSame(north, trial.Ride);
            trial.ConfirmDeparture();
            trial.AdvanceDeparture(6f);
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
            WalkToNorthTransport();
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
            // Weave around the trunks west of the exposure bed. There is no graded bypass.
            WalkTo(-5,3,true);
            WalkTo(-6,7,true);
            WalkTo(-7,10,true);
            WalkTo(-6,13,true);
            WalkTo(-6,15,true);
            WalkTo(-1.3f,15.25f,true);
            WalkToNorthTransport();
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
            WalkToNorthTransport();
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
            WalkToNorthTransport();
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
