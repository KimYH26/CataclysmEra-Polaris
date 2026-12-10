using System.Collections;
using System.Linq;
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
    public class SpellTests : IsolatedCampTests
    {
        FieldTrial field;
        MageSpells spells;
        FieldCreature creature;
        VisualElement ui;
        float oldStep;

        [UnitySetUp]
        public IEnumerator Load()
        {
            oldStep = Time.captureDeltaTime;
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            yield return null;
            field = Object.FindAnyObjectByType<FieldTrial>();
            field.SelectRole(ExplorerRole.Mage);
            field.Deploy();
            spells = field.Spells;
            creature = field.Creature;
            ui = field.display.GetComponent<UIDocument>().rootVisualElement;
        }

        [TearDown]
        public void RestoreTime() => Time.captureDeltaTime = oldStep;

        void Prepare(SpellEffect effect, SpellTarget target, SpellArea area)
        {
            spells.Begin();
            Assert.AreEqual(SpellStep.Effect, spells.Step);
            spells.Choose((int)effect);
            Assert.AreEqual(SpellStep.Target, spells.Step);
            spells.Choose((int)target);
            Assert.AreEqual(SpellStep.Area, spells.Step);
            spells.Choose((int)area);
            Assert.IsFalse(spells.Open);
            Assert.AreEqual(new Spell(effect, target, area), spells.Prepared.Value);
        }

        void Stand(Vector3 point)
        {
            var marker = new GameObject("Spell test marker").transform;
            marker.position = point;
            field.explorer.PlaceAt(marker);
            Object.Destroy(marker.gameObject);
            Physics.SyncTransforms();
        }

        [Test]
        public void BackCancelAndLockedBranchesKeepThePreparedSpell()
        {
            Prepare(SpellEffect.Mend, SpellTarget.Self, SpellArea.Single);
            var saved = spells.Prepared;
            spells.Begin();
            spells.Choose(0);
            spells.Choose(1);
            Assert.IsFalse(spells.Enabled(0));
            spells.Cycle(-1);
            Assert.AreEqual(2, spells.Highlight);
            spells.Choose(0);
            Assert.AreEqual(SpellStep.Area, spells.Step);
            spells.Back();
            spells.Choose(2);
            Assert.IsFalse(spells.Enabled(0));
            spells.Back();
            spells.Back();
            Assert.AreEqual(SpellStep.Effect, spells.Step);
            field.SetInventoryOpen(true);
            Assert.IsFalse(field.InventoryOpen);
            field.SetPaused(true);
            Assert.IsFalse(spells.Open);
            Assert.AreEqual(saved, spells.Prepared);
            Assert.IsFalse(spells.Cast());
            field.SetPaused(false);
            field.SetInventoryOpen(true);
            spells.Begin();
            Assert.IsFalse(spells.Open);
            field.SetInventoryOpen(false);
            field.explorer.PlaceAt(field.transports[0].entry);
            field.Interact();
            Assert.IsTrue(field.Aboard);
            spells.Begin();
            Assert.IsFalse(spells.Open);
            Assert.IsFalse(spells.Cast());
        }

        [Test]
        public void DeathClearsMagicAndFighterCannotOpenWheel()
        {
            Prepare(SpellEffect.Mend, SpellTarget.Self, SpellArea.Single);
            spells.Begin();
            field.ApplyExplorerDamage(999, "Test");
            Assert.IsFalse(spells.Open);
            field.SelectRole(ExplorerRole.Fighter);
            field.Deploy();
            spells.Begin();
            field.display.Render(field);
            Assert.IsFalse(spells.Open);
            Assert.IsNull(spells.Prepared);
            Assert.IsFalse(spells.Cast());
            Assert.Zero(field.explorer.Mana);
            Assert.AreEqual(DisplayStyle.None, ui.Q("mana-panel").style.display.value);
            Assert.AreEqual(DisplayStyle.None, ui.Q("quick-slot").style.display.value);
            Assert.IsFalse(spells.QuickCast());
            Assert.AreEqual(DisplayStyle.None, ui.Q("spell-status").style.display.value);
        }

        [Test]
        public void SingleRequiresSightAndRecompositionKeepsCooldown()
        {
            Stand(creature.transform.position + Vector3.back * 3);
            Prepare(SpellEffect.Ember, SpellTarget.Creature, SpellArea.Single);
            var view = field.explorer.View.transform;
            view.forward = Vector3.up;
            Assert.IsFalse(spells.Cast());
            Assert.AreEqual(100, field.explorer.Mana);
            Assert.Zero(spells.Cooldown);
            view.LookAt(creature.transform.position + Vector3.up * 0.85f);
            Assert.IsTrue(spells.Cast(), spells.Message);
            Assert.AreEqual(creature.MaxHealth - 40, creature.Health);
            Prepare(SpellEffect.Frost, SpellTarget.Creature, SpellArea.Single);
            Assert.AreEqual(2f, spells.Cooldown);
            Assert.IsFalse(spells.Cast());
            Assert.Zero(creature.FrozenSeconds);
        }

        [Test]
        public void GroundRadiusHitsEachLivingCreatureOnceAndLeavesDistantOneAlone()
        {
            var others = Object.FindObjectsByType<FieldCreature>(FindObjectsSortMode.None).Where(c => c != creature).ToArray();
            var p = creature.transform.position;
            Assert.IsTrue(others[0].GetComponent<NavMeshAgent>().Warp(p + Vector3.right * 2));
            Stand(p + Vector3.back * 5);
            field.explorer.View.transform.LookAt(p + Vector3.back * 1.6f);
            Physics.SyncTransforms();
            Prepare(SpellEffect.Ember, SpellTarget.Ground, SpellArea.Near);
            Assert.IsTrue(spells.Cast(), spells.Message);
            Assert.AreEqual(creature.MaxHealth - 30, creature.Health);
            Assert.AreEqual(others[0].MaxHealth - 30, others[0].Health);
            Assert.AreEqual(others[1].MaxHealth, others[1].Health);
            Assert.AreEqual(74, field.explorer.Mana, "Charge the ground spell once for the entire group.");
            Assert.AreEqual(4f, spells.Cooldown);
        }

        [Test]
        public void AreaHealingClampsHealthAndNeverRevives()
        {
            var other = Object.FindObjectsByType<FieldCreature>(FindObjectsSortMode.None).First(c => c != creature);
            Assert.IsTrue(other.GetComponent<NavMeshAgent>().Warp(creature.transform.position + Vector3.right * 2));
            other.TakeHit(999);
            Stand(creature.transform.position + Vector3.back * 3);
            Prepare(SpellEffect.Mend, SpellTarget.Self, SpellArea.Wide);
            Assert.IsFalse(spells.Cast());
            Assert.Zero(spells.Cooldown);
            float full = field.Run.Health;
            field.ApplyExplorerDamage(5, "Test");
            creature.TakeHit(25);
            Assert.IsTrue(spells.Cast());
            Assert.AreEqual(full, field.Run.Health);
            Assert.AreEqual(creature.MaxHealth - 5, creature.Health);
            Assert.AreEqual(CreatureState.Down, other.State);
            Assert.Zero(other.Health);
        }

        [UnityTest]
        public IEnumerator FrostInterruptsAttackPausesAndThaws()
        {
            Time.captureDeltaTime = 0.1f;
            Stand(creature.transform.position + Vector3.back * 1.25f);
            for (int i = 0; i < 12 && creature.State != CreatureState.Windup; i++) yield return null;
            Assert.AreEqual(CreatureState.Windup, creature.State);
            float health = field.Run.Health;
            Prepare(SpellEffect.Frost, SpellTarget.Self, SpellArea.Near);
            Assert.IsTrue(spells.Cast());
            field.SetPaused(true);
            yield return null;
            Assert.AreEqual(4f, creature.FrozenSeconds);
            Assert.AreEqual(4f, spells.Cooldown);
            field.SetPaused(false);
            for (int i = 0; i < 35; i++) yield return null;
            Assert.AreEqual(CreatureState.Frozen, creature.State);
            Assert.AreEqual(health, field.Run.Health);
            for (int i = 0; i < 15; i++) yield return null;
            Assert.Zero(creature.FrozenSeconds);
            Assert.Zero(spells.Cooldown);
            Assert.Less(field.Run.Health, health);
        }

        [Test]
        public void AllRecipesUseEffectTargetAndAreaCosts()
        {
            int count = 0;
            foreach (SpellEffect effect in System.Enum.GetValues(typeof(SpellEffect)))
            foreach (SpellTarget target in System.Enum.GetValues(typeof(SpellTarget)))
            foreach (SpellArea area in System.Enum.GetValues(typeof(SpellArea)))
            {
                var spell = new Spell(effect, target, area);
                if (!spell.Available) continue;
                Assert.That(spell.ManaCost, Is.InRange(1, field.explorer.MaxMana));
                count++;
            }
            Assert.AreEqual(22, count);
            Assert.AreEqual(14, new Spell(SpellEffect.Ember, SpellTarget.Creature, SpellArea.Single).ManaCost);
            Assert.AreEqual(18, new Spell(SpellEffect.Frost, SpellTarget.Creature, SpellArea.Single).ManaCost);
            Assert.AreEqual(28, new Spell(SpellEffect.Frost, SpellTarget.Creature, SpellArea.Near).ManaCost);
            Assert.AreEqual(30, new Spell(SpellEffect.Frost, SpellTarget.Ground, SpellArea.Near).ManaCost);
            Assert.AreEqual(50, new Spell(SpellEffect.Mend, SpellTarget.Ground, SpellArea.Wide).ManaCost);
        }

        [UnityTest]
        public IEnumerator ExactManaWorksAndShortageBlocksEffectsUntilRested()
        {
            var original = field.rules;
            var rules = Object.Instantiate(original);
            try
            {
                rules.mageMaxMana = 20;
                field.rules = rules;
                field.ApplyExplorerDamage(999, "Redeploy");
                field.Deploy();
                Time.captureDeltaTime = 0.1f;
                var player = field.explorer;
                Assert.AreEqual(20, player.Mana);
                Prepare(SpellEffect.Mend, SpellTarget.Self, SpellArea.Single);
                Assert.IsFalse(spells.Cast());
                Assert.AreEqual(20, player.Mana);
                field.ApplyExplorerDamage(60, "Test");
                Assert.IsTrue(spells.Cast());
                Assert.Zero(player.Mana);
                float health = field.Run.Health;
                for (int i = 0; i < 23; i++) yield return null;
                Assert.Zero(spells.Cooldown);
                Assert.Less(player.Mana, 20);
                float before = player.Mana;
                Assert.IsFalse(spells.Cast());
                Assert.IsFalse(spells.QuickCast());
                Assert.AreEqual(health, field.Run.Health);
                Assert.AreEqual(before, player.Mana);
                Assert.Zero(spells.Cooldown);
                field.display.Render(field);
                StringAssert.Contains("more mana", ui.Q<Label>("spell-status").text);
                StringAssert.Contains("more mana", ui.Q<Label>("quick-state").text);
                spells.Begin();
                spells.Choose(2);
                spells.Choose(2);
                field.display.Render(field);
                StringAssert.Contains("Need", ui.Q<Label>("spell-mana").text);
                for (int i = 0; i < 40; i++) yield return null;
                Assert.AreEqual(20, player.Mana);
                StringAssert.Contains("0 after cast", ui.Q<Label>("spell-mana").text);
                spells.Cancel();
                Assert.IsTrue(spells.Cast());
                Assert.Zero(player.Mana);
                Assert.Greater(field.Run.Health, health);
            }
            finally
            {
                field.rules = original;
                Object.Destroy(rules);
            }
        }

        [Test]
        public void WalkingAndJumpingStopRecoveryAndDeploymentRefillsMana()
        {
            var player = field.explorer;
            Assert.AreEqual(100, player.Mana);
            Prepare(SpellEffect.Mend, SpellTarget.Self, SpellArea.Single);
            field.ApplyExplorerDamage(10, "Test");
            Assert.IsTrue(spells.Cast());
            Assert.AreEqual(80, player.Mana);
            for (int i = 0; i < 50; i++)
                player.Move(i % 2 == 0 ? Vector2.right : Vector2.left, Vector2.zero, false, 0.02f);
            Assert.AreEqual(80, player.Mana);
            player.Move(Vector2.zero, Vector2.zero, false, 0.02f, true);
            for (int i = 0; i < 5; i++) player.Move(Vector2.zero, Vector2.zero, false, 0.02f);
            Assert.AreEqual(80, player.Mana);
            for (int i = 0; i < 50; i++) player.Move(Vector2.zero, Vector2.zero, false, 0.02f);
            float landed = player.Mana;
            for (int i = 0; i < 50; i++) player.Move(Vector2.zero, Vector2.zero, false, 0.02f);
            Assert.AreEqual(landed + 4, player.Mana, 0.001f);
            field.ApplyExplorerDamage(999, "Redeploy");
            field.Deploy();
            Assert.AreEqual(100, player.Mana);
        }

        [UnityTest]
        public IEnumerator PackAndSeatAllowRecoveryButPauseStopsIt()
        {
            Time.captureDeltaTime = 0.1f;
            var player = field.explorer;
            Prepare(SpellEffect.Mend, SpellTarget.Self, SpellArea.Single);
            field.ApplyExplorerDamage(10, "Test");
            Assert.IsTrue(spells.Cast());
            field.SetPaused(true);
            yield return null;
            yield return null;
            Assert.AreEqual(80, player.Mana);
            field.SetPaused(false);
            field.SetInventoryOpen(true);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.Greater(player.Mana, 80);
            StringAssert.Contains("Mana", ui.Q<Label>("pack-mana").text);
            field.SetInventoryOpen(false);
            player.PlaceAt(field.transports[0].entry);
            field.Interact();
            Assert.IsTrue(field.Aboard);
            float before = player.Mana;
            yield return null;
            yield return null;
            Assert.Greater(player.Mana, before);
            StringAssert.Contains("Mana", ui.Q<Label>("seat-mana").text);
        }

        [UnityTest]
        public IEnumerator PointerSectorsComposeInOrder()
        {
            spells.Begin();
            field.display.Render(field);
            yield return null;
            yield return null;
            var dial = ui.Q("spell-dial");
            Assert.AreEqual(DisplayStyle.Flex, ui.Q("spell-overlay").style.display.value);
            Click(0.78f, 0.67f);
            Assert.AreEqual(SpellStep.Target, spells.Step);
            Click(0.5f, 0.16f);
            Assert.AreEqual(SpellStep.Area, spells.Step);
            Click(0.22f, 0.67f);
            Assert.AreEqual(new Spell(SpellEffect.Frost, SpellTarget.Creature, SpellArea.Wide), spells.Prepared.Value);

            void Click(float x, float y)
            {
                var position = dial.LocalToWorld(new Vector2(x, y) * dial.contentRect.width);
                using var e = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = position });
                e.target = dial;
                dial.SendEvent(e);
                field.display.Render(field);
            }
        }

        [UnityTest]
        public IEnumerator QuickSlotChangesOnlyOnSuccessAndUsesCurrentAim()
        {
            Time.captureDeltaTime = 0.1f;
            Prepare(SpellEffect.Mend, SpellTarget.Self, SpellArea.Single);
            Assert.IsNull(spells.LastCast);
            Assert.IsFalse(spells.QuickCast());
            field.ApplyExplorerDamage(60, "Test");
            Assert.IsTrue(spells.Cast());
            var mend = spells.Prepared;
            Assert.AreEqual(mend, spells.LastCast);
            Assert.IsFalse(spells.QuickCast(), "Both keys share the cooldown.");
            field.display.Render(field);
            StringAssert.Contains("Ready in", ui.Q<Label>("quick-state").text);
            Prepare(SpellEffect.Ember, SpellTarget.Creature, SpellArea.Single);
            for (int i = 0; i < 23; i++) yield return null;
            var view = field.explorer.View.transform;
            view.forward = Vector3.up;
            Assert.IsFalse(spells.Cast());
            Assert.AreEqual(mend, spells.LastCast);
            Stand(creature.transform.position + Vector3.back * 5);
            view.LookAt(creature.transform.position + Vector3.up * 0.85f);
            Assert.IsTrue(spells.Cast(), spells.Message);
            Assert.AreEqual(spells.Prepared, spells.LastCast);
            Assert.AreNotEqual(mend, spells.LastCast);
            Stand(field.insertion.position);
            for (int i = 0; i < 23; i++) yield return null;
            view.forward = Vector3.up;
            float mana = field.explorer.Mana;
            Assert.IsFalse(spells.QuickCast(), "A quick cast must aim again.");
            Assert.AreEqual(mana, field.explorer.Mana);
            Assert.Zero(spells.Cooldown);
            field.ApplyExplorerDamage(999, "Redeploy");
            field.Deploy();
            Assert.IsNull(spells.LastCast);
            Assert.IsFalse(spells.QuickCast());
        }

        [UnityTest]
        public IEnumerator QuickSlotRespectsMenusAndBoardingWithoutForgettingTheSpell()
        {
            Time.captureDeltaTime = 0.1f;
            Prepare(SpellEffect.Mend, SpellTarget.Self, SpellArea.Single);
            field.ApplyExplorerDamage(60, "Test");
            Assert.IsTrue(spells.Cast());
            for (int i = 0; i < 23; i++) yield return null;
            float health = field.Run.Health;
            spells.Begin();
            Assert.IsFalse(spells.QuickCast());
            spells.Cancel();
            field.SetPaused(true);
            Assert.IsFalse(spells.QuickCast());
            field.SetPaused(false);
            field.SetInventoryOpen(true);
            Assert.IsFalse(spells.QuickCast());
            field.display.Render(field);
            Assert.AreEqual(DisplayStyle.None, ui.Q("quick-slot").style.display.value);
            field.SetInventoryOpen(false);
            field.explorer.PlaceAt(field.transports[0].entry);
            field.Interact();
            Assert.IsTrue(field.Aboard);
            Assert.IsFalse(spells.QuickCast());
            field.LeaveTransport();
            Assert.AreEqual(health, field.Run.Health);
            float before = field.explorer.Mana;
            Assert.IsTrue(spells.QuickCast());
            Assert.AreEqual(before - 20, field.explorer.Mana, 0.001f);
            Assert.Greater(field.Run.Health, health);
            Assert.AreEqual(2f, spells.Cooldown);
        }

        [UnityTest]
        public IEnumerator KeyboardComposesCastsCancelsAndRepeatsLastSpell()
        {
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var background = settings.backgroundBehavior;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                Time.captureDeltaTime = 0.1f;
                float full = field.Run.Health;
                field.ApplyExplorerDamage(12, "Test");
                yield return Press(Key.Q);
                yield return Press(Key.Digit3);
                yield return Press(Key.Digit3);
                yield return Press(Key.Enter);
                Assert.IsFalse(spells.Open);
                yield return Press(Key.F);
                Assert.AreEqual(full, field.Run.Health);
                yield return Press(Key.Q);
                yield return Press(Key.Escape);
                Assert.IsFalse(spells.Open);
                Assert.IsFalse(field.Paused);
                StringAssert.Contains("Mend / Self / Single", ui.Q<Label>("spell-status").text);
                field.ApplyExplorerDamage(12, "Test");
                for (int i = 0; i < 23; i++) yield return null;
                yield return Press(Key.Q);
                yield return Press(Key.Digit1);
                Assert.AreEqual(SpellStep.Target, spells.Step);
                yield return Press(Key.Digit1);
                yield return Press(Key.Digit1);
                Assert.AreEqual(full - 12, field.Run.Health);
                Assert.AreEqual(SpellEffect.Ember, spells.Prepared.Value.Effect);
                Assert.AreEqual(DisplayStyle.Flex, ui.Q("quick-slot").style.display.value);
                StringAssert.Contains("Mend / Self / Single", ui.Q<Label>("quick-spell").text);
                yield return Press(Key.Digit1);
                Assert.AreEqual(full, field.Run.Health);
                Assert.AreEqual(SpellEffect.Ember, spells.Prepared.Value.Effect);
                Assert.AreEqual(SpellEffect.Mend, spells.LastCast.Value.Effect);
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
