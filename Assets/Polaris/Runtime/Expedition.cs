using System;

namespace Polaris
{
    public enum ExpeditionPhase { Briefing, InField, Extracted, Lost }

    // Only accepted expedition actions mutate the pack and its samples.
    public sealed class Expedition
    {
        readonly int startingHealth;
        readonly float lossPerDamage;
        readonly Func<int, bool> creditResearch;

        public ExpeditionPhase Phase { get; private set; }
        public int Health { get; private set; }
        public FieldInventory Inventory { get; }
        public bool CarriesSample => Inventory.Items.Count > 0;
        public int ResearchValue { get; private set; }

        public Expedition(int startingHealth, int packCapacity, float lossPerDamage, Func<int, bool> creditResearch = null,
            float kgPerSlot = FieldInventory.DefaultKgPerSlot)
        {
            this.startingHealth = startingHealth;
            Inventory = new FieldInventory(packCapacity, kgPerSlot);
            this.lossPerDamage = lossPerDamage;
            this.creditResearch = creditResearch;
        }

        public bool Deploy(int? packCapacity = null)
        {
            if (Phase == ExpeditionPhase.InField) return false;
            Health = startingHealth;
            Inventory.PrepareForDeployment(packCapacity ?? Inventory.Capacity);
            ResearchValue = 0;
            Phase = ExpeditionPhase.InField;
            return true;
        }

        public bool Collect(FieldSample sample) =>
            Phase == ExpeditionPhase.InField && Inventory.TryAdd(sample);

        public bool Drop(FieldSample sample) =>
            Phase == ExpeditionPhase.InField && Inventory.Remove(sample);

        public bool ApplyDamage(int amount)
        {
            if (Phase != ExpeditionPhase.InField || amount <= 0) return false;
            Health = Math.Max(0, Health - amount);
            Inventory.Damage(amount * lossPerDamage);
            if (Health == 0)
            {
                Phase = ExpeditionPhase.Lost;
                Inventory.Clear();
            }
            return true;
        }

        public bool Extract()
        {
            if (Phase != ExpeditionPhase.InField) return false;
            int earned = 0;
            foreach (var item in Inventory.Items) earned += item.Value;
            if (earned > 0 && creditResearch != null && !creditResearch(earned)) return false;
            ResearchValue = earned;
            Phase = ExpeditionPhase.Extracted;
            return true;
        }
    }
}
