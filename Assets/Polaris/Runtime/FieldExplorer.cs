using UnityEngine;
using UnityEngine.InputSystem;

namespace Polaris
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class FieldExplorer : MonoBehaviour
    {
        [SerializeField] Camera view;
        [SerializeField, Min(1)] float walkSpeed = 4.4f;
        [SerializeField, Min(0.01f)] float lookSensitivity = 0.12f;
        [SerializeField, Min(0.1f)] float jumpHeight = 1.15f;
        [Header("Fatigue")]
        [SerializeField, Min(0f)] float fatiguePerMetre = 0.2f;
        [SerializeField, Min(0f)] float extraFatigueAtCapacity = 1.2f;
        [SerializeField, Min(1f)] float sprintFatigueMultiplier = 1.5f;
        [SerializeField, Min(0.1f)] float recoveryPerSecond = 8f;
        public const float SlowdownStarts = 70f;
        public const float SprintRecovery = 60f;
        const float Gravity = 20f;

        CharacterController body;
        float pitch;
        float verticalSpeed;
        float untilStep;
        SprintCameraMotion cameraMotion;
        internal float CameraMotionStrength { get; set; } = 1f;
        float viewLift;
        internal void ApplyViewLift(float lift)
        {
            if (viewLift == lift) return;
            viewLift = lift;
            view.transform.localRotation = Quaternion.Euler(Mathf.Clamp(pitch - viewLift,-87,82),0,0);
        }

        internal void ResetCameraMotion()
        {
            cameraMotion.Reset();
            if (view) ApplyViewLift(0);
        }

        internal void BindPractice(Camera camera, FieldInventory inventory, float strength)
        {
            body = GetComponent<CharacterController>();
            view = camera;
            Pack = inventory;
            CameraMotionStrength = strength;
        }

        internal void ResetMovement()
        {
            ResetCameraMotion();
            pitch = verticalSpeed = untilStep = 0;
            Sprinting = false;
            view.transform.localRotation = Quaternion.identity;
        }
        internal event System.Action SprintStep;
        public Camera View => view;
        internal bool Grounded => body && body.isGrounded;
        internal bool Sprinting { get; private set; }
        internal void SyncMana(float value) => mana = value;

        internal void SetFalling(bool value,bool remote)
        {
            ResetCameraMotion();
            if (!body) body=GetComponent<CharacterController>();
            body.enabled=!value && !remote;
            verticalSpeed=untilStep=0;
            Sprinting=false;
        }

        internal void ConfigureRemote(Vector3 eye)
        {
            body = GetComponent<CharacterController>();
            body.enabled = false;
            view = new GameObject("Remote view").AddComponent<Camera>();
            view.enabled = false;
            view.transform.SetParent(transform,false);
            view.transform.localPosition = eye;
        }
        public float Fatigue { get; private set; }
        public bool Exhausted { get; private set; }
        public int MaxMana { get; private set; }
        // Accumulate fractional recovery without losing small frame increments near a spell cost.
        double mana;
        public float Mana => (float)mana;
        public float ManaPerRestSecond { get; private set; }
        public bool Seated { get; private set; }
        Transform walkingParent;
        internal FieldInventory Pack { private get; set; }

        internal void ResetVitals(int maxMana, float manaPerRestSecond)
        {
            Fatigue = 0f;
            Exhausted = false;
            MaxMana = Mathf.Max(0, maxMana);
            mana = MaxMana;
            ManaPerRestSecond = Mathf.Max(0f, manaPerRestSecond);
        }

        internal void SpendMana(int cost) => mana = System.Math.Max(0, mana - cost);

        internal float RestoreMana(float amount)
        {
            double before = mana;
            mana = System.Math.Min(MaxMana, mana + amount);
            return (float)(mana - before);
        }

        internal void Rest(float seconds)
        {
            mana = System.Math.Min(MaxMana, mana + (double)ManaPerRestSecond * seconds);
            Fatigue = Mathf.Max(0f, Fatigue - recoveryPerSecond * seconds);
            if (Fatigue <= SprintRecovery) Exhausted = false;
        }

        internal void Sit(Transform seat)
        {
            ResetCameraMotion();
            if (!body) body = GetComponent<CharacterController>();
            body.enabled = false;
            walkingParent = transform.parent;
            transform.SetParent(seat, false);
            transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            view.transform.localRotation = Quaternion.identity;
            Seated = true;
        }

        public void PlaceAt(Transform marker)
        {
            ResetCameraMotion();
            if (!body) body = GetComponent<CharacterController>();
            body.enabled = false;
            if (Seated) transform.SetParent(walkingParent, true);
            Seated = false;
            transform.SetPositionAndRotation(marker.position, marker.rotation);
            ResetMovement();
            body.enabled = true;
        }

        public void Move(Vector2 direction, Vector2 look, bool sprint, float seconds, bool jumpPressed = false)
        {
            if (Seated || seconds <= 0f) return;
            transform.Rotate(0, look.x * lookSensitivity, 0);
            pitch = Mathf.Clamp(pitch - look.y * lookSensitivity, -82, 82);
            view.transform.localRotation = Quaternion.Euler(Mathf.Clamp(pitch - viewLift,-87,82), 0, 0);
            var horizontal = transform.TransformDirection(new Vector3(direction.x, 0, direction.y));
            float load = Mathf.Clamp01(Pack?.LoadFraction ?? 0f);
            float burden = Mathf.InverseLerp(FieldInventory.UnburdenedFraction, 1f, load);
            float speed = walkSpeed * Mathf.Lerp(1f, 0.7f, burden);
            speed *= Mathf.Lerp(1f, 0.75f, Mathf.InverseLerp(SlowdownStarts, 100f, Fatigue));
            bool sprinting = sprint && !Exhausted && load < FieldInventory.HeavyFraction;
            if (sprinting) speed *= 1.5f;
            horizontal = Vector3.ClampMagnitude(horizontal, 1) * speed;
            if (body.isGrounded)
            {
                if (jumpPressed) verticalSpeed = Mathf.Sqrt(2f * Gravity * jumpHeight * Mathf.Lerp(1f, 0.75f, burden));
                else if (verticalSpeed < 0f) verticalSpeed = -2f;
            }
            verticalSpeed = Mathf.Max(-32f, verticalSpeed - Gravity * seconds);
            Vector3 start = transform.position;
            var hits = body.Move((horizontal + Vector3.up * verticalSpeed) * seconds);
            if ((hits & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0f;

            // Count actual ground-plane travel so walls, falling and vehicle motion add no distance.
            Vector3 travel = transform.position - start;
            travel.y = 0f;
            float metres = travel.magnitude;
            Sprinting = sprinting && metres > .00001f;
            cameraMotion.Advance(view.transform, metres, sprinting && body.isGrounded && horizontal.sqrMagnitude > 0f,
                seconds, CameraMotionStrength);
            if (!sprinting || !body.isGrounded || horizontal.sqrMagnitude == 0f)
                untilStep = 0f;
            else if (metres > 0.00001f)
            {
                untilStep -= metres;
                if (untilStep <= 0f)
                {
                    SprintStep?.Invoke();
                    untilStep = SprintCameraMotion.StepMetres;
                }
            }
            if (horizontal.sqrMagnitude > 0f && metres > 0.00001f)
            {
                float cost = fatiguePerMetre + extraFatigueAtCapacity * load * load;
                if (sprinting) cost *= sprintFatigueMultiplier;
                Fatigue = Mathf.Min(100f, Fatigue + metres * cost);
                if (Fatigue >= 100f) Exhausted = true;
            }
            else if (body.isGrounded) Rest(seconds);
        }

        public void ReadMovement(Keyboard keys, Mouse mouse)
        {
            var direction = new Vector2(
                (GameOptions.Held(GameAction.Right,keys,mouse) ? 1 : 0) - (GameOptions.Held(GameAction.Left,keys,mouse) ? 1 : 0),
                (GameOptions.Held(GameAction.Forward,keys,mouse) ? 1 : 0) - (GameOptions.Held(GameAction.Back,keys,mouse) ? 1 : 0));
            Move(direction, mouse != null ? mouse.delta.ReadValue() : Vector2.zero,
                GameOptions.Held(GameAction.Sprint,keys,mouse), Time.deltaTime, GameOptions.Press(GameAction.Jump,keys,mouse));
        }
    }
}
