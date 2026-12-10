using UnityEngine;
using UnityEngine.AI;

namespace Polaris
{
    public enum CreatureState { Idle, Chase, Windup, Return, Down, Frozen }

    [RequireComponent(typeof(NavMeshAgent))]
    public sealed partial class FieldCreature : MonoBehaviour
    {
        [SerializeField, Min(1)] int maxHealth = 60;
        [SerializeField, Min(1f)] float sightRange = 10f;
        [SerializeField, Min(0.1f)] float memorySeconds = 2f;
        [SerializeField, Min(0.1f)] float attackReach = 1.7f;
        [SerializeField, Min(0.05f)] float windupSeconds = 0.42f;
        [SerializeField, Min(0.1f)] float attackInterval = 1.25f;
        [SerializeField, Min(1)] int attackDamage = 15;
        [SerializeField] Transform body;
        [SerializeField] Transform[] legs;

        NavMeshAgent agent;
        Collider[] hitboxes;
        FieldTrial trial;
        Vector3 home, bodyRest, lastSeen;
        const float StrikeDuration = 0.18f;
        float memory, windup, cooldown, nextPath, stride, hitFeedback, fall, strikeLeft;

        public CreatureState State { get; private set; }
        public int Health { get; private set; }
        public int MaxHealth => maxHealth;
        public bool ShowingHit => hitFeedback > 0f;
        public float FrozenSeconds { get; private set; }
        SpellRing frost;
        FieldTrial quarry;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            hitboxes = GetComponentsInChildren<Collider>();
            bodyRest = body.localPosition;
        }

        public void ResetEncounter(FieldTrial field, Vector3 spawn)
        {
            trial = field;
            if (!NavMesh.SamplePosition(spawn, out var ground, 2f, agent.areaMask))
                throw new System.InvalidOperationException("The creature spawn is outside the field navigation mesh.");
            home = ground.position;
            agent.enabled = false;
            transform.SetPositionAndRotation(home, Quaternion.Euler(0f, -125f, 0f));
            agent.enabled = true;
            agent.Warp(home);
            agent.ResetPath();
            agent.isStopped = true;
            foreach (var hitbox in hitboxes) hitbox.enabled = true;
            Health = maxHealth;
            quarry = null;
            ForgetNoise();
            ClearFrost();
            State = CreatureState.Idle;
            memory = windup = cooldown = nextPath = stride = hitFeedback = fall = strikeLeft = 0f;
            Pose(0f);
        }

        public void Suspend()
        {
            if (agent && agent.isActiveAndEnabled && agent.isOnNavMesh) agent.isStopped = true;
        }

        internal bool Heal(int amount)
        {
            if (State == CreatureState.Down || Health >= maxHealth || amount <= 0) return false;
            Health = Mathf.Min(maxHealth, Health + amount);
            hitFeedback = 1.15f;
            return true;
        }

        internal bool Freeze(float seconds)
        {
            if (State == CreatureState.Down || seconds <= FrozenSeconds) return false;
            Suspend();
            agent.ResetPath();
            memory = windup = strikeLeft = nextPath = 0f;
            State = CreatureState.Frozen;
            ForgetNoise();
            FrozenSeconds = seconds;
            frost ??= new SpellRing(trial, transform);
            frost.Show(transform.position + Vector3.up * 0.45f, 0.72f, SpellEffect.Frost);
            return true;
        }

        void ClearFrost()
        {
            FrozenSeconds = 0f;
            frost?.Hide();
        }

        public void TakeHit(int damage)
        {
            if (damage <= 0 || State == CreatureState.Down || !trial || !trial.Simulating) return;
            Health = Mathf.Max(0, Health - damage);
            hitFeedback = 1.15f;
            if (Health > 0) return;
            State = CreatureState.Down;
            ForgetNoise();
            ClearFrost();
            agent.ResetPath();
            agent.enabled = false;
            foreach (var hitbox in hitboxes) hitbox.enabled = false;
        }

        void Update()
        {
            if (!trial || !trial.isActiveAndEnabled || !trial.Simulating) return;
            float dt = Time.deltaTime;
            hitFeedback = Mathf.Max(0, hitFeedback - dt);
            strikeLeft = Mathf.Max(0, strikeLeft - dt);
            if (State == CreatureState.Frozen)
            {
                FrozenSeconds -= dt;
                if (FrozenSeconds > 0f) return;
                ClearFrost();
                State = CreatureState.Return;
            }
            if (State != CreatureState.Down)
            {
                if (blind) TrackNoise(dt);
                else TrackPlayer(dt);
            }
            Pose(dt);
        }

        void TrackPlayer(float dt)
        {
            cooldown = Mathf.Max(0f, cooldown - dt);
            nextPath -= dt;
            float range = State == CreatureState.Chase || State == CreatureState.Windup ? sightRange * 1.3f : sightRange;
            float territory = trial.rules.territoryRadius * trial.rules.territoryRadius;
            float closest = range * range;
            FieldTrial seen = null;
            foreach (var candidate in trial.Team)
            {
                if (!candidate || !candidate.OnFoot || (State == CreatureState.Windup && quarry != candidate)) continue;
                Vector3 p = candidate.explorer.transform.position;
                float distance = (p - transform.position).sqrMagnitude;
                if (distance > closest || (p - home).sqrMagnitude > territory || !CanSeePlayer(candidate)) continue;
                closest = distance;
                seen = candidate;
            }
            bool visible = seen != null;
            Vector3 offset = Vector3.zero;
            if (visible)
            {
                quarry = seen;
                lastSeen = seen.explorer.transform.position;
                offset = lastSeen - transform.position;
                memory = memorySeconds;
            }
            else memory = quarry && quarry.OnFoot && (quarry.explorer.transform.position-home).sqrMagnitude <= territory
                ? memory - dt : 0f;

            bool inReach = visible && offset.sqrMagnitude <= attackReach * attackReach;
            if (State == CreatureState.Windup)
            {
                windup -= dt;
                if (inReach && windup > 0) return;
                if (inReach)
                {
                    strikeLeft = StrikeDuration;
                    seen.ApplyExplorerDamage(attackDamage, "Creature strike! Move out of reach.", causesBleeding: true);
                }
                cooldown = attackInterval;
                State = CreatureState.Chase;
                if (!trial.Simulating) return;
            }

            if (inReach)
            {
                agent.isStopped = true;
                Face(offset);
                if (cooldown <= 0f)
                {
                    State = CreatureState.Windup;
                    windup = windupSeconds;
                }
                return;
            }

            if (visible || (State == CreatureState.Chase && memory > 0f))
            {
                Travel(CreatureState.Chase, lastSeen);
                return;
            }

            ReturnHome();
        }

        void ReturnHome()
        {
            if (State == CreatureState.Idle) return;
            if ((home - transform.position).sqrMagnitude > 0.45f * 0.45f)
            {
                Travel(CreatureState.Return, home);
                return;
            }
            agent.ResetPath();
            agent.isStopped = true;
            State = CreatureState.Idle;
        }

        bool CanSeePlayer(FieldTrial candidate)
        {
            // Cast from inside the player controller to the creature's center.
            var from = candidate.explorer.View.transform.position;
            if (!Physics.Linecast(from, transform.position + Vector3.up * 0.7f, out var hit,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
            return hit.transform == transform || hit.transform.IsChildOf(transform);
        }

        void Travel(CreatureState state, Vector3 goal)
        {
            agent.isStopped = false;
            if (state != State || nextPath <= 0f)
            {
                if (NavMesh.SamplePosition(goal, out var point, 2.5f, agent.areaMask))
                    agent.SetDestination(point.position);
                nextPath = 0.15f;
            }
            State = state;
        }

        void Face(Vector3 direction)
        {
            direction.y = 0;
            if (direction.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(direction);
        }

        void Pose(float dt)
        {
            if (State == CreatureState.Down)
            {
                fall = Mathf.MoveTowards(fall, 1f, dt * 2.6f);
                float t = Mathf.SmoothStep(0f, 1f, fall);
                body.localPosition = bodyRest + Vector3.down * (0.22f * t);
                body.localRotation = Quaternion.Euler(-9f * t, 0f, 82f * t);
                return;
            }
            float movement = Mathf.Clamp01(agent.velocity.magnitude / agent.speed);
            stride += dt * movement * 13f;
            float swing = movement * Mathf.Sin(stride);
            for (int i = 0; i < legs.Length; i++)
                legs[i].localRotation = Quaternion.Euler(21f * swing * (i % 2 == 0 ? 1f : -1f), 0f, 0f);
            float crouch = State == CreatureState.Windup ? 1f - Mathf.Clamp01(windup / windupSeconds) : 0f;
            float flinch = Mathf.Clamp01((hitFeedback - 0.97f) / 0.18f);
            float lunge = Mathf.Sin(Mathf.PI * strikeLeft / StrikeDuration);
            body.localPosition = bodyRest + Vector3.forward * (0.22f * lunge)
                + Vector3.up * (0.038f * Mathf.Abs(swing) - 0.14f * crouch);
            body.localRotation = Quaternion.Euler(9f * lunge - 15f * crouch - 5f * flinch, 0f, 3f * swing);
        }
    }
}
