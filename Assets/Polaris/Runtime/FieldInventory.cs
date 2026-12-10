using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Polaris
{
    public sealed class FieldSample
    {
        public string Id { get; }
        public string Name { get; }
        public float MassKg { get; }
        public int BaseValue { get; }
        public float Integrity { get; private set; } = 100f;
        public int Value => (int)Math.Round(BaseValue * Integrity / 100.0, MidpointRounding.AwayFromZero);

        public FieldSample(string id, string name, float massKg, int baseValue)
        {
            if (massKg < 0f || float.IsNaN(massKg) || float.IsInfinity(massKg))
                throw new ArgumentOutOfRangeException(nameof(massKg));
            Id = id;
            Name = name;
            MassKg = massKg;
            BaseValue = baseValue;
        }

        internal void Damage(float loss) => Integrity = Math.Max(0f, Integrity - loss);
        internal void SyncIntegrity(float value) => Integrity = value;
    }

    public sealed class FieldInventory
    {
        public const float DefaultKgPerSlot = 1.5f;
        public const float UnburdenedFraction = 0.5f;
        public const float HeavyFraction = 0.9f;
        internal const float WeightToleranceKg = 0.00001f;
        readonly float kgPerSlot;
        readonly int startingSlots;
        internal float BaseLimitKg { get; set; }
        internal Func<float> EquipmentMass { private get; set; }
        readonly List<FieldSample> items = new List<FieldSample>();
        public ReadOnlyCollection<FieldSample> Items { get; }
        public TonicStack ManaTonics { get; } = new TonicStack();
        public TonicStack HealthTonics { get; } = new TonicStack();
        public int Capacity { get; private set; }
        public int Revision { get; private set; }
        public bool IsFull => items.Count >= Capacity;
        public float WeightLimitKg => LimitForSlots(Capacity);
        public float MassKg => SampleMassKg + ManaTonics.MassKg + HealthTonics.MassKg + (EquipmentMass?.Invoke() ?? 0f);
        public float LoadFraction => MassKg / WeightLimitKg;

        public FieldInventory(int capacity, float kgPerSlot = DefaultKgPerSlot)
        {
            if (!(kgPerSlot > 0f) || float.IsInfinity(kgPerSlot))
                throw new ArgumentOutOfRangeException(nameof(kgPerSlot));
            this.kgPerSlot = kgPerSlot;
            startingSlots = Math.Max(1, capacity);
            Capacity = startingSlots;
            BaseLimitKg = startingSlots * kgPerSlot;
            Items = items.AsReadOnly();
        }

        public float LimitForSlots(int slots) => LimitForSlots(slots, BaseLimitKg);

        internal float LimitForSlots(int slots, float baseLimitKg) =>
            baseLimitKg + (Math.Max(1, slots) - startingSlots) * kgPerSlot;

        public bool FitsWeight(FieldSample sample) =>
            sample != null && MassKg + sample.MassKg <= WeightLimitKg + WeightToleranceKg;

        internal int FittingCount(int available, float unitMassKg)
        {
            float room = WeightLimitKg - MassKg + WeightToleranceKg;
            if (room < 0f) return 0;
            if (unitMassKg == 0f) return available;
            return (int)Math.Min(available, Math.Floor(room / unitMassKg));
        }

        internal bool TryAdd(FieldSample sample)
        {
            if (IsFull || !FitsWeight(sample) || items.Exists(item => item.Id == sample.Id)) return false;
            items.Add(sample);
            Revision++;
            return true;
        }

        internal bool Remove(FieldSample sample)
        {
            if (!items.Remove(sample)) return false;
            Revision++;
            return true;
        }

        internal void Mirror(FieldSample sample, bool carried, float integrity)
        {
            bool present = items.Contains(sample);
            if (present != carried)
            {
                if (carried) items.Add(sample);
                else items.Remove(sample);
                Revision++;
            }
            if (present && sample.Integrity != integrity) Revision++;
            sample.SyncIntegrity(integrity);
        }

        internal void ClearTonics()
        {
            ManaTonics.Clear();
            HealthTonics.Clear();
        }

        internal void Clear()
        {
            ClearTonics();
            items.Clear();
            Revision++;
        }

        internal void PrepareForDeployment(int capacity)
        {
            Capacity = Math.Max(1, capacity);
            Clear();
        }

        internal void Damage(float loss)
        {
            foreach (var item in items) item.Damage(loss);
            if (items.Count > 0) Revision++;
        }

        public float SampleMassKg
        {
            get
            {
                float mass = 0;
                foreach (var item in items) mass += item.MassKg;
                return mass;
            }
        }
    }
}
