using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Polaris
{
    internal sealed class CampLoadoutDisplay
    {
        readonly VisualElement root, panel, loadout, quantities, fill;
        readonly Label fixedLoad, weight, room, movement, saveStatus;
        readonly Button reset, action, retry;
        readonly Quantity health, mana, reserve;
        readonly VisualElement choices;
        readonly Button[] gearButtons = new Button[3];
        FieldTrial field;
        int editingFrame = -1;

        public bool Editing => editingFrame == Time.frameCount ||
            (root.focusController?.focusedElement is VisualElement focus && quantities.Contains(focus));

        public CampLoadoutDisplay(VisualElement root)
        {
            this.root = root;
            panel = root.Q("panel");
            loadout = root.Q("loadout");
            quantities = root.Q("loadout-quantities");
            fill = root.Q("departure-fill");
            fixedLoad = root.Q<Label>("fixed-load");
            choices = root.Q("gear-choice");
            foreach (var gear in new[] { FieldGear.Carbine, FieldGear.Wisp, FieldGear.Nova })
            {
                var button = new Button(() =>
                {
                    if (field != null && field.SelectGear(gear)) Render(field, false);
                }) { name = "gear-" + gear.ToString().ToLowerInvariant(), focusable = false };
                button.Add(new ItemIcon(ItemIcon.For(gear)));
                button.Add(new Label(gear.ToString()) { pickingMode = PickingMode.Ignore });
                choices.Add(button);
                gearButtons[(int)gear] = button;
            }
            weight = root.Q<Label>("departure-weight");
            room = root.Q<Label>("departure-room");
            movement = root.Q<Label>("departure-movement");
            action = root.Q<Button>("action");
            reset = root.Q<Button>("reset-loadout");
            saveStatus = root.Q<Label>("loadout-save-status");
            retry = root.Q<Button>("retry-loadout");
            health = new Quantity(quantities, "health", "Health tonics", Changed);
            mana = new Quantity(quantities, "mana", "Mana tonics", Changed);
            reserve = new Quantity(quantities, "reserve", "Reserve ammo", Changed);
            reset.clicked += Restore;
            retry.clicked += Retry;
            quantities.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
        }

        public void Detach()
        {
            reset.clicked -= Restore;
            retry.clicked -= Retry;
            quantities.UnregisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            quantities.Clear();
            choices.Clear();
        }

        void OnKeyDown(KeyDownEvent e)
        {
            // Committing a count must not also trigger the camp's Enter shortcut.
            editingFrame = Time.frameCount;
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                root.focusController?.focusedElement?.Blur();
        }

        void Changed()
        {
            if (field == null) return;
            field.SetLoadout(health.Value, field.SelectedRole == ExplorerRole.Mage ? mana.Value : 0, reserve.Value);
            Render(field, false);
        }

        void Restore()
        {
            field.ResetLoadout();
            Render(field, false);
        }

        void Retry()
        {
            field.RetryCampSettings();
            Render(field, false);
        }

        public void Render(FieldTrial trial, bool paused)
        {
            field = trial;
            panel.EnableInClassList("compact", root.layout.width < 1000f);
            panel.EnableInClassList("paused", paused);
            loadout.style.display = paused ? DisplayStyle.None : DisplayStyle.Flex;
            action.SetEnabled(paused || trial.LoadoutFits);
            if (paused) return;

            var plan = trial.PlannedLoadout;
            bool mage = trial.SelectedRole == ExplorerRole.Mage;
            var state = trial.LoadoutState;
            bool failed = state == CampSaveState.ReadFailed || state == CampSaveState.WriteFailed ||
                trial.RoleState == CampSaveState.ReadFailed || trial.RoleState == CampSaveState.WriteFailed ||
                trial.TimeState == CampSaveState.ReadFailed || trial.TimeState == CampSaveState.WriteFailed;
            string supplies = state switch
            {
                CampSaveState.ReadFailed => "Could not load supplies. Using defaults.",
                CampSaveState.WriteFailed => "Supply changes are not saved. Retry before quitting.",
                CampSaveState.Saved => $"Saved for {trial.SelectedRole}",
                _ => "Role, time and supplies save automatically."
            };
            saveStatus.text = trial.RoleState switch
            {
                CampSaveState.ReadFailed => "Could not load the last role. Retry or select a role.",
                CampSaveState.WriteFailed => "Role selection is not saved. Retry before quitting.",
                _ => trial.TimeState switch
                {
                    CampSaveState.ReadFailed => "Could not load the time of day. Retry or select a time.",
                    CampSaveState.WriteFailed => "Time of day is not saved. Retry before quitting.",
                    _ => supplies
                }
            };
            saveStatus.EnableInClassList("warning", failed);
            retry.style.display = failed ? DisplayStyle.Flex : DisplayStyle.None;
            health.Render(plan.HealthTonics, trial.rules.tonicMassKg, true);
            mana.Render(plan.ManaTonics, trial.rules.tonicMassKg, mage);
            reserve.Render(plan.Reserve, trial.Weapon.RoundMassKg, true);
            for (int i = 0; i < gearButtons.Length; i++)
            {
                var gear = (FieldGear)i;
                gearButtons[i].EnableInClassList("selected", gear == plan.Gear);
                if (string.IsNullOrEmpty(gearButtons[i].tooltip))
                    gearButtons[i].tooltip = $"{FieldKit.Caption(gear)}   •   {trial.Weapon.GearMass(gear):0.0##} kg   •   Power {trial.Weapon.Power(gear)}";
            }
            string mode = plan.Gear == FieldGear.Carbine ? "Auto" : "Semi-auto";
            fixedLoad.text = $"{FieldKit.Caption(plan.Gear)}   •   {mode}, {trial.Weapon.MagazineSize(plan.Gear)} rounds   •   Power {trial.Weapon.Power(plan.Gear)}   •   {trial.Weapon.IssueMass(plan.Gear):0.0##} kg loaded";

            float mass = trial.DepartureMassKg;
            float limit = trial.DepartureLimitKg;
            float fraction = mass / limit;
            bool over = !trial.LoadoutFits;
            bool heavy = fraction >= FieldInventory.HeavyFraction;
            weight.text = $"Departure load   {mass:0.0##} / {limit:0.0##} kg";
            fill.style.width = Length.Percent(100f * Mathf.Clamp01(fraction));
            fill.EnableInClassList("heavy", heavy);
            fill.EnableInClassList("over", over);
            room.EnableInClassList("over", over);
            room.text = over ? $"Over limit by {mass - limit:0.0##} kg. Reduce supplies to deploy." :
                $"{Mathf.Max(0f, limit - mass):0.0##} kg available for pickups";
            movement.text = over ? "" : heavy ? "Heavy load   •   Sprint unavailable" :
                fraction > FieldInventory.UnburdenedFraction ? "Loaded   •   Slower movement and lower jumps" :
                "Light load   •   Full movement speed";
        }

        sealed class Quantity
        {
            readonly VisualElement row;
            readonly IntegerField input;
            readonly Button minus, plus;
            readonly Label mass;
            public int Value => Mathf.Max(0, input.value);

            public Quantity(VisualElement parent, string id, string title, Action changed)
            {
                row = new VisualElement { name = "supply-" + id };
                row.AddToClassList("supply-row");
                var label = new Label(title);
                label.AddToClassList("supply-name");
                input = new IntegerField { name = id + "-quantity", isDelayed = false };
                minus = new Button(() => input.value = Mathf.Max(0, Value - 1))
                    { name = id + "-minus", text = "−", focusable = false };
                plus = new Button(() => { if (Value < int.MaxValue) input.value = Value + 1; })
                    { name = id + "-plus", text = "+", focusable = false };
                mass = new Label { name = id + "-mass" };
                mass.AddToClassList("supply-mass");
                row.Add(new ItemIcon(id == "health" ? ItemMark.Health : id == "mana" ? ItemMark.Mana : ItemMark.Supply));
                row.Add(label);
                row.Add(minus);
                row.Add(input);
                row.Add(plus);
                row.Add(mass);
                parent.Add(row);
                input.RegisterValueChangedCallback(_ => changed());
            }

            public void Render(int count, float unitKg, bool visible)
            {
                row.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (input.value != count) input.SetValueWithoutNotify(count);
                minus.SetEnabled(count > 0);
                plus.SetEnabled(count < int.MaxValue);
                mass.text = $"{count * unitKg:0.0##} kg";
                input.tooltip = $"Enter a whole number. Each weighs {unitKg:0.0##} kg.";
            }
        }
    }
}
