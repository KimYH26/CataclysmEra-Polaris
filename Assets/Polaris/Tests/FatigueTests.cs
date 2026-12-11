using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Polaris.Tests
{
    public class FatigueTests : IsolatedCampTests
    {
        FieldTrial field;
        FieldExplorer player;
        VisualElement ui;
        const float Step = 0.02f;

        [UnitySetUp]
        public IEnumerator LoadCamp()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            field = Object.FindAnyObjectByType<FieldTrial>();
            player = field.explorer;
            ui = field.display.GetComponent<UIDocument>().rootVisualElement;
        }

        // Walk back and forth on flat ground at insertion, measuring actual distance.
        float Travel(int steps, bool sprint = false)
        {
            float metres = 0f;
            for (int i = 0; i < steps; i++)
            {
                var start = player.transform.position;
                var direction = i % 20 < 10 ? Vector2.right : Vector2.left;
                player.Move(direction, Vector2.zero, sprint, Step);
                metres += Vector3.ProjectOnPlane(player.transform.position - start, Vector3.up).magnitude;
            }
            return metres;
        }

        [UnityTest]
        public IEnumerator CampChoiceControlsPickupAndCannotChangeMidExpedition()
        {
            field.SetSetupOpen(true);
            field.display.Render(field);
            Assert.IsTrue(ui.Q<Button>("fighter").ClassListContains("selected"));
            var mage = ui.Q<Button>("mage");
            StringAssert.Contains("4.0 kg", mage.text);
            using (var press = NavigationSubmitEvent.GetPooled())
            {
                press.target = mage;
                mage.SendEvent(press);
            }
            yield return null;
            field.Deploy();
            field.SelectRole(ExplorerRole.Fighter);
            Assert.AreEqual(ExplorerRole.Mage, field.SelectedRole);
            Assert.AreEqual(4f, field.Run.Inventory.WeightLimitKg);
            player.PlaceAt(GameObject.Find("Rock fragment").transform);
            field.Interact();
            Assert.IsEmpty(field.Run.Inventory.Items);
            field.SetInventoryOpen(true);
            Assert.AreEqual(2.9f, field.Run.Inventory.MassKg, 0.0001f);
            field.ApplyExplorerDamage(10, "Test");
            Assert.IsTrue(field.UseHealthTonic());
            Assert.IsTrue(field.DropReserve(24));
            field.SetInventoryOpen(false);
            for (int i = 0; i < 12; i++) field.Weapon.Advance(.2f,false,true,false);
            field.Interact();
            Assert.AreEqual(1, field.Run.Inventory.Items.Count);
            Assert.AreEqual(4f, field.Run.Inventory.MassKg, 0.0001f);
            field.display.Render(field);
            StringAssert.Contains("MAGE", ui.Q<Label>("field-role").text);
            StringAssert.Contains("4.0 / 4.0 kg", ui.Q<Label>("carry-weight").text);
        }

        [Test]
        public void CameraFollowsRealSprintTravelAndSettlesWithoutChangingLook()
        {
            field.Deploy();
            var eye=player.View.transform;
            var rest=eye.localPosition;
            var rotation=eye.localRotation;
            Travel(25);
            Assert.AreEqual(rest,eye.localPosition);
            float left=0,right=0,low=0,high=0;
            for(int i=0;i<80;i++)
            {
                player.Move(i%20<10 ? Vector2.right : Vector2.left,Vector2.zero,true,Step);
                var offset=eye.localPosition-rest;
                left=Mathf.Min(left,offset.x); right=Mathf.Max(right,offset.x);
                low=Mathf.Min(low,offset.y); high=Mathf.Max(high,offset.y);
                Assert.Less(offset.magnitude,.034f);
                Assert.AreEqual(rotation,eye.localRotation);
            }
            Assert.Less(left,-.01f); Assert.Greater(right,.01f);
            Assert.Less(low,-.02f); Assert.Greater(high,.02f);
            for(int i=0;i<12;i++) player.Move(Vector2.zero,Vector2.zero,true,Step);
            Assert.AreEqual(rest,eye.localPosition);
            player.CameraMotionStrength=0;
            Travel(24,true);
            Assert.AreEqual(rest,eye.localPosition);
        }

        [Test]
        public void JumpPauseAndBoardingDoNotCarryCameraOffsetsForward()
        {
            field.Deploy();
            var eye=player.View.transform;
            var rest=eye.localPosition;
            Travel(20,true);
            Assert.AreNotEqual(rest,eye.localPosition);
            player.Move(Vector2.up,Vector2.zero,true,Step,true);
            for(int i=0;i<11;i++) player.Move(Vector2.up,Vector2.zero,true,Step);
            Assert.IsFalse(player.Grounded);
            Assert.AreEqual(rest,eye.localPosition);
            player.PlaceAt(field.insertion);
            Travel(20,true);
            field.SetPaused(true);
            Assert.AreEqual(rest,eye.localPosition);
            field.SetPaused(false);
            Travel(20,true);
            Assert.AreNotEqual(rest,eye.localPosition);
            player.Sit(field.transports[0].entry);
            Assert.AreEqual(rest,eye.localPosition);
            player.PlaceAt(field.insertion);
            Assert.AreEqual(rest,eye.localPosition);
        }

        [Test]
        public void LoadAndSprintingIncreaseCostPerMetreAndDroppingWeightReducesItImmediately()
        {
            field.Deploy();
            float metres = Travel(100);
            Assert.Greater(metres, 8f);
            float light = player.Fatigue / metres;
            Assert.Greater(light, 0f);
            float before = player.Fatigue;
            metres = Travel(100, true);
            Assert.Greater((player.Fatigue - before) / metres, light);

            var sample = new FieldSample("test", "Test", 2f, 1);
            Assert.IsTrue(field.Run.Collect(sample));
            before = player.Fatigue;
            metres = Travel(100);
            float loaded = (player.Fatigue - before) / metres;
            Assert.Greater(loaded, light);
            Assert.IsTrue(field.Run.Drop(sample));
            before = player.Fatigue;
            metres = Travel(100);
            Assert.AreEqual(light, (player.Fatigue - before) / metres, 0.001f);

            field.ApplyExplorerDamage(100, "New deployment");
            field.SelectRole(ExplorerRole.Mage);
            field.Deploy();
            Assert.Zero(player.Fatigue);
            metres = Travel(100);
            Assert.Greater(player.Fatigue / metres, light);
        }

        [Test]
        public void ExhaustionRestrictsSprintUntilRestedAndNeverStopsWalking()
        {
            field.Deploy();
            float freshSprint = Travel(20, true);
            Travel(1500, true);
            Assert.AreEqual(100f, player.Fatigue);
            Assert.IsTrue(player.Exhausted);
            float tiredWalk = Travel(20);
            Assert.Greater(tiredWalk, 0f);
            Assert.AreEqual(tiredWalk, Travel(20, true), 0.01f);
            field.display.Render(field);
            Assert.AreEqual(DisplayStyle.Flex, ui.Q("condition-fatigue").style.display.value);
            Assert.AreEqual("100%", ui.Q<Label>("fatigue-percent").text);
            Assert.IsTrue(ui.Q("fatigue-panel").ClassListContains("tired"));

            for (int i = 0; i < 200; i++) player.Move(Vector2.zero, Vector2.zero, false, Step);
            Assert.AreEqual(68f, player.Fatigue, 0.01f);
            Assert.IsTrue(player.Exhausted);
            for (int i = 0; i < 60; i++) player.Move(Vector2.zero, Vector2.zero, false, Step);
            Assert.IsFalse(player.Exhausted);
            Assert.AreEqual(freshSprint, Travel(20, true), 0.01f);
            for (int i = 0; i < 450; i++) player.Move(Vector2.zero, Vector2.zero, false, Step);
            Assert.Zero(player.Fatigue);
            field.display.Render(field);
            Assert.AreEqual("0%", ui.Q<Label>("fatigue-percent").text);
            Assert.AreEqual(DisplayStyle.None, ui.Q("condition-fatigue").style.display.value);
            Assert.IsFalse(ui.Q("fatigue-panel").ClassListContains("tired"));
            Assert.Zero(ui.Q("fatigue-fill").style.width.value.value);
        }

        [UnityTest]
        public IEnumerator MageFatigueBarTracksMovementAcrossFromQuickSlot()
        {
            field.SelectRole(ExplorerRole.Mage);
            field.Deploy();
            Travel(400, true);
            yield return null;
            yield return null;
            var hud = ui.Q("hud").worldBound;
            var bar = ui.Q("fatigue-panel").worldBound;
            var slot = ui.Q("quick-slot").worldBound;
            Assert.Greater(bar.width, bar.height);
            Assert.Less(bar.center.x, hud.center.x);
            Assert.That(hud.yMax - bar.yMax, Is.InRange(0f, 32f));
            Assert.Greater(slot.height, 0f);
            Assert.Greater(slot.xMin, hud.center.x);
            field.display.Render(field);
            var fill = ui.Q("fatigue-fill").style.width.value;
            Assert.AreEqual(LengthUnit.Percent, fill.unit);
            Assert.Greater(player.Fatigue, 0f);
            Assert.AreEqual(player.Fatigue, fill.value, 0.01f);
            field.SetInventoryOpen(true);
            field.display.Render(field);
            Assert.AreEqual(DisplayStyle.None, ui.Q("field-corner").style.display.value);
            StringAssert.Contains("Fatigue", ui.Q<Label>("pack-fatigue").text);
        }

        [UnityTest]
        public IEnumerator PausingFreezesFatigueAndRestWorksWithPackOpenOrSeated()
        {
            field.Deploy();
            Travel(400, true);
            float before = player.Fatigue;
            field.SetPaused(true);
            yield return null;
            yield return null;
            Assert.AreEqual(before, player.Fatigue);
            field.SetPaused(false);
            field.SetInventoryOpen(true);
            yield return null;
            yield return null;
            Assert.Less(player.Fatigue, before);
            StringAssert.Contains("Fatigue", ui.Q<Label>("pack-fatigue").text);
            field.SetInventoryOpen(false);
            player.PlaceAt(field.transports[0].entry);
            field.Interact();
            Assert.IsTrue(field.Aboard);
            before = player.Fatigue;
            yield return null;
            yield return null;
            Assert.Less(player.Fatigue, before);
            Assert.Greater(player.Fatigue, 0f);
        }
    }
}
