using UnityEngine;

namespace Polaris
{
    [CreateAssetMenu(menuName = "Polaris/Field trial rules")]
    public sealed class FieldRules : ScriptableObject
    {
        // Tuning for the training map. The design brief leaves these values open.
        [Min(1)] public int startingHealth = 100;
        [Min(1)] public int sampleBaseValue = 120;
        [Min(1)] public int hazardDamage = 20;
        [Min(0)] public float integrityLossPerDamage = 1f;
        [Min(0.1f)] public float hazardInterval = 1.2f;
        [Min(0.1f)] public float interactionRange = 2.6f;
    }
}
