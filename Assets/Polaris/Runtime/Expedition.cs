using System;

namespace Polaris
{
    public enum ExpeditionPhase { Briefing, InField, Extracted, Lost }

    // One expedition owns the sample. Only accepted actions mutate its state.
    public sealed class Expedition
    {
        readonly int startingHealth;
        readonly int baseValue;
        readonly float lossPerDamage;

        public ExpeditionPhase Phase { get; private set; }
        public int Health { get; private set; }
        public bool CarriesSample { get; private set; }
        public float Integrity { get; private set; }
        public int ResearchValue { get; private set; }

        public Expedition(int startingHealth, int baseValue, float lossPerDamage)
        {
            this.startingHealth = startingHealth;
            this.baseValue = baseValue;
            this.lossPerDamage = lossPerDamage;
        }

        public bool Deploy()
        {
            if (Phase == ExpeditionPhase.InField) return false;
            Health = startingHealth;
            CarriesSample = false;
            Integrity = 0;
            ResearchValue = 0;
            Phase = ExpeditionPhase.InField;
            return true;
        }

        public bool Collect()
        {
            if (Phase != ExpeditionPhase.InField || CarriesSample) return false;
            CarriesSample = true;
            Integrity = 100;
            return true;
        }

        public bool ApplyDamage(int amount)
        {
            if (Phase != ExpeditionPhase.InField || amount <= 0) return false;
            Health = Math.Max(0, Health - amount);
            if (CarriesSample) Integrity = Math.Max(0f, Integrity - amount * lossPerDamage);
            if (Health == 0)
            {
                Phase = ExpeditionPhase.Lost;
                CarriesSample = false;
                Integrity = 0;
            }
            return true;
        }

        public bool Extract()
        {
            if (Phase != ExpeditionPhase.InField) return false;
            ResearchValue = CarriesSample
                ? (int)Math.Round(baseValue * Integrity / 100.0, MidpointRounding.AwayFromZero)
                : 0;
            Phase = ExpeditionPhase.Extracted;
            return true;
        }
    }
}
