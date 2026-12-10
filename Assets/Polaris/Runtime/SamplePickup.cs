using UnityEngine;

namespace Polaris
{
    // Harvesting, dropping and collecting all transfer the same sample for this deployment.
    public sealed class SamplePickup
    {
        readonly GameObject canister;
        readonly Vector3 origin;
        readonly string id;
        readonly string label;
        readonly float massKg;
        readonly int baseValue;
        readonly float halfHeight;
        readonly FieldCreature source;
        bool awaitingHarvest;

        public FieldSample Sample { get; private set; }
        public bool CanHarvest => awaitingHarvest && source.State == CreatureState.Down;
        public bool Available => CanHarvest || canister.activeSelf;
        internal byte State => awaitingHarvest ? (byte)2 : canister.activeSelf ? (byte)1 : (byte)0;
        internal void Mirror(byte state, Vector3 position)
        {
            awaitingHarvest = state == 2;
            if (state == 1) canister.transform.position = position;
            if (canister.activeSelf != (state == 1)) canister.SetActive(state == 1);
        }
        public Vector3 Position => CanHarvest ? source.transform.position : canister.transform.position;

        public SamplePickup(GameObject canister, string id, string label, float massKg, int baseValue,
            FieldCreature source = null)
        {
            this.canister = canister;
            this.id = id;
            this.label = label;
            this.massKg = massKg;
            this.baseValue = baseValue;
            this.source = source;
            origin = canister.transform.position;
            halfHeight = canister.GetComponent<Renderer>().bounds.extents.y;
            canister.GetComponent<Collider>().isTrigger = true;
        }

        public void Reset()
        {
            Sample = new FieldSample(id, label, massKg, baseValue);
            canister.transform.position = origin;
            awaitingHarvest = source != null;
            canister.SetActive(!awaitingHarvest);
        }

        public void Stow()
        {
            awaitingHarvest = false;
            canister.SetActive(false);
        }

        public void Place(Vector3 ground)
        {
            canister.transform.position = ground + Vector3.up * halfHeight;
            canister.SetActive(true);
        }
    }
}
