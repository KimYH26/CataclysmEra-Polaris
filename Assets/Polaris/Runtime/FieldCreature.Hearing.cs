using UnityEngine;
using UnityEngine.AI;

namespace Polaris
{
    public sealed partial class FieldCreature
    {
        [Header("Listener")]
        [SerializeField] bool blind;
        [SerializeField, Min(0)] float stepRange = 14f;
        [SerializeField, Min(0)] float shotRange = 38f;
        [SerializeField, Min(0.1f)] float slamRadius = 1.9f;
        [SerializeField] AudioSource voice;
        [SerializeField] AudioClip warningCall, slam;

        Vector3? pendingNoise;
        Vector3 target;
        bool pursuing;
        float pursuitLeft;
        NavMeshPath noisePath;
        SpellRing warning;

        void ForgetNoise()
        {
            pendingNoise = null;
            pursuing = false;
            warning?.Hide();
            if (voice) voice.Stop();
        }

        internal void Hear(Vector3 origin, bool loud)
        {
            if (!blind || State == CreatureState.Down || State == CreatureState.Frozen ||
                !trial.Simulating) return;
            float range = loud ? shotRange : stepRange;
            if ((origin - transform.position).sqrMagnitude <= range * range)
                pendingNoise = origin;
        }

        void TrackNoise(float dt)
        {
            cooldown = Mathf.Max(0f, cooldown - dt);
            // Commit to the marked ground. Later sounds wait until this swing has finished.
            if (State == CreatureState.Windup)
            {
                windup -= dt;
                if (windup > 0f) return;
                warning.Hide();
                voice.PlayOneShot(slam,GameOptions.EffectsGain);
                strikeLeft = StrikeDuration;
                cooldown = attackInterval;
                State = CreatureState.Return;
                foreach (var member in trial.Team)
                {
                    if (!member || !member.OnFoot) continue;
                    Vector3 offset = member.explorer.transform.position - target;
                    if (Mathf.Abs(offset.y) <= 1.6f && offset.x * offset.x + offset.z * offset.z <= slamRadius * slamRadius)
                        member.ApplyExplorerDamage(attackDamage, "Listener slam!", causesBleeding: true);
                }
                return;
            }
            if (strikeLeft > 0f) return;

            if (pendingNoise.HasValue)
            {
                Investigate(pendingNoise.Value);
                pendingNoise = null;
            }
            if (!pursuing)
            {
                ReturnHome();
                return;
            }

            pursuitLeft -= dt;
            Vector3 delta = target - transform.position;
            if (delta.sqrMagnitude <= attackReach * attackReach)
            {
                agent.isStopped = true;
                Face(delta);
                if (cooldown > 0f) return;
                pursuing = false;
                agent.ResetPath();
                State = CreatureState.Windup;
                windup = windupSeconds;
                warning ??= new SpellRing(trial, transform, "Listener strike");
                warning.Show(target + Vector3.up * 0.12f, slamRadius, new Color(1f, 0.16f, 0.06f), true);
                voice.PlayOneShot(warningCall,GameOptions.EffectsGain);
            }
            else if (pursuitLeft <= 0f || !agent.hasPath)
            {
                pursuing = false;
                ReturnHome();
            }
            else agent.isStopped = false;
        }

        void Investigate(Vector3 origin)
        {
            // Keep the sound's horizontal coordinates even when the nearest walkable ground is offset.
            if (!NavMesh.SamplePosition(origin, out var ground, 2.5f, agent.areaMask)) return;
            noisePath ??= new NavMeshPath();
            if (!agent.CalculatePath(ground.position, noisePath) || noisePath.status != NavMeshPathStatus.PathComplete)
                return;
            if (!agent.SetPath(noisePath)) return;
            target = new Vector3(origin.x, ground.position.y, origin.z);
            pursuing = true;
            pursuitLeft = 18f;
            nextPath = 0f;
            State = CreatureState.Chase;
        }
    }
}
