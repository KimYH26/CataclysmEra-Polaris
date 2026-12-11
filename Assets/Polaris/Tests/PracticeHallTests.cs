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
    public sealed class PracticeHallTests : IsolatedCampTests
    {
        FieldTrial field;
        PracticeHall hall;
        VisualElement ui;

        [UnitySetUp]
        public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            field=Object.FindAnyObjectByType<FieldTrial>();
            ui=field.display.GetComponent<UIDocument>().rootVisualElement;
            yield return null;
        }

        void Click(string id)
        {
            var button=ui.Q<Button>(id);
            Assert.IsTrue(button.enabledInHierarchy);
            using var e=NavigationSubmitEvent.GetPooled();
            e.target=button;
            button.SendEvent(e);
            field.display.Render(field);
        }

        void Enter()
        {
            if(field.SetupOpen) Click("close-setup");
            hall=field.Hall;
            Assert.NotNull(hall);
            Physics.SyncTransforms();
        }

        [UnityTest]
        public IEnumerator LobbyDeskRestoresCameraNightReportAndDeployment()
        {
            Assert.IsTrue(field.WalkingLobby);
            field.SetSetupOpen(true);
            field.display.Render(field);
            Click("night");
            Click("action");
            Assert.IsNull(field.Hall);
            var view=field.explorer.View;
            var parent=view.transform.parent;
            var pos=view.transform.localPosition;
            var sky=RenderSettings.skybox.shader;
            field.explorer.PlaceAt(field.sampleCanister.transform);
            field.Interact();
            VehicleTests.ReturnToCamp(field);
            yield return null;
            Assert.IsTrue(field.SetupOpen);
            var report=field.Run.Inventory.Items[0];
            var total=field.Camp.Total;
            Enter();
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex,ui.Q("hall").style.display.value);
            Assert.AreEqual(DisplayStyle.None,ui.Q("panel").style.display.value);
            Assert.IsFalse(hall.Interact(),"The arrival point must not immediately send a visitor back.");
            hall.Place(PracticeHall.Desk-Vector3.forward);
            Assert.IsTrue(hall.Interact());
            field.SetSetupOpen(true);
            yield return null;
            Assert.AreSame(hall,field.Hall);
            Assert.AreEqual(ExpeditionPhase.Extracted,field.Run.Phase);
            Assert.AreSame(report,field.Run.Inventory.Items[0]);
            Assert.AreEqual(total,field.Camp.Total);
            Click("action");
            Assert.IsNull(field.Hall);
            Assert.AreEqual(ExpeditionPhase.InField,field.Run.Phase);
            Assert.AreSame(parent,view.transform.parent);
            Assert.AreEqual(pos,view.transform.localPosition);
            Assert.AreSame(sky,RenderSettings.skybox.shader);
        }

        [Test]
        public void RunningMovesTheLobbyCameraAndOpeningSetupRestoresIt()
        {
            Enter();
            var eye=field.explorer.View.transform;
            var rest=eye.localPosition;
            for(int i=0;i<24;i++) hall.Move(Vector3.forward,true,false,.02f);
            Assert.Greater(Vector3.Distance(rest,eye.localPosition),.004f);
            var position=hall.Position;
            field.SetSetupOpen(true);
            Assert.AreEqual(rest,eye.localPosition);
            field.SetSetupOpen(false);
            Assert.AreEqual(position,hall.Position);
            for(int i=0;i<48;i++) hall.Move(Vector3.forward,true,false,.02f);
            Assert.AreEqual(rest,eye.localPosition,"Running against the console should settle the camera.");
        }

        [UnityTest]
        public IEnumerator DeskAndShortcutUseTheSameSetupAndDeployInPlace()
        {
            Enter();
            var settings=InputSystem.settings;
            var routing=settings.editorInputBehaviorInPlayMode;
            var background=settings.backgroundBehavior;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try
            {
                settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
                hall.Place(PracticeHall.Desk-Vector3.forward*1.5f);
                field.SetSetupOpen(false);
                yield return Press(Key.E);
                Assert.IsTrue(field.SetupOpen);
                Assert.AreEqual(DisplayStyle.Flex,ui.Q("panel").style.display.value);
                Click("mage");
                Click("night");
                Assert.IsTrue(field.SetLoadout(100,1,0));
                yield return Press(Key.Enter);
                Assert.IsTrue(field.SetupOpen);
                Assert.AreSame(hall,field.Hall);
                Assert.IsFalse(ui.Q<Button>("action").enabledSelf);
                Assert.IsTrue(field.SetLoadout(1,2,0));
                yield return Press(Key.Tab);
                Assert.IsTrue(field.WalkingLobby);
                hall.Place(new Vector3(8,0,3));
                hall.Interact();
                yield return Press(Key.Tab);
                Assert.IsTrue(field.SetupOpen);
                float elapsed=hall.Seconds;
                yield return null;
                Assert.AreEqual(elapsed,hall.Seconds);
                yield return Press(Key.Enter);
                Assert.IsNull(field.Hall);
                Assert.AreEqual(ExpeditionPhase.InField,field.Run.Phase);
                Assert.AreEqual(ExplorerRole.Mage,field.SelectedRole);
                Assert.AreEqual(ExpeditionTime.Night,field.SelectedTime);
                Assert.AreEqual(1,field.Run.Inventory.HealthTonics.Count);
                Assert.AreEqual(2,field.Run.Inventory.ManaTonics.Count);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode=routing;
                settings.backgroundBehavior=background;
            }

            IEnumerator Press(Key key)
            {
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(key));
                yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return null;
            }
        }

        [Test]
        public void TrialKitUsesSelectedStocksAndCannotSpendDepartureSupplies()
        {
            Enter();
            field.SetSetupOpen(true);
            field.SelectRole(ExplorerRole.Mage);
            field.SelectGear(FieldGear.Nova);
            Assert.IsTrue(field.SetLoadout(2,3,1));
            field.SetSetupOpen(false);
            Assert.AreEqual(FieldGear.Nova,hall.Gear.Gear);
            Assert.AreEqual(field.DepartureMassKg,hall.Pack.MassKg,.0001f);
            Assert.AreEqual(field.DepartureLimitKg,hall.Pack.WeightLimitKg);
            float mass=hall.Pack.MassKg;
            hall.AdvanceEquipment(.2f,false,true,false);
            Assert.AreEqual(7,hall.Gear.Loaded);
            Assert.AreEqual(mass-hall.Gear.RoundMassKg,hall.Pack.MassKg,.0001f);
            Assert.Greater(hall.Gear.ViewLift,0);
            hall.AdvanceEquipment(.2f,false,false,true);
            Assert.IsTrue(hall.Gear.Reloading);
            hall.AdvanceEquipment(2f,false,false,false);
            Assert.AreEqual(0,hall.Gear.Reserve);
            Assert.IsTrue(hall.Drink(false));
            Assert.IsTrue(hall.Drink(true));
            Assert.Less(hall.Pack.HealthTonics.NextRecovery,field.rules.tonicHealth);
            field.SetSetupOpen(true);
            Assert.IsFalse(hall.Gear.Equipped);
            field.SetSetupOpen(false);
            Assert.AreEqual(1,hall.Pack.HealthTonics.Count);
            Assert.AreEqual(2,hall.Pack.ManaTonics.Count);
            Assert.AreEqual(0,hall.Gear.Reserve);
            field.Deploy();
            Assert.AreEqual(8,field.Weapon.Loaded);
            Assert.AreEqual(1,field.Weapon.Reserve);
            Assert.AreEqual(2,field.Run.Inventory.HealthTonics.Count);
            Assert.AreEqual(3,field.Run.Inventory.ManaTonics.Count);
            Assert.AreEqual(field.Run.MaxHealth,field.Run.Health);
            Assert.AreEqual(field.explorer.MaxMana,field.explorer.Mana);
        }

        [UnityTest]
        public IEnumerator LobbyActionsPreserveThePreviousReport()
        {
            field.Deploy();
            field.explorer.PlaceAt(field.sampleCanister.transform);
            field.Interact();
            VehicleTests.ReturnToCamp(field);
            var stock=field.Run.Inventory.Items[0];
            var hp=field.Run.Health;
            var points=field.Camp.Balance;
            yield return null;
            Enter();
            hall.AdvanceEquipment(.2f,false,true,false);
            Assert.IsTrue(hall.Drink(false));
            hall.Restock();
            Assert.AreSame(stock,field.Run.Inventory.Items[0]);
            Assert.AreEqual(100,stock.Integrity);
            Assert.AreEqual(hp,field.Run.Health);
            Assert.AreEqual(points,field.Camp.Balance);
        }

        [UnityTest]
        public IEnumerator LobbyInputUsesOnlyPracticeAmmoAndSupplies()
        {
            Enter();
            var settings=InputSystem.settings;
            var routing=settings.editorInputBehaviorInPlayMode;
            var background=settings.backgroundBehavior;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            var mouse=InputSystem.AddDevice<Mouse>();
            try
            {
                settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
                field.SetSetupOpen(true);
                field.SelectRole(ExplorerRole.Mage);
                field.SetLoadout(2,2,2);
                field.SetSetupOpen(false);
                yield return null; yield return null;
                InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Left).WithButton(MouseButton.Right));
                yield return null; yield return null;
                Assert.Less(hall.Gear.Loaded,20);
                Assert.AreEqual(DisplayStyle.None,ui.Q("hall-dot").style.display.value);
                yield return new WaitForSeconds(.4f);
                Assert.LessOrEqual(hall.Gear.Loaded,18);
                InputSystem.QueueStateEvent(mouse,new MouseState());
                yield return Press(Key.R);
                Assert.IsTrue(hall.Gear.Reloading);
                Assert.AreEqual(DisplayStyle.Flex,ui.Q("hall-dot").style.display.value);
                Assert.AreEqual(DisplayStyle.Flex,ui.Q("hall-reload").style.display.value);
                yield return Press(Key.Digit3);
                yield return Press(Key.Digit2);
                Assert.AreEqual(1,hall.Pack.HealthTonics.Count);
                Assert.AreEqual(1,hall.Pack.ManaTonics.Count);
                yield return Press(Key.Q);
                Assert.AreEqual(DisplayStyle.Flex,ui.Q("spell-overlay").style.display.value);
                Assert.IsFalse(hall.Gear.Equipped);
                yield return Press(Key.Escape);
                Assert.IsTrue(hall.Gear.Equipped);
                yield return Press(Key.G);
                Assert.AreEqual(20,hall.Gear.Loaded);
                Assert.AreEqual(2,hall.Pack.HealthTonics.Count);
                Assert.AreEqual(2,hall.Pack.ManaTonics.Count);
                Assert.IsTrue(field.WalkingLobby);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse); InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode=routing;
                settings.backgroundBehavior=background;
            }
            IEnumerator Press(Key key)
            {
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(key));
                yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return null;
            }
        }

        [Test]
        public void RoleSwitchAndPracticeSpellsStayLocal()
        {
            Enter();
            field.SetSetupOpen(true);
            field.SelectRole(ExplorerRole.Mage);
            field.SetSetupOpen(false);
            float before=hall.Motor.Mana;
            var s=hall.Spells;
            s.Begin(); Assert.IsFalse(hall.Gear.Equipped);
            s.Choose(2); s.Choose(2); s.Choose(0);
            Assert.IsTrue(hall.Gear.Equipped);
            Assert.IsTrue(s.Cast());
            Assert.AreEqual(before-s.Prepared.Value.ManaCost,hall.Motor.Mana);
            Assert.AreEqual(s.Prepared,s.LastCast);
            Assert.IsFalse(s.QuickCast());
            Assert.IsNull(field.Spells.LastCast);
            hall.Restock();
            Assert.IsNull(s.LastCast);
            Assert.AreEqual(before,hall.Motor.Mana);
            field.SetSetupOpen(true);
            field.SelectRole(ExplorerRole.Fighter);
            field.SelectGear(FieldGear.Wisp);
            field.SetSetupOpen(false);
            Assert.AreEqual(FieldGear.Wisp,hall.Gear.Gear);
            Assert.Zero(hall.Motor.MaxMana);
            s.Begin(); Assert.IsFalse(s.Open);
            Assert.IsFalse(hall.Drink(true));
        }

        [Test]
        public void GalleryCountsOnlyLitDiscsAndKeepsSessionBest()
        {
            Enter();
            hall.Place(new Vector3(-8,0,3));
            hall.Interact();
            Assert.AreEqual(PracticeHall.Drill.Gallery,hall.Stage);
            Physics.SyncTransforms();
            var eye=field.explorer.View.transform.position;
            int first=hall.Target;
            field.explorer.View.transform.rotation=Quaternion.LookRotation(PracticeHall.Origin+PracticeHall.Boards[first]-eye);
            hall.AdvanceEquipment(.3f,false,true,false);
            Assert.AreNotEqual(first,hall.Target);
            hall.AdvanceEquipment(.3f,false,true,false);
            Assert.AreEqual(1,hall.Hits);
            Assert.AreEqual(2,hall.Attempts);
            hall.Advance(30);
            Assert.AreEqual(PracticeHall.Drill.RangeResult,hall.Stage);
            StringAssert.Contains("50%",hall.Status);
            hall.AdvanceEquipment(.3f,false,true,false);
            Assert.AreEqual(2,hall.Attempts);
            field.SetSetupOpen(true);
            Enter();
            StringAssert.Contains("Best range   1",hall.RecordsText);
            Assert.AreEqual(0,field.Camp.Total);
        }

        void WalkTo(float x,float z)
        {
            for(int i=0;i<420;i++)
            {
                var delta=new Vector3(x,0,z)-hall.Position;
                delta.y=0;
                if(delta.magnitude<.13f) return;
                hall.Move(delta,false,false,1f/60);
                hall.Advance(1f/60);
            }
            Assert.Fail("Blocked at "+hall.Position+" walking to "+x+", "+z);
        }

        [Test]
        public void WalkTheSafeRouteSurveyAndExtractWithoutChangingCamp()
        {
            var plan=field.PlannedLoadout;
            Enter();
            WalkTo(8,2.8f);
            hall.Interact();
            Assert.AreEqual(PracticeHall.Drill.Survey,hall.Stage);
            WalkTo(15.5f,3);
            WalkTo(15.5f,11.2f);
            WalkTo(13,11.2f);
            WalkTo(13,15);
            hall.Interact();
            Assert.AreEqual(PracticeHall.Drill.Return,hall.Stage);
            WalkTo(4,15);
            WalkTo(4,17);
            hall.Interact();
            Assert.AreEqual(PracticeHall.Drill.RecoveryResult,hall.Stage);
            Assert.AreEqual(100,hall.Integrity);
            field.SetSetupOpen(true);
            Assert.AreEqual(0,field.Camp.Total);
            Assert.AreEqual(0,field.Run.Inventory.Items.Count);
            Assert.AreEqual(plan,field.PlannedLoadout);
            Assert.AreEqual(ExpeditionPhase.Briefing,field.Run.Phase);
        }

        [Test]
        public void ExposureAndResetOnlyChangeTheDrill()
        {
            Enter();
            hall.Place(new Vector3(8,0,3));
            hall.Interact();
            hall.Place(PracticeHall.Shuttle);
            hall.Interact();
            Assert.AreEqual(PracticeHall.Drill.Survey,hall.Stage);
            hall.Place(new Vector3(8,0,9));
            hall.Advance(.1f);
            Assert.AreEqual(80,hall.Integrity);
            hall.Advance(6);
            Assert.AreEqual(0,hall.Integrity);
            hall.Reset();
            Assert.AreEqual(PracticeHall.Drill.Idle,hall.Stage);
            Assert.AreEqual(0,hall.Seconds);
        }
    }
}
