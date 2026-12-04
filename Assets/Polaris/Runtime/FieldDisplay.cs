using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Polaris
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class FieldDisplay : MonoBehaviour
    {
        public FieldTrial trial;
        VisualElement panel, hud, pack, weaponHud;
        Label reticle, ammoCount, weaponState, creatureHit;
        ScrollView packItems;
        Label packLoad, packBreakdown, carryWeight;
        VisualElement groundAmmo;
        Label reserveTotal, groundTotal;
        SliderInt dropCount, takeCount;
        Button dropAmmo, takeAmmo;
        Button closePack;
        int packRevision = -1;
        Label kicker, heading, description, campResearch, report, objective, vitals, notice;
        Button action;
        VisualElement campPack;
        Label campPackStatus;
        Button upgradePack;
        int offeredPackLevel;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            panel = root.Q("panel");
            hud = root.Q("hud");
            reticle = root.Q<Label>("reticle");
            creatureHit = root.Q<Label>("creature-hit");
            weaponHud = root.Q("weapon-hud");
            ammoCount = root.Q<Label>("ammo-count");
            weaponState = root.Q<Label>("weapon-state");
            pack = root.Q("pack");
            packItems = root.Q<ScrollView>("pack-items");
            packLoad = root.Q<Label>("pack-load");
            packBreakdown = root.Q<Label>("pack-breakdown");
            groundAmmo = root.Q("ground-ammo");
            reserveTotal = root.Q<Label>("reserve-total");
            groundTotal = root.Q<Label>("ground-total");
            dropCount = root.Q<SliderInt>("drop-count");
            takeCount = root.Q<SliderInt>("take-count");
            dropAmmo = root.Q<Button>("drop-ammo");
            takeAmmo = root.Q<Button>("take-ammo");
            dropAmmo.clicked += DropAmmo;
            takeAmmo.clicked += TakeAmmo;
            carryWeight = root.Q<Label>("carry-weight");
            closePack = root.Q<Button>("close-pack");
            closePack.clicked += ClosePack;
            packRevision = -1;
            kicker = root.Q<Label>("kicker");
            heading = root.Q<Label>("heading");
            description = root.Q<Label>("description");
            campResearch = root.Q<Label>("camp-research");
            campPack = root.Q("camp-pack");
            campPackStatus = root.Q<Label>("camp-pack-status");
            upgradePack = root.Q<Button>("upgrade-pack");
            upgradePack.clicked += UpgradePack;
            report = root.Q<Label>("report");
            objective = root.Q<Label>("objective");
            vitals = root.Q<Label>("vitals");
            notice = root.Q<Label>("notice");
            action = root.Q<Button>("action");
            action.clicked += Act;
        }

        void OnDisable()
        {
            if (action != null) action.clicked -= Act;
            if (closePack != null) closePack.clicked -= ClosePack;
            if (dropAmmo != null) dropAmmo.clicked -= DropAmmo;
            if (takeAmmo != null) takeAmmo.clicked -= TakeAmmo;
            if (upgradePack != null) upgradePack.clicked -= UpgradePack;
        }

        void ClosePack() => trial.SetInventoryOpen(false);
        void DropAmmo()
        {
            if (trial.DropReserve(dropCount.value)) Render(trial);
        }

        void TakeAmmo()
        {
            if (trial.PickUpReserve(takeCount.value)) Render(trial);
        }

        public void UpgradePack() => trial.TryUpgradePack(offeredPackLevel);

        static void RenderTransfer(SliderInt slider, Button button, int limit, float unitMass, string action, string unavailable)
        {
            int count = limit > 0 ? Mathf.Clamp(slider.value, 1, limit) : 0;
            slider.lowValue = limit > 1 ? 1 : 0;
            slider.highValue = Mathf.Max(1, limit);
            if (slider.value != count) slider.SetValueWithoutNotify(count);
            slider.SetEnabled(limit > 1);
            button.SetEnabled(limit > 0);
            button.text = limit > 0 ? $"{action} {count}   •   {count * unitMass:0.0##} kg" : unavailable;
        }

        void RenderPack(FieldInventory inventory, FieldCarbine weapon)
        {
            // Ammo can change between visits without changing any sample rows.
            RenderWeight(packLoad, inventory, $"{inventory.Items.Count} / {inventory.Capacity} slots   •   ");
            packBreakdown.text = $"Carbine   {weapon.CarbineMassKg:0.0##} kg     •     Samples   {inventory.SampleMassKg:0.0##} kg\n" +
                $"Ammo   {weapon.Loaded} loaded + {weapon.Reserve} reserve   •   {weapon.AmmoMassKg:0.0##} kg";
            reserveTotal.text = $"Reserve   {weapon.Reserve}";
            RenderTransfer(dropCount, dropAmmo, weapon.Reserve, weapon.RoundMassKg, "Drop", "No reserve");
            var box = trial.NearbyAmmo();
            groundAmmo.style.display = box == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (box != null)
            {
                groundTotal.text = $"Ground   {box.Count}";
                RenderTransfer(takeCount, takeAmmo, trial.CollectibleRounds(box), weapon.RoundMassKg, "Take", "Too heavy");
            }
            if (packRevision == inventory.Revision) return;
            packRevision = inventory.Revision;
            packItems.Clear();
            if (inventory.Items.Count == 0) packItems.Add(new Label("No samples in your pack."));
            foreach (var item in inventory.Items)
            {
                var row = new VisualElement();
                row.AddToClassList("pack-row");
                var info = new VisualElement();
                info.AddToClassList("pack-item-info");
                var name = new Label(item.Name);
                name.AddToClassList("pack-item-name");
                var details = new Label($"{item.MassKg:0.0} kg   •   Integrity {item.Integrity:0}%   •   Value {item.Value}");
                details.AddToClassList("pack-details");
                info.Add(name);
                info.Add(details);
                row.Add(info);
                var drop = new Button(() => trial.Drop(item)) { text = "Drop" };
                drop.AddToClassList("drop-item");
                row.Add(drop);
                packItems.Add(row);
            }
        }

        static void RenderWeight(Label label, FieldInventory inventory, string prefix)
        {
            float fraction = inventory.LoadFraction;
            bool heavy = fraction >= FieldInventory.HeavyFraction;
            string state = heavy ? "   •   Heavy (no sprint)" : fraction > FieldInventory.UnburdenedFraction ? "   •   Loaded" : "";
            label.text = $"{prefix}{inventory.MassKg:0.0##} / {inventory.WeightLimitKg:0.0##} kg{state}";
            label.EnableInClassList("heavy", heavy);
        }

        void Act()
        {
            if (trial.Paused) trial.SetPaused(false);
            else trial.Deploy();
        }

        public void Render(FieldTrial field)
        {
            var run = field.Run;
            bool active = run.Phase == ExpeditionPhase.InField;
            bool fieldView = active && !field.Paused;
            panel.style.display = fieldView ? DisplayStyle.None : DisplayStyle.Flex;
            hud.style.display = fieldView ? DisplayStyle.Flex : DisplayStyle.None;
            pack.style.display = fieldView && field.InventoryOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (fieldView)
            {
                var inventory = run.Inventory;
                var items = inventory.Items;
                objective.text = run.CarriesSample ? "Return to the green beacon" : "Recover a field sample";
                var load = $"HEALTH   {run.Health}     /     PACK   {items.Count}/{inventory.Capacity}";
                vitals.text = items.Count == 1 ? $"{load}     /     INTEGRITY   {items[0].Integrity:0}%" : load;
                RenderWeight(carryWeight, inventory, "Load   ");
                reticle.style.display = field.InventoryOpen ? DisplayStyle.None : DisplayStyle.Flex;
                weaponHud.style.display = field.InventoryOpen ? DisplayStyle.None : DisplayStyle.Flex;
                if (!field.InventoryOpen) RenderWeapon(field.Weapon);
                var creature = field.Creature;
                bool showHit = !field.InventoryOpen && creature && creature.ShowingHit;
                creatureHit.style.display = showHit ? DisplayStyle.Flex : DisplayStyle.None;
                if (showHit) creatureHit.text = creature.Health == 0 ? "Creature down" : $"Creature   {creature.Health} / {creature.MaxHealth} HP";
                string message = "";
                if (field.InventoryOpen) RenderPack(inventory, field.Weapon);
                else
                {
                    var (pickup, ammo, rounds) = field.InteractionTarget();
                    if (rounds > 0)
                    {
                        string amount = rounds == ammo.Count ? $"{rounds}" : $"{rounds} of {ammo.Count}";
                        message = $"[E]  Take {amount} reserve ammo   •   {rounds * field.Weapon.RoundMassKg:0.0##} kg    [Tab]  Choose amount";
                    }
                    else if (field.CanCollect(pickup))
                    {
                        string actionText = pickup.CanHarvest ? "[E]  Harvest creature tissue" : $"[E]  Collect {pickup.Sample.Name}";
                        message = $"{actionText}   •   {pickup.Sample.MassKg:0.0} kg";
                    }
                    else if (field.Near(field.returnBeacon))
                    {
                        message = run.CarriesSample ? "[E]  Extract with samples" : "[E]  Extract empty-handed";
                        if (run.CarriesSample && field.Camp.SaveFailed) message = "Could not save research. [E] Retry extraction";
                    }
                    else if (ammo != null)
                        message = $"Too heavy   •   {ammo.Count} reserve ammo on ground    [Tab]  Manage pack";
                    else if (pickup != null)
                        message = inventory.IsFull ? "Pack full    [Tab]  Manage samples" :
                            $"Too heavy   •   {pickup.Sample.MassKg:0.0##} kg needed, {Mathf.Max(0, inventory.WeightLimitKg - inventory.MassKg):0.0##} kg free    [Tab]  Manage pack";
                }
                if (field.DamageNotice.Length > 0) message = field.DamageNotice;
                notice.text = message;
                notice.style.display = message.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                return;
            }

            campResearch.style.display = active ? DisplayStyle.None : DisplayStyle.Flex;
            campPack.style.display = campResearch.style.display;
            if (!active) RenderCamp(field);
            if (active)
            {
                SetPanel("FIELD OPERATIONS", "Expedition paused", "Your expedition will resume in place.", "", "Resume   [Esc]");
            }
            else if (run.Phase == ExpeditionPhase.Briefing)
            {
                SetPanel("CAMP POLARIS    /    FIELD BRIEFING", "Recovery trial",
                    "Collect a blue sample case or harvest a downed creature. Bring samples to the green extraction gate. Amber ground damages you and the samples you carry.",
                    "WASD  move   •   Shift  run   •   Space  jump   •   E  interact   •   Tab  pack\nRight mouse  aim   •   Left mouse  fire   •   R  reload", "Deploy   [Enter]");
            }
            else if (run.Phase == ExpeditionPhase.Lost)
            {
                SetPanel("CAMP POLARIS    /    FIELD REPORT", "Contact lost",
                    "The expedition ended before reaching the extraction gate.", "Samples recovered   0     /     Research value   0", "New trial   [Enter]");
            }
            else
            {
                var items = run.Inventory.Items;
                SetPanel("CAMP POLARIS    /    FIELD REPORT", run.CarriesSample ? "Specimens recovered" : "Returned empty-handed",
                    run.CarriesSample ? $"Research value   {run.ResearchValue} of {items.Sum(item => item.BaseValue)}\n" +
                        string.Join("\n", items.Select(item => $"{item.Name}   {item.Integrity:0}%"))
                        : "No sample was handed over. Research value   0",
                    $"Explorer returned     /     Health   {run.Health}", "New trial   [Enter]");
            }
        }

        void RenderCamp(FieldTrial field)
        {
            var camp = field.Camp;
            offeredPackLevel = camp.PackLevel;
            var cost = field.rules.PackUpgradeCost(offeredPackLevel);
            campResearch.text = "Camp research total   " + (camp.Total?.ToString("N0") ?? "Unavailable");
            string availability = camp.Balance?.ToString("N0") ?? "Unavailable";
            string capacity = $"{field.NextPackCapacity} slots" + (cost.HasValue ? "" : " (max)");
            var inventory = field.Run.Inventory;
            campPackStatus.text = $"Available research   {availability}    •    Next pack   {capacity}, {inventory.LimitForSlots(field.NextPackCapacity):0.0} kg";
            if (camp.SaveFailed) campPackStatus.text += "\nCamp save unavailable. Check storage and retry.";
            upgradePack.style.display = cost.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            if (cost.HasValue)
            {
                int slots = field.NextPackCapacity + 1;
                upgradePack.text = $"[U]  Expand pack to {slots} slots, {inventory.LimitForSlots(slots):0.0} kg   •   {cost.Value:N0} RP";
                upgradePack.SetEnabled(camp.Balance >= cost.Value);
            }
        }

        void RenderWeapon(FieldCarbine weapon)
        {
            ammoCount.text = $"{weapon.Loaded}  /  {weapon.Reserve}";
            if (weapon.Reloading) weaponState.text = $"Reloading   {weapon.ReloadRemaining:0.0} s";
            else if (weapon.Loaded == 0) weaponState.text = weapon.Reserve > 0 ? "Empty   [R] Reload" : "Out of ammunition";
            else weaponState.text = "Loaded / reserve";
            reticle.text = weapon.ShowingImpact ? "×" : weapon.Aiming ? "·" : "+";
        }

        void SetPanel(string category, string title, string body, string details, string button)
        {
            kicker.text = category;
            heading.text = title;
            description.text = body;
            report.text = details;
            action.text = button;
        }
    }
}
