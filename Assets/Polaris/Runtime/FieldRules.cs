using UnityEngine;
using UnityEngine.AI;

namespace Polaris
{
    [System.Serializable]
    public class SampleSite
    {
        public string id;
        public string label;
        [Min(0.01f)] public float massKg;
        [Min(1)] public int baseValue;
        public Vector3 position;
    }

    [CreateAssetMenu(menuName = "Polaris/Field trial rules")]
    public sealed class FieldRules : ScriptableObject
    {
        // Tuning for the training map. The design brief leaves these values open.
        [Min(1)] public int startingHealth = 100;
        public FieldCarbine issuedCarbine;
        public FieldCreature testCreature;
        public NavMeshData fieldNavigation;
        public Vector3 creatureSpawn = new Vector3(6.2f, 0f, 5.2f);
        [Min(1)] public int sampleBaseValue = 120;
        [Min(0.01f)] public float stationSampleMassKg = 0.8f;
        [Min(0.01f)] public float creatureSampleMassKg = 0.6f;
        [Min(1)] public int creatureSampleBaseValue = 180;
        [Min(1)] public int packSlots = 2;
        [Min(0f)] public float baseCarryLimitKg = 2f;
        [Min(0.01f)] public float kgPerPackSlot = FieldInventory.DefaultKgPerSlot;
        [Min(1)] public int[] packUpgradeCosts = { 120, 240 };

        public SampleSite[] additionalSamples = new SampleSite[0];
        [Min(1)] public int hazardDamage = 20;
        [Min(0)] public float integrityLossPerDamage = 1f;
        [Min(0.1f)] public float hazardInterval = 1.2f;
        [Min(0.1f)] public float interactionRange = 2.6f;

        public int? PackUpgradeCost(int level)
        {
            if (level < 0 || packUpgradeCosts == null || level >= packUpgradeCosts.Length) return null;
            return Mathf.Max(1, packUpgradeCosts[level]);
        }
    }
}
