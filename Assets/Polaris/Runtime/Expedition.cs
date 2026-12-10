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
        public int MaxHealth => startingHealth;
        public float Health { get; private set; }
        public float BleedingSeconds { get; private set; }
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
            BleedingSeconds = 0f;
            Inventory.PrepareForDeployment(packCapacity ?? Inventory.Capacity);
            ResearchValue = 0;
            Phase = ExpeditionPhase.InField;
            return true;
        }

        public bool Collect(FieldSample sample) =>
            Phase == ExpeditionPhase.InField && Inventory.TryAdd(sample);

        public bool Drop(FieldSample sample) =>
            Phase == ExpeditionPhase.InField && Inventory.Remove(sample);

        public bool Heal(float amount)
        {
            if (Phase != ExpeditionPhase.InField || !(amount > 0) || Health >= startingHealth) return false;
            Health += Math.Min(amount, startingHealth - Health);
            BleedingSeconds = 0f;
            return true;
        }

        // A short wound indicator. The original hit already accounts for health and sample damage.
        public void AdvanceBleeding(float seconds)
        {
            if (seconds > 0f) BleedingSeconds = Math.Max(0f, BleedingSeconds - seconds);
        }

        public bool ApplyDamage(int amount, bool causesBleeding = false)
        {
            if (Phase != ExpeditionPhase.InField || amount <= 0) return false;
            Health = Math.Max(0, Health - amount);
            Inventory.Damage(amount * lossPerDamage);
            if (causesBleeding) BleedingSeconds = 8f;
            if (Health == 0)
            {
                BleedingSeconds = 0f;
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
            BleedingSeconds = 0f;
            Inventory.ClearTonics();
            Phase = ExpeditionPhase.Extracted;
            return true;
        }

        internal void MirrorHealth(float health, float bleeding, bool lost)
        {
            Health = health;
            BleedingSeconds = bleeding;
            if (!lost || Phase != ExpeditionPhase.InField) return;
            Phase = ExpeditionPhase.Lost;
            Inventory.Clear();
        }
    }
}
